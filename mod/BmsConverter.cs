using System.Globalization;
using System.Text.Json.Nodes;

namespace PLATiNALAB.Mod;

/// <summary>
/// BMS → PPP 차트(JSON) 변환기. 곡 폴더에 .bms가 있으면 CustomCharts.Process가 매 플레이마다 변환한다(핫리로드).
///
/// 위치: PPP position = BMS 마디 + 1 + tick / 마디 tick 수.
///   (BMS 000마디 시작 ↔ PPP position 1. 1마디 = 4박이므로 time = tick × 240 / bpm / 마디 tick 수)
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
/// 미지원 (경고 로그): 박자 변경(#mmm02, PPP bars의 비 4/4 위치 의미 미확인), STOP(09), 키음.
/// 01·1x~6x 밖의 채널(BGA 04·06·07·0A, 불투명도 0B~0E, 지뢰 Dx·Ex 등)은 값이 #WAV 번호가 아니므로 노트·BGM 시작 판정에서 뺀다 (58차).
/// </summary>
internal static class BmsConverter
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
        public double Bpm = 130;
        public int PlayLevel;
        public string LnObj;
        public readonly Dictionary<string, string> Wav = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, double> BpmTable = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<BmsObject> Objects = new();
        public readonly HashSet<int> MeterChanges = new();
    }

    private enum Role { Short, HoldStart, HoldEnd, Pitch }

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
    private static readonly char[] HeaderSeparators = { ' ', '\t' };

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
        var lower = d.Trim().ToLowerInvariant();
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
        catch
        {
            return null;
        }

        foreach (var alias in GetDifficultyAliases(difficulty))
            foreach (var f in files)
                if (NameHasAlias(System.IO.Path.GetFileNameWithoutExtension(f), alias))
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

    public static BmsChart Parse(string path, bool headerOnly = false)
    {
        var chart = new BmsChart { Path = path };
        var dataLines = headerOnly ? null : new List<(int measure, string channel, string data)>();

        // #RANDOM n / #IF k / #ELSEIF / #ELSE / #ENDIF(#IFEND) / #ENDRANDOM: 중첩 분기를 스택으로 추적한다.
        var randomStack = new Stack<int>();
        var ifStack = new Stack<(bool outerSkip, bool branchTaken, bool active, int randomDepth)>();
        int loggedRoll = 1;
        bool skipping = false, sawRandom = false;

        // UTF-8, GBK(중국어), Shift-JIS(일본어), CP949(한국어) 자동 감지 적용
        foreach (var raw in EncodingHelper.ReadAllLinesSafe(path))
        {
            var line = raw.Trim().TrimStart('\uFEFF').Trim();
            if (!line.StartsWith("#", StringComparison.Ordinal)) continue;

            if (IsDirective(line, "#ENDIF") || IsDirective(line, "#IFEND"))
            {
                if (ifStack.Count > 0)
                {
                    var popped = ifStack.Pop();
                    while (randomStack.Count > popped.randomDepth) randomStack.Pop();
                }
                skipping = ifStack.Count > 0 && !ifStack.Peek().active;
                continue;
            }
            if (IsDirective(line, "#ENDRANDOM"))
            {
                int minDepth = ifStack.Count > 0 ? ifStack.Peek().randomDepth : 0;
                if (randomStack.Count > minDepth) randomStack.Pop();
                continue;
            }
            if (IsDirective(line, "#RANDOM"))
            {
                sawRandom = true;
                if (!skipping)
                {
                    loggedRoll = 1;
                    randomStack.Push(1);
                }
                continue;
            }
            if (IsDirective(line, "#SETRANDOM"))
            {
                sawRandom = true;
                if (!skipping)
                {
                    int fixedRoll = int.TryParse(line[10..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) && r > 0 ? r : 1;
                    loggedRoll = fixedRoll;
                    randomStack.Push(fixedRoll);
                }
                continue;
            }
            if (IsDirective(line, "#ELSEIF"))
            {
                sawRandom = true;
                if (ifStack.Count > 0)
                {
                    var (outerSkip, taken, _, randomDepth) = ifStack.Pop();
                    while (randomStack.Count > randomDepth) randomStack.Pop();
                    int roll = randomStack.Count > 0 ? randomStack.Peek() : 1;
                    bool matched = !outerSkip && !taken && IsRolledBranch(line[7..], roll);
                    ifStack.Push((outerSkip, taken || matched, matched, randomDepth));
                    skipping = !matched;
                }
                continue;
            }
            if (IsDirective(line, "#ELSE"))
            {
                sawRandom = true;
                if (ifStack.Count > 0)
                {
                    var (outerSkip, taken, _, randomDepth) = ifStack.Pop();
                    while (randomStack.Count > randomDepth) randomStack.Pop();
                    bool active = !outerSkip && !taken;
                    ifStack.Push((outerSkip, true, active, randomDepth));
                    skipping = !active;
                }
                continue;
            }
            if (IsDirective(line, "#IF"))
            {
                sawRandom = true;
                bool outerSkip = skipping;
                int roll = randomStack.Count > 0 ? randomStack.Peek() : 1;
                bool matched = !outerSkip && IsRolledBranch(line[3..], roll);
                ifStack.Push((outerSkip, matched, matched, randomStack.Count));
                skipping = !matched;
                continue;
            }
            if (skipping) continue;

            // #mmmcc:data — 채널 데이터 (오브젝트 폭은 헤더를 다 읽은 뒤 정한다)
            if (line.Length > 7 && line[6] == ':' && int.TryParse(line.AsSpan(1, 3), NumberStyles.None, CultureInfo.InvariantCulture, out var measure))
            {
                dataLines?.Add((measure, InternChannel(line.AsSpan(4, 2)), StripWhitespace(line[7..].Trim())));
                continue;
            }

            int space = line.IndexOfAny(HeaderSeparators);
            if (space < 0) continue;
            var key = line[1..space].ToUpperInvariant();
            var arg = line[(space + 1)..].Trim();
            if (key == "TITLE") chart.Title = TextSanitizer.Sanitize(arg);
            else if (key == "ARTIST") chart.Artist = TextSanitizer.Sanitize(arg);
            else if (key == "BPM" && TryDouble(arg, out var bpm) && bpm >= 0.1 && bpm <= 100000) chart.Bpm = bpm; // 비정상 BPM(0 이하·초저속·초고속)은 기본값 유지
            else if (key == "PLAYLEVEL" && TryPlayLevel(arg, out var lv)) chart.PlayLevel = lv;
            else if (headerOnly) continue;
            else if (key == "LNOBJ") chart.LnObj = arg.Trim('"').Trim().ToUpperInvariant();
            else if (key.StartsWith("WAV") && key.Length > 3 && key != "WAVCMD" && key != "WAVVOL")
            {
                var wavKey = key[3..].Trim();
                if (IsValidWavSlotId(wavKey)) chart.Wav[wavKey] = arg.Trim('"').Trim();
            }
            else if (key.StartsWith("BPM") && key.Length > 3 && TryDouble(arg, out var b) && b >= 0.1 && b <= 100000)
            {
                var bpmKey = key[3..].Trim();
                if (bpmKey.Length == 2 && IsValidWavSlotId(bpmKey)) chart.BpmTable[bpmKey] = b;
            }
        }

        if (sawRandom && !headerOnly)
            Core.Log.Warning($"[BMS] {System.IO.Path.GetFileName(path)}: #RANDOM/#IF가 있어 고정 분기({loggedRoll}번)만 변환합니다 (다른 분기의 노트는 무시)");
        if (headerOnly) return chart;

        int width = chart.Wav.Count > 0 ? Math.Max(2, chart.Wav.Keys.Max(k => k.Length)) : 2;
        if (chart.LnObj != null && chart.LnObj.Length > width)
            chart.LnObj = chart.LnObj[..width];
        int objectIndex = 0;
        foreach (var (measure, channel, data) in dataLines)
        {
            if (channel == "02")
            {
                // 4/4 기본 박자(#mmm02:1 또는 1.0)는 변환이 필요 없으므로 경고를 내지 않는다 (32차)
                if (!TryDouble(data, out var meter) || Math.Abs(meter - 1.0) >= 1e-6)
                    chart.MeterChanges.Add(measure);
                continue;
            }
            int w = (channel is "03" or "08" or "09") ? 2 : width; // 03(16진)·08(#BPMxx 2자리)·09(STOP 2자리)은 wav 폭과 무관하게 2자리 고정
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
        chart.Objects.Sort(CompareObjects);
        return chart;
    }

    private static bool IsDirective(string line, string directive) =>
        line.StartsWith(directive, StringComparison.OrdinalIgnoreCase)
        && (line.Length == directive.Length || line[directive.Length] is ' ' or '\t');

    private static bool IsValidWavSlotId(string key)
    {
        if (key.Length is not (2 or 3) || IsAllZero(key)) return false;
        foreach (char c in key)
            if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z'))) return false;
        return true;
    }

    private static bool IsRolledBranch(string arg, int roll) =>
        int.TryParse(arg.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var branch) && branch == roll;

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
        if (v.TryGetValue<double>(out var d)) return !double.IsNaN(d) && !double.IsInfinity(d) ? d : fallback;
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

    /// <summary>
    /// PPP JSON 생성. bgms[].sound는 CustomSongs.PrepareChart가 기반 곡 파일명으로 바꾸고,
    /// endPosition은 ExtendToMediaLength가 music.ogg/video.mp4 길이에 맞춰 늘린다.
    /// </summary>
    public static JsonObject Convert(BmsChart bms, string musicFileName, IList<string> laneChannels, JsonObject baseChart)
    {
        var log = System.IO.Path.GetFileName(bms.Path);

        // #WAV 테이블의 각 키에 대해 역할과 BGM 음원 여부를 한 번만 판정해 캐시한다.
        // 예전에는 수천 개 오브젝트 루프마다 RoleOf(ToLowerInvariant + Replace 3회)와 Path.GetFileName을 호출해 임시 문자열을 대량 할당했다 (29차).
        var wavRoles = new Dictionary<string, (Role role, bool isMusic)>(bms.Wav.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var kv in bms.Wav)
        {
            bool isMus = musicFileName != null && string.Equals(System.IO.Path.GetFileName(kv.Value), musicFileName, StringComparison.OrdinalIgnoreCase);
            wavRoles[kv.Key] = (ClassifyFileRole(kv.Value), isMus);
        }

        // BGM 시작 위치: 곡 음원을 가리키는 가장 앞선 오브젝트 (Parse에서 이미 위치순 정렬됨)
        double bgmPosition = 1;
        foreach (var o in bms.Objects)
        {
            if (IsNonAudioChannel(o.Channel)) continue;
            if (wavRoles.TryGetValue(o.Value, out var winfo) && winfo.isMusic) { bgmPosition = o.Position; break; }
        }

        // 레인 채널
        List<string> lanes = null;
        if (laneChannels != null)
        {
            lanes = new List<string>(4);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int totalValid = 0;
            for (int i = 0; i < laneChannels.Count; i++)
            {
                var ch = laneChannels[i];
                if (ch == null || ch.Length != 2) continue;
                string upper = ch.ToUpperInvariant();
                if (!seen.Add(upper)) continue;
                totalValid++;
                if (lanes.Count < 4) lanes.Add(upper);
            }
            if (totalValid > 4)
            {
                // 게임은 4라인(FourLines) 패턴이라 key 5 이상은 유효하지 않다
                Core.Log.Warning($"[BMS] {log}: info.txt lanes가 {totalValid}개 → 앞 4개만 사용");
            }
        }
        if (lanes == null || lanes.Count == 0)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < bms.Objects.Count; i++)
            {
                var o = bms.Objects[i];
                if (IsNonAudioChannel(o.Channel)) continue;
                if (wavRoles.TryGetValue(o.Value, out var wi) && (wi.isMusic || wi.role == Role.Pitch)) continue;
                used.Add(NoteChannel(o.Channel));
            }
            lanes = CollectMatchedChannels(DefaultChannelOrder, used);
            if (lanes.Count == 0)
            {
                lanes = CollectMatchedChannels(DefaultChannelOrder2P, used);
                if (lanes.Count > 0)
                    Core.Log.Warning($"[BMS] {log}: 1P 노트 채널이 없어 2P 채널({string.Join(",", lanes)})을 레인으로 씁니다");
            }
            if (lanes.Count > 4)
            {
                Core.Log.Warning($"[BMS] {log}: 노트 채널 {lanes.Count}개 ({string.Join(",", lanes)}) → 앞 4개만 사용. info.txt `lanes = ..`로 지정 가능");
                lanes.RemoveRange(4, lanes.Count - 4);
            }
        }
        var laneOf = new Dictionary<string, int>();
        for (int i = 0; i < lanes.Count; i++) laneOf[lanes[i]] = i + 1;

        var notes = new List<(double start, double? end, int key)>();
        var openHold = new Dictionary<string, (double pos, int lane)>();   // 채널 → 홀드 시작 (WAV 이름 규칙)
        var openLnType = new Dictionary<string, (double pos, int lane)>(); // LN 채널 → 시작 (LNTYPE 1)
        var lastShort = new Dictionary<string, int>();        // 채널 → 마지막 단노트 인덱스 (LNOBJ)
        int ignored = 0, unpaired = 0;

        foreach (var o in bms.Objects)
        {
            if (IsNonAudioChannel(o.Channel)) continue;
            var hasWav = wavRoles.TryGetValue(o.Value, out var wavInfo);
            if (hasWav && wavInfo.isMusic) continue;
            var channel = NoteChannel(o.Channel);
            double pos = o.Position;
            bool inLane = laneOf.TryGetValue(channel, out var lane);

            if (channel != o.Channel) // 51~59 / 61~69: LNTYPE 1 시작·끝 쌍
            {
                if (!inLane) { ignored++; continue; }
                if (openLnType.Remove(channel, out var s))
                {
                    if (pos > s.pos) notes.Add((s.pos, pos, lane));
                    else { notes.Add((s.pos, null, s.lane)); unpaired++; }
                }
                else openLnType[channel] = (pos, lane);
                continue;
            }
            if (bms.LnObj != null && string.Equals(o.Value, bms.LnObj, StringComparison.OrdinalIgnoreCase))
            {
                if (!inLane) { ignored++; continue; }
                if (lastShort.Remove(channel, out var idx))
                {
                    var prev = notes[idx];
                    if (pos > prev.start)
                    {
                        notes[idx] = (prev.start, pos, prev.key);
                        if (openHold.TryGetValue(channel, out var held) && held.pos >= prev.start && held.pos <= pos)
                        {
                            openHold.Remove(channel);
                            unpaired++;
                        }
                    }
                    else unpaired++;
                }
                continue;
            }

            var role = hasWav ? wavInfo.role : Role.Short;
            if (role == Role.Pitch)
            {
                notes.Add((pos, null, PitchKey));
                continue;
            }
            if (!inLane) { ignored++; continue; }

            switch (role)
            {
                case Role.HoldStart:
                    if (openHold.TryGetValue(channel, out var prevHold))
                    {
                        notes.Add((prevHold.pos, null, prevHold.lane));
                        unpaired++;
                    }
                    openHold[channel] = (pos, lane);
                    break;
                case Role.HoldEnd:
                    if (openHold.Remove(channel, out var start))
                    {
                        if (pos > start.pos) notes.Add((start.pos, pos, lane));
                        else { notes.Add((start.pos, null, start.lane)); unpaired++; }
                    }
                    else unpaired++;
                    break;
                default:
                    lastShort[channel] = notes.Count;
                    notes.Add((pos, null, lane));
                    break;
            }
        }

        // 끝이 없는 홀드는 단노트로
        foreach (var s in openHold.Values.Concat(openLnType.Values)) { notes.Add((s.pos, null, s.lane)); unpaired++; }

        notes.Sort((a, b) =>
        {
            int cmp = a.start.CompareTo(b.start);
            return cmp != 0 ? cmp : a.key.CompareTo(b.key);
        });

        // 같은 위치·같은 레인의 노트가 겹치면 게임에서 한 노트가 두 번 판정 대상이 된다
        // (BGM 채널에 키음을 겹쳐 쓰거나 같은 마디를 두 번 적은 BMS) → 하나만 남긴다.
        // 정렬된 순서에서 레인별 마지막 인덱스만 비교해 O(5) 및 1e-9 허용 오차로 1-ULP 차이도 안전하게 병합한다.
        int duplicates = 0;
        var lastIndexByKey = new Dictionary<int, int>(8);
        var unique = new List<(double start, double? end, int key)>(notes.Count);
        foreach (var n in notes)
        {
            if (!lastIndexByKey.TryGetValue(n.key, out var at) || Math.Abs(n.start - unique[at].start) >= 1e-9)
            {
                lastIndexByKey[n.key] = unique.Count;
                unique.Add(n);
                continue;
            }
            duplicates++;
            if ((n.end ?? n.start) > (unique[at].end ?? unique[at].start)) unique[at] = n;
        }
        if (duplicates > 0)
        {
            Core.Log.Warning($"[BMS] {log}: 같은 위치·레인에 겹친 노트 {duplicates}개를 하나로 합쳤습니다");
            notes = unique;
        }

        var noteArray = new JsonArray();
        double last = bgmPosition;
        int holds = 0, pitches = 0;
        foreach (var n in notes)
        {
            if (n.end != null) holds++;
            if (n.key == PitchKey) pitches++;
            last = Math.Max(last, n.end ?? n.start);
            noteArray.Add(new JsonObject
            {
                ["startPosition"] = n.start,
                ["endPosition"] = n.end,
                ["ticks"] = n.end is double e ? Ticks(n.start, e) : null,
                ["keys"] = new JsonArray(n.key),
                ["key"] = n.key,
                ["sound"] = "",
                ["type"] = 0,
            });
        }

        // BPM 변경: 03(16진 정수), 08(#BPMxx 참조). 0 이하 비정상 BPM은 무시(0으로 나누기 방지).
        var bpms = new JsonObject();
        bool hasStop = false;
        foreach (var o in bms.Objects)
        {
            if (o.Channel == "09") { hasStop = true; continue; }
            double? bpm = o.Channel == "03" && int.TryParse(o.Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex) ? hex
                : o.Channel == "08" && bms.BpmTable.TryGetValue(o.Value, out var t) ? t : null;
            if (bpm > 0) bpms[o.Position.ToString("R", CultureInfo.InvariantCulture)] = bpm.Value;
        }

        if (bms.MeterChanges.Count > 0)
        {
            var sortedMeters = new List<int>(bms.MeterChanges);
            sortedMeters.Sort();
            Core.Log.Warning($"[BMS] {log}: 박자 변경(#mmm02, 마디 {string.Join(",", sortedMeters)})은 미지원 → 4/4로 변환");
        }
        if (hasStop)
            Core.Log.Warning($"[BMS] {log}: STOP(09)은 미지원 → 무시");
        if (unpaired > 0)
            Core.Log.Warning($"[BMS] {log}: 짝이 맞지 않는 롱노트 오브젝트 {unpaired}개 (끝 없는 시작은 단노트로, 시작 없는 끝은 무시)");

        double initialBpm = double.IsFinite(bms.Bpm) && bms.Bpm > 0 ? bms.Bpm : 130;
        var lanesSb = new System.Text.StringBuilder(32);
        for (int i = 0; i < lanes.Count; i++)
        {
            if (i > 0) lanesSb.Append(',');
            lanesSb.Append(i + 1).Append('=').Append(lanes[i]);
        }
        Core.Log.Msg($"[BMS] {log}: 노트 {notes.Count} (롱 {holds}, 피치 {pitches}), 레인 [{lanesSb}], " +
                     $"bpm {initialBpm}, BGM 시작 {bgmPosition}, 무시한 오브젝트 {ignored}");

        return new JsonObject
        {
            ["initialBpm"] = initialBpm,
            ["ignoreShifts"] = false,
            ["bars"] = new JsonObject(),
            ["bpms"] = bpms,
            ["stops"] = new JsonObject(),
            ["scrolls"] = new JsonObject(),
            ["bgms"] = new JsonArray(new JsonObject { ["position"] = bgmPosition, ["sound"] = musicFileName ?? "music.ogg", ["column"] = 0 }),
            ["bgaPosition"] = ReadDouble(baseChart?["bgaPosition"], 0),
            ["notes"] = noteArray,
            ["sections"] = new JsonArray(new JsonObject { ["name"] = "NOTES", ["startPosition"] = 0 }),
            ["endPosition"] = Math.Ceiling(last) + 1,
            ["timeTriggeredEvents"] = new JsonArray(),
        };
    }

    /// <summary>
    /// startPos(마디 위치)에서 seconds초 뒤의 위치. 1마디 = 4박 = 240/BPM초이고, bpms(위치 → BPM) 변속을 구간별로 반영한다.
    /// 예전에는 초기 BPM 하나로만 계산해서, 뒤쪽에서 BPM이 빨라지는 곡은 endPosition이 모자라 곡이 중간에 끝났다.
    /// </summary>
    internal static double PositionAfterSeconds(double startPos, double seconds, double initialBpm, JsonObject bpms)
    {
        if (double.IsNaN(startPos) || double.IsInfinity(startPos)) startPos = 1;
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;

        var changes = new List<(double pos, int order, double bpm)>();
        if (bpms != null)
        {
            int order = 0;
            foreach (var kv in bpms)
            {
                // 값의 내부 형식(int/double/JsonElement)과 무관하게 읽는다 (ReadDouble 설명 참고)
                double b = ReadDouble(kv.Value, 0);
                if (TryDouble(kv.Key, out var p) && p >= 0 && b >= 0.1 && b <= 100000)
                    changes.Add((p, order++, b));
            }
            changes.Sort((a, c) =>
            {
                int cmp = a.pos.CompareTo(c.pos);
                return cmp != 0 ? cmp : a.order.CompareTo(c.order);
            });
        }

        double bpm = double.IsFinite(initialBpm) && initialBpm >= 0.1 && initialBpm <= 100000 ? initialBpm : 120;
        int i = 0;
        while (i < changes.Count && changes[i].pos <= startPos) bpm = changes[i++].bpm; // 시작 위치에서 이미 적용 중인 BPM
        double pos = startPos, remaining = Math.Max(seconds, 0);
        while (i < changes.Count)
        {
            double secondsPerMeasure = 240.0 / bpm;
            double segmentSeconds = (changes[i].pos - pos) * secondsPerMeasure;
            if (segmentSeconds >= remaining) break;
            remaining -= segmentSeconds;
            pos = changes[i].pos;
            bpm = changes[i].bpm;
            i++;
        }
        double result = pos + remaining * bpm / 240.0;
        return double.IsFinite(result) ? result : startPos;
    }

    private const int MaxTicksPerNote = 65536;

    /// <summary>롱노트 판정 틱: 시작부터 끝 직전까지 1/16마디 간격 (실측 원본과 동일).</summary>
    private static JsonArray Ticks(double start, double end)
    {
        var ticks = new JsonArray();
        if (end <= start) return ticks;
        for (int i = 0; i < MaxTicksPerNote && start + i / 16.0 < end - 1e-9; i++)
            ticks.Add(start + i / 16.0);
        return ticks;
    }

    /// <summary>LN 채널(5x/6x)을 일반 노트 채널(1x/2x)로 (상수 매핑으로 문자열 할당 제거).</summary>
    private static string NoteChannel(string channel) => channel switch
    {
        "51" => "11", "52" => "12", "53" => "13", "54" => "14", "55" => "15", "56" => "16", "57" => "17", "58" => "18", "59" => "19",
        "61" => "21", "62" => "22", "63" => "23", "64" => "24", "65" => "25", "66" => "26", "67" => "27", "68" => "28", "69" => "29",
        _ => channel,
    };

    private static string StripWhitespace(string s)
    {
        if (s.IndexOfAny(HeaderSeparators) < 0) return s;
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var c in s)
            if (c is not (' ' or '\t')) sb.Append(c);
        return sb.ToString();
    }

    /// <summary>
    /// 키음 파일명 기반 역할 판정 (다국어 지원: 한국어, 영어, 중국어, 일본어).
    /// stackalloc 버퍼에 단일 패스 정규화해 임시 문자열 할당 없이 분류한다 (30차).
    /// </summary>
    private static Role ClassifyFileRole(string file)
    {
        if (string.IsNullOrEmpty(file)) return Role.Short;
        var name = System.IO.Path.GetFileNameWithoutExtension(file.AsSpan());
        if (name.IsEmpty) return Role.Short;
        Span<char> buf = name.Length <= 128 ? stackalloc char[128] : new char[name.Length];
        int len = 0;
        foreach (var c in name)
        {
            if (c is ' ' or '_' or '-') continue;
            buf[len++] = char.ToLowerInvariant(c);
        }
        var normalized = buf[..len];
        if (normalized.Contains("pitch", StringComparison.Ordinal) || normalized.Contains("피치", StringComparison.Ordinal) ||
            normalized.Contains("滑音", StringComparison.Ordinal) || normalized.Contains("音高", StringComparison.Ordinal))
            return Role.Pitch;
        if (normalized.Contains("홀드시작", StringComparison.Ordinal) || normalized.Contains("holdstart", StringComparison.Ordinal) ||
            normalized.Contains("longstart", StringComparison.Ordinal) || normalized.Contains("长条开始", StringComparison.Ordinal) ||
            normalized.Contains("长按开始", StringComparison.Ordinal) || normalized.Contains("ホールド開始", StringComparison.Ordinal))
            return Role.HoldStart;
        if (normalized.Contains("홀드끝", StringComparison.Ordinal) || normalized.Contains("holdend", StringComparison.Ordinal) ||
            normalized.Contains("longend", StringComparison.Ordinal) || normalized.Contains("长条结束", StringComparison.Ordinal) ||
            normalized.Contains("长按结束", StringComparison.Ordinal) || normalized.Contains("ホールド終了", StringComparison.Ordinal))
            return Role.HoldEnd;
        return Role.Short;
    }

    private static bool TryDouble(string s, out double v) =>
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
