using System.Globalization;
using System.Text.Json.Nodes;

namespace PLATiNALAB.Mod;

internal static partial class BmsConverter
{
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
                // 122차: 이 채널의 직전 노트가 롱노트가 됐으므로 뒤따르는 #LNOBJ가 그 앞의 단노트를 롱노트 너머로 늘리지 않게 한다
                lastShort.Remove(channel);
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
                else unpaired++; // 122차: 앞선 단노트가 없는 #LNOBJ 끝도 짝 안 맞는 오브젝트로 센다 (경고 집계 누락)
                continue;
            }

            var role = hasWav ? wavInfo.role : Role.Short;
            if (role == Role.Pitch)
            {
                notes.Add((pos, null, PitchKey));
                continue;
            }
            if (!inLane) { ignored++; continue; }

            // 122차: 홀드 시작·끝도 이 채널의 "직전 노트"다 → #LNOBJ가 홀드 앞 단노트를 홀드를 가로질러 늘리던 문제 방지
            if (role is Role.HoldStart or Role.HoldEnd) lastShort.Remove(channel);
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
        foreach (var s in openHold.Values) { notes.Add((s.pos, null, s.lane)); unpaired++; }
        foreach (var s in openLnType.Values) { notes.Add((s.pos, null, s.lane)); unpaired++; }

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
                ["ticks"] = n.end is double e ? Ticks(n.start, e, bms.MeterChanges) : null,
                ["keys"] = new JsonArray(n.key),
                ["key"] = n.key,
                ["sound"] = "",
                ["type"] = 0,
            });
        }

        double initialBpm = double.IsFinite(bms.Bpm) && bms.Bpm > 0 ? bms.Bpm : 130;

        // BPM 변경: 03(16진 정수), 08(#BPMxx/#BPMxxx 참조). 0 이하 비정상 BPM은 무시(0으로 나누기 방지).
        // 실제 BPM 변화가 없는(초기 BPM과 동일한 값만 반복하는) 비변속 곡은 bpms를 비워 기존 고정 BPM 경로를 유지한다.
        var rawBpmChanges = new List<(double pos, double bpm)>();
        var stops = new List<(double pos, double length)>();
        int unknownStops = 0;
        foreach (var o in bms.Objects)
        {
            if (o.Channel == "09")
            {
                if (!bms.StopTable.TryGetValue(o.Value, out var length)) unknownStops++;
                else if (stops.Count > 0 && Math.Abs(stops[^1].pos - o.Position) < 1e-9) stops[^1] = (o.Position, length); // 겹쳐 적으면 뒤엣것
                else stops.Add((o.Position, length));
                continue;
            }
            double? bpm = o.Channel == "03" && int.TryParse(o.Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex) ? hex
                : o.Channel == "08" && bms.BpmTable.TryGetValue(o.Value, out var t) ? t : null;
            if (bpm is { } bv && double.IsFinite(bv) && bv > 0)
            {
                if (rawBpmChanges.Count > 0 && Math.Abs(rawBpmChanges[^1].pos - o.Position) < 1e-9)
                    rawBpmChanges[^1] = (o.Position, bv);
                else
                    rawBpmChanges.Add((o.Position, bv));
            }
        }

        var bpms = new JsonObject();
        var bpmChanges = new List<(double pos, double bpm)>();
        double activeBpm = initialBpm;
        foreach (var (pos, bpm) in rawBpmChanges)
        {
            if (Math.Abs(bpm - activeBpm) > 1e-9)
            {
                bpms[ChartTiming.Key(pos)] = bpm;
                bpmChanges.Add((pos, bpm));
                activeBpm = bpm;
            }
        }
        var bars = Bars(bms, initialBpm, bpmChanges);
        int tightStops = AddStops(bms, initialBpm, bpms, bpmChanges, stops, notes, bgmPosition);

        if (unknownStops > 0)
            Core.Log.Warning($"[BMS] {log}: #STOPxx 정의가 없는 정지(09) {unknownStops}개 → 무시");
        if (tightStops > 0)
            Core.Log.Warning($"[BMS] {log}: 정지(09) {tightStops}개는 너무 길거나 바로 뒤에 노트가 붙어 있어 그 노트 시각이 조금 어긋날 수 있습니다");
        if (unpaired > 0)
            Core.Log.Warning($"[BMS] {log}: 짝이 맞지 않는 롱노트 오브젝트 {unpaired}개 (끝 없는 시작은 단노트로, 시작 없는 끝은 무시)");

        var lanesSb = new System.Text.StringBuilder(32);
        for (int i = 0; i < lanes.Count; i++)
        {
            if (i > 0) lanesSb.Append(',');
            lanesSb.Append(i + 1).Append('=').Append(lanes[i]);
        }
        Core.Log.Msg($"[BMS] {log}: 노트 {notes.Count} (롱 {holds}, 피치 {pitches}), 레인 [{lanesSb}], " +
                     $"bpm {initialBpm} (변속 {bpmChanges.Count}, 박자 변경 {bars.Count}마디, 정지 {stops.Count}), BGM 시작 {bgmPosition}, 무시한 오브젝트 {ignored}");

        return new JsonObject
        {
            ["initialBpm"] = initialBpm,
            ["ignoreShifts"] = false,
            ["bars"] = bars,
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

    /// <summary>#mmm02 → PPP bars. 게임이 한 박을 마이크로초로 잘라 쓰므로 그 마디의 BPM에 맞는 분수를 고른다.</summary>
    private static JsonObject Bars(BmsChart bms, double initialBpm, List<(double pos, double bpm)> bpmChanges)
    {
        var bars = new JsonObject();
        var measures = new List<int>(bms.MeterChanges.Keys);
        measures.Sort();
        foreach (int measure in measures)
        {
            var (numerator, denominator) = ChartTiming.MeterFraction(bms.MeterChanges[measure], BpmAt(measure + 1, initialBpm, bpmChanges));
            bars[(measure + 1).ToString(CultureInfo.InvariantCulture)] = new JsonObject { ["numerator"] = numerator, ["denominator"] = denominator };
        }
        return bars;
    }

    /// <summary>그 자리에서 쓰는 BPM. bpmChanges는 위치순이라 이분 탐색한다(정지마다 앞에서부터 훑으면 정지 수 × 변속 수만큼 걸렸다).</summary>
    private static double BpmAt(double position, double initialBpm, List<(double pos, double bpm)> bpmChanges)
    {
        int low = 0, high = bpmChanges.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (bpmChanges[middle].pos > position + 1e-9) high = middle;
            else low = middle + 1;
        }
        return low == 0 ? initialBpm : bpmChanges[low - 1].bpm;
    }

    /// <summary>정지마다 뒤에서 가장 가까운 오브젝트 앞까지의 빈틈에 저속 구간을 넣는다. 같은 자리의 변속은 정지보다 먼저 적용된다(BMS 규칙).</summary>
    /// <returns>정확히 넣지 못한 정지 수</returns>
    private static int AddStops(BmsChart bms, double initialBpm, JsonObject bpms, List<(double pos, double bpm)> bpmChanges,
        List<(double pos, double length)> stops, List<(double start, double? end, int key)> notes, double bgmPosition)
    {
        if (stops.Count == 0) return 0;
        var points = new List<double> { bgmPosition };
        foreach (var n in notes) { points.Add(n.start); if (n.end is double e) points.Add(e); }
        foreach (var change in bpmChanges) points.Add(change.pos);
        foreach (var stop in stops) points.Add(stop.pos);
        points.Sort();

        int tight = 0;
        foreach (var (at, length) in stops)
        {
            int i = points.BinarySearch(at + 1e-9);
            if (i < 0) i = ~i;
            double next = Math.Floor(at + 1e-9) + 1; // 마디 경계
            if (i < points.Count && points[i] < next) next = points[i];
            double bpm = BpmAt(at, initialBpm, bpmChanges);
            double measureLength = bms.MeterChanges.TryGetValue((int)Math.Floor(at + 1e-9) - 1, out var m) ? m : 1;
            if (!ChartTiming.AddStop(bpms, at, next, length / 192.0 * 240.0 / bpm, bpm, measureLength)) tight++;
        }
        return tight;
    }

    private const int MaxTicksPerNote = 65536;

    /// <summary>롱노트 판정 틱: 시작부터 끝 직전까지 4/4 마디의 1/16 간격 (실측 원본과 동일). 박자가 바뀐 마디에서도 시간 간격은 같게 둔다.</summary>
    private static JsonArray Ticks(double start, double end, Dictionary<int, double> meters)
    {
        var ticks = new JsonArray();
        if (!double.IsFinite(start) || !double.IsFinite(end) || end <= start) return ticks;
        if (meters.Count == 0)
        {
            for (int i = 0; i < MaxTicksPerNote && start + i / 16.0 < end - 1e-9; i++)
                ticks.Add(start + i / 16.0);
            return ticks;
        }
        // 마디마다 "이 마디에 들어온 틱 위치"를 새로 잡아 오차가 쌓이지 않게 한다. carry = 마디 시작에서 다음 틱까지 (4/4 마디 = 1)
        double from = start, carry = 0;
        while (from < end - 1e-9 && ticks.Count < MaxTicksPerNote)
        {
            double head = Math.Floor(from + 1e-9);
            if (head < int.MinValue + 1.0 || head > int.MaxValue - 1.0) break;
            double length = meters.TryGetValue((int)head - 1, out var m) && double.IsFinite(m) && m > 0 ? m : 1;
            double left = (head + 1 - from) * length; // 이 마디에 남은 길이
            int i = 0;
            for (; ticks.Count < MaxTicksPerNote && carry + i / 16.0 < left - 1e-9; i++)
            {
                double pos = from + (carry + i / 16.0) / length;
                if (pos >= end - 1e-9) return ticks;
                ticks.Add(pos);
            }
            carry = Math.Max(carry + i / 16.0 - left, 0);
            from = head + 1;
        }
        return ticks;
    }

    /// <summary>LN 채널(5x/6x)을 일반 노트 채널(1x/2x)로 (상수 매핑으로 문자열 할당 제거).</summary>
    private static string NoteChannel(string channel) => channel switch
    {
        "51" => "11", "52" => "12", "53" => "13", "54" => "14", "55" => "15", "56" => "16", "57" => "17", "58" => "18", "59" => "19",
        "61" => "21", "62" => "22", "63" => "23", "64" => "24", "65" => "25", "66" => "26", "67" => "27", "68" => "28", "69" => "29",
        _ => channel,
    };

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
        // "hold 시작"은 STARGAZER 차트의 표기다. 차트를 옮겨 와도 롱노트로 읽는다(커스텀 모드 네 곳이 같은 이름을 받는다).
        if (normalized.Contains("홀드시작", StringComparison.Ordinal) || normalized.Contains("hold시작", StringComparison.Ordinal) || normalized.Contains("holdstart", StringComparison.Ordinal) ||
            normalized.Contains("longstart", StringComparison.Ordinal) || normalized.Contains("长条开始", StringComparison.Ordinal) ||
            normalized.Contains("长按开始", StringComparison.Ordinal) || normalized.Contains("ホールド開始", StringComparison.Ordinal))
            return Role.HoldStart;
        if (normalized.Contains("홀드끝", StringComparison.Ordinal) || normalized.Contains("hold끝", StringComparison.Ordinal) || normalized.Contains("holdend", StringComparison.Ordinal) ||
            normalized.Contains("longend", StringComparison.Ordinal) || normalized.Contains("长条结束", StringComparison.Ordinal) ||
            normalized.Contains("长按结束", StringComparison.Ordinal) || normalized.Contains("ホールド終了", StringComparison.Ordinal))
            return Role.HoldEnd;
        return Role.Short;
    }
}
