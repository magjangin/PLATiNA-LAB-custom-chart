using System.Text;

namespace PLATiNALAB.Mod;

/// <summary>
/// 한국어, 중국어(간체 GBK/GB2312, 번체 Big5), 일본어(Shift-JIS), UTF-8 인코딩을 자동 감지하여 텍스트를 읽는 헬퍼.
/// BMS 및 메타 파일이 다양한 아시아권 로케일 환경에서 생성되었을 때 글자 깨짐 및 파싱 실패를 원천 방지한다.
/// </summary>
internal static class EncodingHelper
{
    static EncodingHelper()
    {
        // .NET Core/6.0 이상에서 CP949, CP936(GBK), CP932(Shift-JIS) 등 코드페이지를 지원하기 위해 등록
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[EncodingHelper] CodePagesEncodingProvider 등록 실패: {e.Message}");
        }
    }

    /// <summary>
    /// 파일 바이트를 분석하여 적절한 인코딩으로 모든 줄을 읽어온다.
    /// I/O 오류 시 false와 오류 메시지를 돌려주고, 디코딩 예외 시에만 메모리 UTF-8 폴백을 수행한다.
    /// </summary>
    public static bool TryReadAllLines(string path, out string[] lines, out string error) => TryReadAllLines(path, File.ReadAllBytes, out lines, out error);

    /// <summary>
    /// 곡 파일(채보·이미지·info.txt)을 읽는다. File.ReadAllBytes는 쓰기 공유를 허용하지 않아, 편집기나 변환기가 파일을 열어 둔 동안
    /// 곡을 고르면 "다른 프로세스에서 사용 중"으로 실패했다. 설정 파일에는 쓰지 말 것: 저장하는 중에 반쯤 읽으면 값이 기본값으로 돌아간다.
    /// </summary>
    public static byte[] ReadAllBytesShared(string path)
    {
        const long MaxInitialCapacity = 256L * 1024 * 1024;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            int initialCapacity = stream.CanSeek ? (int)Math.Clamp(stream.Length, 0L, MaxInitialCapacity) : 0;
            using (var buffer = new MemoryStream(initialCapacity))
            {
                stream.CopyTo(buffer);
                return buffer.Length == buffer.Capacity ? buffer.GetBuffer() : buffer.ToArray();
            }
        }
    }

    private static bool TryReadAllLines(string path, Func<string, byte[]> read, out string[] lines, out string error)
    {
        error = null;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) { lines = Array.Empty<string>(); return true; }
        byte[] bytes;
        try
        {
            bytes = read(path);
        }
        catch (Exception e)
        {
            error = e.Message;
            lines = Array.Empty<string>();
            return false;
        }
        if (bytes.Length == 0) { lines = Array.Empty<string>(); return true; }
        try
        {
            lines = ReadLinesFromBytes(bytes, DetectEncoding(bytes));
            return true;
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[EncodingHelper] {path} 디코딩 실패, 기본 UTF-8 시도: {e.Message}");
            try
            {
                lines = ReadLinesFromBytes(bytes, Encoding.UTF8);
                return true;
            }
            catch (Exception utf8Ex)
            {
                error = utf8Ex.Message;
                lines = Array.Empty<string>();
                return false;
            }
        }
    }

    /// <summary>
    /// 곡 파일(BMS·info.txt)을 적절한 인코딩으로 모든 줄을 읽어온다. 다른 프로그램이 열어 둔 파일도 읽는다.
    /// 1. UTF-8 BOM 또는 유효한 UTF-8 바이트 시퀀스 검사
    /// 2. 실패 시 Shift-JIS(CP932) / 한국어 CP949 / 중국어 GBK(CP936) / Big5(CP950) 중 점수가 가장 높은 것 (DetectEncoding)
    /// </summary>
    public static string[] ReadAllLinesSafe(string path)
    {
        if (TryReadAllLines(path, ReadAllBytesShared, out var lines, out var error)) return lines;
        Core.Log.Warning($"[EncodingHelper] {path} 읽기 실패: {error}");
        return Array.Empty<string>();
    }

    private static string[] ReadLinesFromBytes(byte[] bytes, Encoding encoding)
    {
        using var ms = new MemoryStream(bytes, writable: false);
        using var reader = new StreamReader(ms, encoding, detectEncodingFromByteOrderMarks: true);
        var lines = new List<string>(Math.Clamp(bytes.Length / 40, 8, 4096));
        while (reader.ReadLine() is { } line) lines.Add(TextNormalizer.Compose(line)); // 맥에서 만든 파일의 자모 분리
        return lines.ToArray();
    }

    /// <summary>
    /// 바이트 시퀀스 기반 인코딩 자동 감지.
    /// UTF-8이 아니면 Shift-JIS(932) / CP949(949) / GBK(936) / Big5(950)로 각각 읽었을 때 "그 언어다운" 정도를 점수로 매긴다.
    /// 2바이트 영역이 서로 겹쳐서(예: EUC-KR 한글 B0A1~C8FE = GB2312 한자 영역) 디코딩 성공 여부만으로는 구분이 안 된다.
    ///   932: 히라가나/가타카나 +3, 한자 +1, 반각 가타카나(한국어·중국어 바이트를 932로 읽으면 대량 발생) -1
    ///   949: KS X 1001 한글(B0~C8) +3, 한자(CA~FD, 한국어 본문엔 드묾) -2, 확장 한글(UHC, 일본어를 949로 읽으면 발생) -1
    ///   936: GB2312 상용 한자(B0~F7) +2, 그 밖의 GBK 확장 -1
    ///   950: Big5 상용 한자(A4~C6) +2, 차상용(C9~F9) +1
    /// 해당 인코딩으로 불가능한 바이트가 나오면 후보에서 뺀다. 동점이면 949 → 932 → 936 → 950 순.
    /// 네 후보가 모두 불가능하면(예: Windows-1252로 저장한 "Café" — 0xE9 뒤에 ASCII) 모든 바이트를 문자로 옮기는
    /// Windows-1252로 읽는다 (64차, 이전에는 949로 깨진 글자).
    /// </summary>
    private static readonly Encoding s_utf32Be = new UTF32Encoding(bigEndian: true, byteOrderMark: true);

    public static Encoding DetectEncoding(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0) return Encoding.UTF8;

        // 1. BOM 검사 (4바이트 UTF-32를 2바이트 UTF-16 LE보다 먼저 확인)
        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
            return Encoding.UTF32;
        if (bytes.Length >= 4 && bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
            return s_utf32Be;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode; // UTF-16 LE
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode;

        // 2. UTF-8 유효성 검사 (엄격 모드)
        if (IsValidUtf8(bytes))
            return Encoding.UTF8;

        // 3. 아시아권 2바이트 인코딩 점수 비교
        int codePage = DetectCodePage(bytes);
        try { return Encoding.GetEncoding(codePage); }
        catch
        {
            try { return Encoding.GetEncoding(949); }
            catch { return Encoding.UTF8; }
        }
    }

    /// <summary>점수가 가장 높은 코드 페이지 (테스트용으로 분리). 모든 후보가 불가능하면 1252.</summary>
    internal static int DetectCodePage(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0) return 949;
        int best = 949;
        long bestScore = long.MinValue;
        foreach (var (cp, scorer) in s_scorers)
        {
            long score = scorer(bytes);
            if (score > bestScore) { bestScore = score; best = cp; }
        }
        return bestScore <= Invalid ? Latin1CodePage : best;
    }

    internal const int Latin1CodePage = 1252;

    private const long Invalid = long.MinValue / 2;

    private static readonly (int cp, Func<byte[], long> scorer)[] s_scorers =
    {
        (949, ScoreCp949),
        (932, ScoreShiftJis),
        (936, ScoreGbk),
        (950, ScoreBig5),
    };

    private static long ScoreShiftJis(byte[] b)
    {
        long score = 0;
        for (int i = 0; i < b.Length; i++)
        {
            int c = b[i];
            if (c < 0x80) continue;
            if (c >= 0xA1 && c <= 0xDF) { score -= 1; continue; }              // 반각 가타카나
            bool lead = (c >= 0x81 && c <= 0x9F) || (c >= 0xE0 && c <= 0xFC);
            if (!lead || i + 1 >= b.Length) return Invalid;
            int t = b[++i];
            if (t < 0x40 || t == 0x7F || t > 0xFC) return Invalid;
            if ((c == 0x82 && t >= 0x9F && t <= 0xF1) || (c == 0x83 && t >= 0x40 && t <= 0x96)) score += 3; // 히라가나/가타카나
            else if ((c >= 0x88 && c <= 0x9F) || (c >= 0xE0 && c <= 0xEA)) score += 1;                   // 한자
        }
        return score;
    }

    private static long ScoreCp949(byte[] b)
    {
        long score = 0;
        for (int i = 0; i < b.Length; i++)
        {
            int c = b[i];
            if (c < 0x80) continue;
            if (c < 0x81 || c > 0xFE || i + 1 >= b.Length) return Invalid;
            int t = b[++i];
            bool eucTrail = t >= 0xA1 && t <= 0xFE;
            if (c >= 0xB0 && c <= 0xC8 && eucTrail) score += 3;                  // KS X 1001 한글
            else if (c >= 0xCA && c <= 0xFD && eucTrail) score -= 2;             // 한자
            else if (c >= 0xA1 && c <= 0xAF && eucTrail) { }                     // 기호
            else if (c <= 0xC6 && ((t >= 0x41 && t <= 0x5A) || (t >= 0x61 && t <= 0x7A) || (t >= 0x81 && t <= 0xFE))) score -= 1; // UHC 확장 한글
            else if (eucTrail) score -= 1;                                       // 사용자 정의 영역 등
            else return Invalid;
        }
        return score;
    }

    private static long ScoreGbk(byte[] b)
    {
        long score = 0;
        for (int i = 0; i < b.Length; i++)
        {
            int c = b[i];
            if (c < 0x80) continue;
            if (c < 0x81 || c > 0xFE || i + 1 >= b.Length) return Invalid;
            int t = b[++i];
            if (t < 0x40 || t == 0x7F || t > 0xFE) return Invalid;
            bool eucTrail = t >= 0xA1;
            if (c >= 0xB0 && c <= 0xF7 && eucTrail) score += 2;                  // GB2312 한자
            else if (c >= 0xA1 && c <= 0xA9 && eucTrail) { }                     // 기호
            else score -= 1;                                                     // GBK 확장
        }
        return score;
    }

    private static long ScoreBig5(byte[] b)
    {
        long score = 0;
        for (int i = 0; i < b.Length; i++)
        {
            int c = b[i];
            if (c < 0x80) continue;
            if (c < 0xA1 || c > 0xF9 || i + 1 >= b.Length) return Invalid;
            int t = b[++i];
            if (!((t >= 0x40 && t <= 0x7E) || (t >= 0xA1 && t <= 0xFE))) return Invalid;
            if (c >= 0xA4 && c <= 0xC6) score += 2;                              // 상용 한자
            else if (c >= 0xC9) score += 1;                                      // 차상용 한자
        }
        return score;
    }

    // RFC 3629 엄격 UTF-8 검증기. 수동 비트 검사는 과장 인코딩(0xC0/0xC1)·서로게이트(ED A0..BF)·U+10FFFF 초과를
    // 유효 UTF-8로 오판해 CP949/GBK 바이트(예: 0xC0 0xA1)를 UTF-8로 잘못 디코딩할 수 있다.
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static bool IsValidUtf8(byte[] bytes)
    {
        try
        {
            s_strictUtf8.GetCharCount(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
