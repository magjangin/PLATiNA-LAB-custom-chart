using System.Text.RegularExpressions;

namespace PLATiNALAB.Mod;

/// <summary>
/// 영어, 한국어, CJK 텍스트의 비정상 공백 및 특수 문장 부호를 정규화하는 헬퍼.
/// 특히 영어 축약형에서 아포스트로피 전후로 띄어쓰기가 비정상적으로 벌어지는 현상
/// (예: "you'  re" -> "you're", "don ' t" -> "don't", "it ' s" -> "it's") 및
/// 유니코드 특수 따옴표/아포스트로피(’, ‘, ʼ, ´, ＇), 연속 공백, 특수 공백(NBSP 등)을 완벽히 교정한다.
/// </summary>
internal static class TextSanitizer
{
    private static readonly TimeSpan s_regexTimeout = TimeSpan.FromMilliseconds(250);

    // 영문 아포스트로피 전후의 비정상 공백을 탐지하는 정규식
    // 1. 단어 + 공백 + 아포스트로피 + 공백 + 축약형 접미사 (re, t, s, m, ll, ve, d).
    //    1단계 치환으로 특수 따옴표가 모두 표준 아포스트로피(')로 통일된 뒤 실행된다.
    //    접미사 뒤에 또 따옴표가 오면 축약형이 아니라 따옴표로 감싼 글자다 ("the 'S' rank") → 건드리지 않는다.
    private static readonly Regex s_contractionRegex = new(
        @"\b([a-zA-Z]+)\s*'\s*(re|t|s|m|ll|ve|d)\b(?!')",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant,
        s_regexTimeout);

    // 일반 영단어 사이의 아포스트로피 공백 교정 (예: o ' clock -> o'clock).
    // 아포스트로피 양쪽이 모두 띄어진 경우만 붙인다. 한쪽만 띄어진 것은 따옴표일 수 있다:
    //   "Rock 'n' Roll", "said 'hello'"(여는 따옴표), "'hello' world"(닫는 따옴표). 예전에는 "Rock'n' Roll"처럼 붙였다.
    private static readonly Regex s_generalApostropheRegex = new(
        @"\b([a-zA-Z]+)\s+'\s+([a-zA-Z]+)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant,
        s_regexTimeout);

