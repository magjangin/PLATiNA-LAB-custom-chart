using System.Globalization;
using System.Text.Json.Nodes;

namespace PLATiNALAB.Mod;

/// <summary>
/// BMS → PPP 차트(JSON) 변환기. 곡 폴더에 .bms가 있으면 CustomCharts.Process가 매 플레이마다 변환한다(핫리로드).
///
/// 위치: PPP position = BMS 마디 + 1 + tick / 마디 tick 수.
///   (BMS 000마디 시작 ↔ PPP position 1. 1마디 = 4박이므로 time = tick × 240 / bpm / 마디 tick 수)
/// 박자 변경(#mmm02): PPP bars[마디 + 1]. 게임도 적힌 그 마디에만 적용하고 소수부를 그 마디 길이의 비율로 읽으므로 위치 식은 그대로다.
/// 정지(#STOPxx + 09 채널, 1 = 4/4 마디의 1/192): 게임 형식에 정지 칸이 없어 아주 느린 BPM의 짧은 구간으로 바꾼다 (ChartTiming.AddStop).
///
/// 노트 종류는 #WAV 파일 이름으로 정한다 (다국어 지원: 한국어, 영어, 중국어, 일본어):
///   단노트: ShortNote.wav, 단노트, 单点, 短音符
///   롱노트 시작: "LongNote 홀드 시작.wav", HoldStart, 长条开始, 长按开始, ホールド開始
///   롱노트 끝: "LongNote 홀드 끝.wav", HoldEnd, 长条结束, 长按结束, ホールド終了
///   피치 노트: PitchNote.wav, 피치, 滑音, 音高 (key 255)
///   표준 LNTYPE 1(채널 51~59, 61~69)과 #LNOBJ도 롱노트로 처리한다.
/// PitchNote: 게임 PopulateNotes(RVA 0x2CF72F0)가 HorizontalIndex == 0xFF인 단노트를 PitchNote로 만든다.
///   GetNotes(RVA 0x2D0C180)는 PPP key를 그대로 HorizontalIndex에 넣으므로 PPP key = 255.
///
/// 레인: info.txt `lanes = 16,11,12,13`(레인 1~4 순서의 채널)로 지정. 없으면 쓰인 1P 노트 채널을
///   BMSE 화면 순서(16, 11, 12, 13, 14, 15, 18, 19)로 앞에서 4개.
/// 오브젝트 ID 폭: #WAV 키 길이(2자리 base36 또는 3자리)로 판단.
/// BGM 시작: music.ogg(곡 폴더 음원)를 가리키는 오브젝트의 위치. 없으면 position 1.
///
/// 미지원: 키음.
/// 01·1x~6x 밖의 채널(BGA 04·06·07·0A, 불투명도 0B~0E, 지뢰 Dx·Ex 등)은 값이 #WAV 번호가 아니므로 노트·BGM 시작 판정에서 뺀다 (58차).
/// </summary>
internal static partial class BmsConverter
{
    /// <summary>BMS 채널 오브젝트 하나 (마디, 채널, 마디 내 비율, 오브젝트 ID, 파싱 순서 Index).</summary>
    internal readonly record struct BmsObject(int Measure, string Channel, double Fraction, string Value, int Index = 0)
    {
        public double Position => Measure + 1 + Fraction;
    }

    internal sealed class BmsChart
    {
        public string Path;
        public string Title;
        public string Artist;
        public double Bpm = DefaultBpm;
        public int PlayLevel;
        public string LnObj;
        public readonly Dictionary<string, string> Wav = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, double> BpmTable = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<BmsObject> Objects = new();
        /// <summary>#STOPxx 표 (1 = 4/4 마디의 1/192).</summary>
        public readonly Dictionary<string, double> StopTable = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>4/4가 아닌 마디의 길이 (#mmm02, 4/4 = 1).</summary>
        public readonly Dictionary<int, double> MeterChanges = new();
    }

    private enum Role { Short, HoldStart, HoldEnd, Pitch }

    internal const double DefaultBpm = 130;
    private const double MinMeter = 1.0 / 1024;
    private const double MaxMeter = 1024;
    private const double MaxStopValue = 192 * 10000;

    public const int PitchKey = 255;
    private static readonly string[] DefaultChannelOrder = { "16", "11", "12", "13", "14", "15", "18", "19" };
    /// <summary>1P 채널에 노트가 하나도 없을 때(2P 쪽에만 찍은 차트) 쓰는 2P 순서 (48차: 예전에는 노트 0개로 조용히 변환됐다).</summary>
    private static readonly string[] DefaultChannelOrder2P = { "26", "21", "22", "23", "24", "25", "28", "29" };

    private static List<string> CollectMatchedChannels(string[] order, HashSet<string> used)
    {
        var result = new List<string>(order.Length);
        for (int i = 0; i < order.Length; i++)
        {
            if (used.Contains(order[i])) result.Add(order[i]);
        }
        return result;
    }
    private static readonly string[] Extensions = { ".bms", ".bme", ".bml", ".pms" };
    // 전각 공백(일본어·한국어 입력)과 줄바꿈 없는 공백(웹에서 복사)도 이름과 값 사이의 빈칸이다
    private static readonly char[] HeaderSeparators = { ' ', '\t', '\u3000', '\u00A0' };

    private static readonly Dictionary<string, string[]> DifficultyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["easy"] = new[] { "ez", "간단", "简单", "이지" },
        ["normal"] = new[] { "nm", "보통", "普通", "노멀" },
        ["hard"] = new[] { "hd", "어려움", "困难", "하드" },
        ["over"] = new[] { "ex", "expert", "전문가", "专家", "大师" },
        ["plus"] = new[] { "sp", "special", "진계", "进阶", "플러스" },
        ["testpattern"] = new[] { "test", "테스트", "测试" },
    };

    private static readonly Dictionary<string, string> AliasToDifficulty = BuildAliasMap();