    // 2개 이상의 연속된 공백 및 유니코드 특수 공백(NBSP \u00A0, 전각 공백 \u3000 등)
    private static readonly Regex s_multipleSpacesRegex = new(
        @"[\u00A0\u1680\u2000-\u200B\u202F\u205F\u3000\s]+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        s_regexTimeout);

    private static readonly char[] s_invalidFileNameChars = BuildInvalidFileNameChars();
    private static readonly HashSet<string> s_reservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static char[] BuildInvalidFileNameChars()
    {
        var list = new List<char>(Path.GetInvalidFileNameChars());
        if (!list.Contains('/')) list.Add('/');
        if (!list.Contains('\\')) list.Add('\\');
        return list.ToArray();
    }

    /// <summary>
    /// 파일명 단일 세그먼트 안전화: 경로 구분자·금지 문자 치환, 끝 점/공백 제거, Windows 예약 장치명(CON·NUL·COM1..9 등) 접두사 방어.
    /// 정상 파일명은 추가 할당 없이 그대로 돌려준다.
    /// </summary>
    public static string SanitizeFileName(string name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        bool hasInvalid = name.IndexOfAny(s_invalidFileNameChars) >= 0;
        bool hasTrailing = name[^1] is '.' or ' ';
        string result;
        if (!hasInvalid && !hasTrailing)
        {
            result = name;
        }
        else
        {
            if (hasInvalid)
            {
                var buf = name.ToCharArray();
                for (int i = 0; i < buf.Length; i++)
                {
                    if (Array.IndexOf(s_invalidFileNameChars, buf[i]) >= 0)
                        buf[i] = '_';
                }
                result = new string(buf);
            }
            else
            {
                result = name;
            }
            result = result.TrimEnd('.', ' ');
        }
        if (result.Length == 0) return string.Empty;
        int dot = result.IndexOf('.');
        var stem = (dot >= 0 ? result[..dot] : result).TrimEnd(' ');
        if (s_reservedDeviceNames.Contains(stem))
            return "_" + result;
        return result;
    }

    /// <summary>
    /// candidatePath가 baseDir 내부에 실제로 위치하는지 확인한다 (경로 이탈 `..` 및 형제 접두사 `dir2` 오탐 차단).
    /// </summary>
    public static bool IsPathWithinDirectory(string baseDir, string candidatePath)
    {
        if (string.IsNullOrWhiteSpace(baseDir) || string.IsNullOrWhiteSpace(candidatePath)) return false;
        try
        {
            var fullBase = Path.GetFullPath(baseDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var fullCandidate = Path.GetFullPath(candidatePath);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return fullCandidate.StartsWith(fullBase, comparison);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSpaceOrZwsp(char c) => char.IsWhiteSpace(c) || c == '\u200B';

    /// <summary>
    /// 설정·곡 정보 키 정규화: 소문자 + 모든 공백(탭·전각 공백 U+3000·NBSP 등)과 U+200B·U+FEFF 제거.
    /// 56차: info.txt가 반각 공백만 지워서 "곡　제목"·"曲\t名" 같은 키가 인식되지 않아 값이 조용히 버려졌다.
    /// </summary>
    public static string NormalizeKey(string rawKey)
    {
        if (string.IsNullOrEmpty(rawKey)) return string.Empty;
        bool needsNorm = false;
        for (int i = 0; i < rawKey.Length; i++)
        {
            char ch = rawKey[i];
            if (IsSpaceOrZwsp(ch) || ch == '\uFEFF' || char.IsUpper(ch))
            {
                needsNorm = true;
                break;
            }
        }
        if (!needsNorm) return rawKey;
        var sb = new System.Text.StringBuilder(rawKey.Length);
        foreach (var ch in rawKey)
            if (!IsSpaceOrZwsp(ch) && ch != '\uFEFF') sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    /// <summary>
    /// 값 뒤의 줄 끝 주석(공백 + # 또는 //)을 뗀다 (52차, config.txt). 예전에는 "AutoPlay=1 # 켜기"가 켜기/끄기로 해석되지 않아
    /// 경고와 함께 기본값(꺼짐)으로 떨어졌다. 색 값처럼 #으로 시작하는 값은 앞에 공백이 없으므로 그대로 남는다.
    /// 57차: ModConfig에서 옮겨 하네스가 직접 검증하고(ModConfig 정적 초기화가 Unity Color를 불러 하네스에서 못 씀),
    /// 앞 공백을 반각 공백·탭뿐 아니라 전각 공백(IME) 등 모든 공백 문자로 넓혔다.
    /// </summary>
    public static string StripInlineComment(string value)
    {
        if (string.IsNullOrEmpty(value)) return value ?? string.Empty;
        for (int i = 1; i < value.Length; i++)
        {
            if (!char.IsWhiteSpace(value[i - 1])) continue;
            if (value[i] == '#' || (value[i] == '/' && i + 1 < value.Length && value[i + 1] == '/'))
                return value[..i];
        }
        return value;
    }

    /// <summary>커스텀 모드들이 같은 뜻으로 읽는 낱말. 한 모드의 config.txt에서 되던 낱말이 다른 모드에서 "알 수 없는 값"이 되지 않게 목록을 맞춘다.</summary>
    private static readonly HashSet<string> s_onWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "1", "true", "t", "on", "yes", "y", "enable", "enabled", "켜기", "켜짐", "켬", "사용", "활성", "활성화", "참", "트루", "예", "是", "开", "开启", "启用", "对", "オン", "有効"
    };

    private static readonly HashSet<string> s_offWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "0", "false", "f", "off", "no", "n", "disable", "disabled", "끄기", "꺼짐", "끔", "미사용", "사용안함", "사용 안함", "사용 안 함", "비활성", "비활성화", "거짓", "폴스", "아니오", "아니요", "否", "关", "关闭", "禁用", "错", "オフ", "無効"
    };

    /// <summary>config.txt의 켜기/끄기 값. 안내문이 "켜기/끄기"라고 하면서 정작 그 두 낱말을 못 읽었다. 모르는 낱말이면 false.</summary>
    public static bool TryParseSwitch(string value, out bool on)
    {
        string word = TextNormalizer.ToHalfWidth(value ?? string.Empty).Trim();
        on = s_onWords.Contains(word);
        return on || s_offWords.Contains(word);
    }

    /// <summary>
    /// 문자열의 공백 및 따옴표를 정규화한다. 정상 문자열은 단일 패스 검사 후 추가 할당 없이 그대로 돌려준다 (30차).
    /// </summary>
    public static string Sanitize(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;

        bool hasSpecialQuote = false, hasSpaceAroundQuote = false, needsSpaceNorm = IsSpaceOrZwsp(input[0]) || IsSpaceOrZwsp(input[^1]);
        bool prevSpace = false;
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c is '’' or '‘' or '`' or '´' or '＇' or 'ʼ')
            {
                hasSpecialQuote = true;
                if ((i > 0 && IsSpaceOrZwsp(input[i - 1])) || (i + 1 < input.Length && IsSpaceOrZwsp(input[i + 1])))
                    hasSpaceAroundQuote = true;
                prevSpace = false;
            }
            else if (c == '\'')
            {
                if ((i > 0 && IsSpaceOrZwsp(input[i - 1])) || (i + 1 < input.Length && IsSpaceOrZwsp(input[i + 1])))
                    hasSpaceAroundQuote = true;
                prevSpace = false;
            }
            else if (c == ' ')
            {
                if (prevSpace) needsSpaceNorm = true;
                prevSpace = true;
            }
            else if (IsSpaceOrZwsp(c))
            {
                needsSpaceNorm = true;
                prevSpace = false;
            }
            else
            {
                prevSpace = false;
            }
        }

        if (!hasSpecialQuote && !hasSpaceAroundQuote && !needsSpaceNorm) return input;

        var text = input;

        // 1. 유니코드 특수 따옴표가 있을 때만 표준 아포스트로피(')로 통일
        if (hasSpecialQuote)
        {
            text = text
                .Replace('’', '\'')
                .Replace('‘', '\'')
                .Replace('`', '\'')
                .Replace('´', '\'')
                .Replace('＇', '\'')
                .Replace('ʼ', '\'');
        }

        // 2. 앞뒤·연속·특수 공백(\u200B 포함)을 먼저 단일 공백으로 정규화해 \u200B 인접 아포스트로피도 축약형 교정 대상이 되게 한다
        try
        {
            if (needsSpaceNorm)
                text = s_multipleSpacesRegex.Replace(text, " ").Trim();

            // 3. 아포스트로피 주변에 공백이 있을 때만 영문 축약형/단어 사이 공백 교정
            if (hasSpaceAroundQuote)
            {
                text = s_contractionRegex.Replace(text, "$1'$2");
                text = s_generalApostropheRegex.Replace(text, "$1'$2");
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // 정규식 시간 초과 시 현재까지 정리된 문자열을 그대로 반환
        }

        return text;
    }
}