    private static Dictionary<string, string> BuildAliasMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (canonical, aliases) in DifficultyAliases)
        {
            map[canonical] = canonical;
            foreach (var alias in aliases) map[alias] = canonical;
        }
        return map;
    }

    public static string NormalizeDifficulty(string d)
    {
        if (string.IsNullOrWhiteSpace(d)) return "easy";
        var lower = TextNormalizer.ToHalfWidth(d).Trim().ToLowerInvariant();
        return AliasToDifficulty.TryGetValue(lower, out var canonical) ? canonical : lower;
    }

    /// <summary>
    /// 난이도에 쓸 BMS: 파일명에 난이도 이름 또는 별칭(다국어)이 들어간 것 → 없으면 이름순 첫 BMS.
    /// 별칭 순서(정확한 이름 → 정규화 이름 → 별칭)가 우선순위다. 영문 별칭은 파일명의 낱말(영문 글자 덩어리, 숫자·기호에서 끊음) 단위로만 맞춘다:
    /// 예전에는 부분 문자열이라 over의 별칭 "ex"가 "next_hard.bms"에, plus의 "sp"가 "space.bms"에 걸렸다.
    /// 한글·중국어 별칭은 낱말 경계가 없으므로 부분 문자열로 찾는다.
    /// </summary>
    private static bool HasBmsExtension(string path)
    {
        // macOS가 USB·네트워크 폴더에 남기는 부속 파일(._song_hard.bms)은 채보가 아니다. 이름순 맨 앞이라 진짜 대신 골라졌다.
        if (System.IO.Path.GetFileName(path.AsSpan()).StartsWith("._", StringComparison.Ordinal)) return false;
        var ext = System.IO.Path.GetExtension(path.AsSpan());
        foreach (var candidate in Extensions)
            if (ext.Equals(candidate, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static string FindFor(string folder, string difficulty)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
        List<string> files;
        try
        {
            files = new List<string>();
            foreach (var f in Directory.EnumerateFiles(folder))
                if (HasBmsExtension(f)) files.Add(f);
            files.Sort(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[BMS] 폴더 목록 읽기 실패 ({folder}): {e.Message}");
            return null;
        }

        foreach (var alias in GetDifficultyAliases(difficulty))
            foreach (var f in files)
                if (NameHasAlias(TextNormalizer.Compose(System.IO.Path.GetFileNameWithoutExtension(f)), alias))
                    return f;
        return files.Count > 0 ? files[0] : null;
    }

    internal static bool NameHasAlias(string fileName, string alias)
    {
        if (string.IsNullOrEmpty(alias)) return false;
        bool ascii = true;
        foreach (var c in alias) if (c > 0x7F) { ascii = false; break; }
        if (!ascii) return fileName.Contains(alias, StringComparison.OrdinalIgnoreCase);
        // 영문 낱말 단위: "song_hard2" → song, hard / "hwa2[EZ]" → hwa, EZ. 대소문자 경계(songHard)는 나누지 않는다.
        int start = -1;
        for (int i = 0; i <= fileName.Length; i++)
        {
            bool word = i < fileName.Length && fileName[i] < 0x80 && char.IsLetter(fileName[i]);
            if (word && start < 0) start = i;
            else if (!word && start >= 0)
            {
                if (i - start == alias.Length && string.Compare(fileName, start, alias, 0, alias.Length, StringComparison.OrdinalIgnoreCase) == 0)
                    return true;
                start = -1;
            }
        }
        return false;
    }

    private static IEnumerable<string> GetDifficultyAliases(string diff)
    {
        yield return diff;
        var canonical = NormalizeDifficulty(diff);
        if (!string.Equals(canonical, diff, StringComparison.OrdinalIgnoreCase))
            yield return canonical;
        if (DifficultyAliases.TryGetValue(canonical, out var aliases))
            foreach (var alias in aliases) yield return alias;
    }

    private static bool IsAllZero(ReadOnlySpan<char> s)
    {
        for (int i = 0; i < s.Length; i++)
            if (s[i] != '0') return false;
        return true;
    }

    public static BmsChart ParseHeader(string path) => Parse(path, headerOnly: true);

    // UTF-8, GBK(중국어), Shift-JIS(일본어), CP949(한국어) 자동 감지 적용
    public static BmsChart Parse(string path, bool headerOnly = false) => ParseLines(EncodingHelper.ReadAllLinesSafe(path), path, headerOnly);

    internal static BmsChart ParseLines(IEnumerable<string> lines, string path, bool headerOnly = false)
    {
        var chart = new BmsChart { Path = path };
        var dataLines = headerOnly ? null : new List<(int measure, string channel, string data)>();

        // 갈래(#RANDOM/#IF·#SWITCH)는 늘 같은 하나만 남긴다. 풀지 않으면 모든 갈래의 노트가 겹친다.
        var activeLines = BmsControlFlow.Apply(lines as string[] ?? new List<string>(lines).ToArray(), out var branches);

        foreach (var raw in activeLines)
        {
            var line = raw.Trim();
            if (line.Length > 0 && line[0] == '\uFEFF') line = line.TrimStart('\uFEFF').TrimStart();
            if (!line.StartsWith("#", StringComparison.Ordinal)) continue;

            // #mmmcc:data — 채널 데이터 (오브젝트 폭은 헤더를 다 읽은 뒤 정한다)
            if (line.Length > 7 && line[6] == ':'
                && int.TryParse(line.AsSpan(1, 3), NumberStyles.None, CultureInfo.InvariantCulture, out var measure)
                && IsAsciiAlphaNumeric(line[4]) && IsAsciiAlphaNumeric(line[5]))
            {
                dataLines?.Add((measure, InternChannel(line.AsSpan(4, 2)), StripWhitespace(line[7..].Trim())));
                continue;
            }

            int space = line.IndexOfAny(HeaderSeparators);
            if (space < 0) continue;
            ParseHeaderEntry(chart, line[1..space].ToUpperInvariant(), line[(space + 1)..].Trim(), path, headerOnly);
        }

        if (branches.HasControlFlow && !headerOnly)
            Core.Log.Warning($"[BMS] {System.IO.Path.GetFileName(path)}: {branches.Describe()}");
        if (headerOnly) return chart;

        int width = DetectWavKeyWidth(chart.Wav);
        bool has3CharBpmKey = HasKeyOfLength(chart.BpmTable, 3);
        bool has3CharStopKey = HasKeyOfLength(chart.StopTable, 3);
        if (chart.LnObj != null)
        {
            if (chart.LnObj.Length > width) chart.LnObj = chart.LnObj[..width];
            if (IsAllZero(chart.LnObj)) chart.LnObj = null;
        }
        PopulateChannelObjects(chart, path, dataLines, width, has3CharBpmKey, has3CharStopKey);
        chart.Objects.Sort(CompareObjects);
        return chart;
    }

    private static int DetectWavKeyWidth(Dictionary<string, string> wavTable)
    {
        int width = 2;
        foreach (var k in wavTable.Keys)
            if (k.Length > width) width = k.Length;
        return width;
    }

    private static void PopulateChannelObjects(
        BmsChart chart,
        string path,
        List<(int measure, string channel, string data)> dataLines,
        int width,
        bool has3CharBpmKey,
        bool has3CharStopKey)
    {
        int objectIndex = 0;
        foreach (var (measure, channel, data) in dataLines)
        {
            if (channel == "02")
            {
                AddMeterChange(chart, path, measure, data);
                continue;
            }
            // 03(16진)은 항상 2자리. 08(#BPMxx)·09(#STOPxx)는 3자리 키가 정의돼 있으면 3자리도 읽는다
            // (09는 v1.10.0부터: 예전에는 #STOP001을 정의해도 2자리로 잘라 정지가 통째로 빠졌다).
            int w = channel == "03" ? 2
                : channel == "08" ? ResolveIndexChannelWidth(data, has3CharBpmKey, chart.BpmTable)
                : channel == "09" ? ResolveIndexChannelWidth(data, has3CharStopKey, chart.StopTable)
                : width;
            AddChannelObjects(chart, measure, channel, data, w, ref objectIndex);
        }
    }

    private static void ParseHeaderEntry(BmsChart chart, string key, string arg, string path, bool headerOnly)
    {
        if (key == "TITLE") chart.Title = TextSanitizer.Sanitize(arg);
        else if (key == "ARTIST") chart.Artist = TextSanitizer.Sanitize(arg);
        else if (key == "BPM" && TryDouble(arg, out var bpm) && bpm >= 0.1 && bpm <= 100000) chart.Bpm = bpm; // 비정상 BPM(0 이하·초저속·초고속)은 기본값 유지
        else if (key == "PLAYLEVEL" && TryPlayLevel(arg, out var lv)) chart.PlayLevel = lv;
        else if (headerOnly) return;
        else if (key == "LNOBJ") chart.LnObj = arg.Trim('"').Trim().ToUpperInvariant();
        else if (key.StartsWith("WAV", StringComparison.Ordinal) && key.Length > 3 && key is not ("WAVCMD" or "WAVVOL" or "WAVPAN"))
            TryAddWavEntry(chart, key, arg);
        else if (key.StartsWith("BPM", StringComparison.Ordinal) && key.Length > 3)
            TryAddBpmEntry(chart, key, arg);
        else if (key.StartsWith("STOP", StringComparison.Ordinal) && key.Length > 4)
            TryAddStopEntry(chart, key, arg, path);
    }

    private static void TryAddWavEntry(BmsChart chart, string key, string arg)
    {
        var wavKey = key[3..].Trim();
        if (IsValidWavSlotId(wavKey)) chart.Wav[wavKey] = arg.Trim('"').Trim();
    }

    private static void TryAddBpmEntry(BmsChart chart, string key, string arg)
    {
        if (!TryDouble(arg, out var b) || b < 0.1 || b > 100000) return;
        var bpmKey = key[3..].Trim();
        if (IsValidWavSlotId(bpmKey) && bpmKey is not ("CMD" or "MAX" or "MIN" or "INFO"))
            chart.BpmTable[bpmKey] = b;
    }

    private static void TryAddStopEntry(BmsChart chart, string key, string arg, string path)
    {
        if (!TryDouble(arg, out var stop)) return;
        var stopKey = key[4..].Trim();
        if (!IsValidWavSlotId(stopKey) || stopKey is "CMD" or "MAX" or "MIN" or "VOL" or "PAN" or "INFO") return;
        if (stop > 0 && stop <= MaxStopValue) chart.StopTable[stopKey] = stop;
        else if (stop > MaxStopValue) Core.Log.Warning($"[BMS] {System.IO.Path.GetFileName(path)}: #{key} 값 {arg}이(가) 상한({MaxStopValue})을 넘어 무시합니다");
    }

    private static bool HasKeyOfLength(Dictionary<string, double> table, int length)
    {
        foreach (var k in table.Keys)
            if (k.Length == length) return true;
        return false;
    }

    private static void AddMeterChange(BmsChart chart, string path, int measure, string data)
    {
        // 4/4 기본 박자(#mmm02:1 또는 1.0)는 적지 않는다 (32차). 같은 마디를 여러 번 적으면 마지막 값을 쓴다.
        if (!TryDouble(data, out var meter) || meter < MinMeter || meter > MaxMeter)
            Core.Log.Warning($"[BMS] {System.IO.Path.GetFileName(path)}: 마디 {measure}의 길이(#{measure:000}02:{data})를 읽을 수 없거나 범위를 벗어나 4/4로 둡니다");
        else if (Math.Abs(meter - 1.0) < 1e-6) chart.MeterChanges.Remove(measure);
        else chart.MeterChanges[measure] = meter;
    }

    private static void AddChannelObjects(BmsChart chart, int measure, string channel, string data, int w, ref int objectIndex)
    {
        int count = data.Length / w;
        for (int i = 0; i < count; i++)
        {
            // BMS 채널의 90% 이상을 차지하는 "00" 빈 슬롯을 스팬으로 먼저 걸러 문자열 할당을 0으로 만든다 (31차)
            var slice = data.AsSpan(i * w, w);
            if (IsAllZero(slice)) continue;
            var value = SliceUpper(slice);
            chart.Objects.Add(new BmsObject(measure, channel, (double)i / count, value, objectIndex++));
        }
    }

    private static int ResolveIndexChannelWidth(string data, bool has3CharKey, Dictionary<string, double> table)
    {
        if (!has3CharKey || data.Length == 0 || data.Length % 3 != 0) return 2;
        if (data.Length % 2 != 0) return 3;
        // 6의 배수 길이(예: "000001")는 앞 슬롯이 "000"일 수 있으므로 전체 비영 슬롯의 테이블 매치 수로 3자리/2자리를 판별한다.
        int match3 = 0, match2 = 0;
        for (int i = 0; i < data.Length; i += 3)
        {
            var slice = data.AsSpan(i, 3);
            if (!IsAllZero(slice) && table.ContainsKey(SliceUpper(slice))) match3++;
        }
        for (int i = 0; i < data.Length; i += 2)
        {
            var slice = data.AsSpan(i, 2);
            if (!IsAllZero(slice) && table.ContainsKey(SliceUpper(slice))) match2++;
        }
        return match3 > match2 ? 3 : 2;
    }

    private static bool IsAsciiAlphaNumeric(char c) =>
        (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

    private static bool IsValidWavSlotId(string key)
    {
        if (key.Length is not (2 or 3) || IsAllZero(key)) return false;
        foreach (char c in key)
            if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z'))) return false;
        return true;
    }

    /// <summary>
    /// 값이 #WAV 번호가 아닌 채널. 오디오 채널은 01(BGM)과 1x·2x(노트)·3x·4x(투명 노트)·5x·6x(롱노트)뿐이다.
    /// 58차: 예전에는 03·04·06·07·08·09만 걸러서 BGA 레이어2(0A)·불투명도(0B~0E)·지뢰(D1~E9, 값 = 대미지)·
    /// beatoraja SC 같은 채널의 값이 #WAV 번호로 해석됐다. 흔한 #WAV01 music.ogg와 #BMP01/대미지 01이 겹치면
    /// BGM 시작 위치가 그 오브젝트로 당겨지고, PitchNote.wav 번호와 겹치면 엉뚱한 피치 노트가 생겼다.
    /// </summary>
    internal static bool IsNonAudioChannel(string ch) =>
        ch is null || ch.Length != 2 || !(ch == "01" || ch[0] is >= '1' and <= '6');

    /// <summary>
    /// JSON 숫자를 내부 형식(double/int/long/JsonElement/문자열)과 무관하게 읽는다.
    /// JsonValue.GetValue&lt;double&gt;()는 int로 만든 값(예: ["position"] = 1)에서 InvalidOperationException을 던진다.
    /// 정상 숫자 노드에서는 ToJsonString() 문자열 할당을 피하는 빠른 경로를 우선 사용한다.
    /// </summary>
    internal static double ReadDouble(JsonNode node, double fallback)
    {
        if (node is not JsonValue v) return fallback;
        if (v.TryGetValue<double>(out var d)) return double.IsFinite(d) ? d : fallback;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<long>(out var l)) return l;
        var text = v.TryGetValue<string>(out var str) ? str : v.ToJsonString();
        return TryDouble(text, out var parsed) ? parsed : fallback;
    }

    private static int CompareObjects(BmsObject a, BmsObject b)
    {
        int cmp = a.Position.CompareTo(b.Position);
        if (cmp != 0) return cmp;
        cmp = string.CompareOrdinal(a.Channel, b.Channel);
        return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
    }

    private static string StripWhitespace(string s)
    {
        if (s.IndexOfAny(HeaderSeparators) < 0) return s;
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var c in s)
            if (Array.IndexOf(HeaderSeparators, c) < 0) sb.Append(c);
        return sb.ToString();
    }

    internal static bool TryDouble(string s, out double v) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);

    internal static bool TryPlayLevel(string s, out int level)
    {
        level = 0;
        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lv) && lv > 0)
        {
            level = Math.Clamp(lv, 1, 99);
            return true;
        }
        if (TryDouble(s, out var dlv) && dlv > 0)
        {
            int rounded = (int)Math.Round(dlv);
            if (rounded > 0)
            {
                level = Math.Clamp(rounded, 1, 99);
                return true;
            }
        }
        // 48차: "12+", "Lv.7", "★5" 같은 표기는 예전에 레벨 1로 떨어졌다 → 첫 숫자 덩어리를 쓴다 (음수 부호는 보지 않음)
        if (string.IsNullOrEmpty(s)) return false;
        int start = -1, end = -1;
        for (int i = 0; i < s.Length; i++)
        {
            bool digit = s[i] is >= '0' and <= '9';
            if (digit && start < 0) start = i;
            else if (!digit && start >= 0) { end = i; break; }
        }
        if (start < 0) return false;
        if (end < 0) end = s.Length;
        if (start > 0 && s[start - 1] == '-') return false;
        if (int.TryParse(s.AsSpan(start, Math.Min(end - start, 6)), NumberStyles.None, CultureInfo.InvariantCulture, out var lead) && lead > 0)
        {
            level = Math.Clamp(lead, 1, 99);
            return true;
        }
        return false;
    }

    private static string InternChannel(ReadOnlySpan<char> ch) => ch switch
    {
        "01" => "01", "02" => "02", "03" => "03", "08" => "08", "09" => "09",
        "11" => "11", "12" => "12", "13" => "13", "14" => "14", "15" => "15", "16" => "16", "17" => "17", "18" => "18", "19" => "19",
        "21" => "21", "22" => "22", "23" => "23", "24" => "24", "25" => "25", "26" => "26", "27" => "27", "28" => "28", "29" => "29",
        "51" => "51", "52" => "52", "53" => "53", "54" => "54", "55" => "55", "56" => "56", "57" => "57", "58" => "58", "59" => "59",
        "61" => "61", "62" => "62", "63" => "63", "64" => "64", "65" => "65", "66" => "66", "67" => "67", "68" => "68", "69" => "69",
        _ => SliceUpper(ch),
    };

    private static string SliceUpper(ReadOnlySpan<char> slice)
    {
        bool hasLower = false;
        for (int i = 0; i < slice.Length; i++)
        {
            if ((uint)(slice[i] - 'a') <= ('z' - 'a')) { hasLower = true; break; }
        }
        if (!hasLower) return new string(slice);
        Span<char> buf = slice.Length <= 32 ? stackalloc char[slice.Length] : new char[slice.Length];
        for (int i = 0; i < slice.Length; i++)
        {
            char c = slice[i];
            buf[i] = (uint)(c - 'a') <= ('z' - 'a') ? (char)(c - 32) : c;
        }
        return new string(buf);
    }
}
