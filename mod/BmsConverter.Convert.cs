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
        var wavRoles = ReadWavRoles(bms, musicFileName);

        double bgmPosition = FindMusicPosition(bms, wavRoles);
        var lanes = ChooseLanes(bms, laneChannels, wavRoles, log);
        var placer = new NotePlacer(bms.LnObj, lanes, wavRoles);
        foreach (var o in bms.Objects) placer.Place(o);
        placer.CloseOpenNotes();
        var notes = MergeOverlaps(placer.Notes, log);

        double initialBpm = double.IsFinite(bms.Bpm) && bms.Bpm > 0 ? bms.Bpm : DefaultBpm;
        var stops = ReadStops(bms, out int unknownStops);
        var bpmChanges = ReadBpmChanges(bms, initialBpm);
        var bpms = new JsonObject();
        foreach (var (pos, bpm) in bpmChanges) bpms[ChartTiming.Key(pos)] = bpm;
        var bars = Bars(bms, initialBpm, bpmChanges);
        int tightStops = AddStops(bms, initialBpm, bpms, bpmChanges, stops, notes, bgmPosition);

        if (unknownStops > 0)
            Core.Log.Warning($"[BMS] {log}: #STOPxx 정의가 없는 정지(09) {unknownStops}개 → 무시");
        if (tightStops > 0)
            Core.Log.Warning($"[BMS] {log}: 정지(09) {tightStops}개는 너무 길거나 바로 뒤에 노트가 붙어 있어 그 노트 시각이 조금 어긋날 수 있습니다");
        if (placer.Unpaired > 0)
            Core.Log.Warning($"[BMS] {log}: 짝이 맞지 않는 롱노트 오브젝트 {placer.Unpaired}개 (끝 없는 시작은 단노트로, 시작 없는 끝은 무시)");

        var noteArray = ToNoteArray(notes, bms, bgmPosition, out double last, out int holds, out int pitches);
        Core.Log.Msg($"[BMS] {log}: 노트 {notes.Count} (롱 {holds}, 피치 {pitches}), 레인 [{DescribeLanes(lanes)}], " +
                     $"bpm {initialBpm} (변속 {bpmChanges.Count}, 박자 변경 {bars.Count}마디, 정지 {stops.Count}), BGM 시작 {bgmPosition}, 무시한 오브젝트 {placer.Ignored}");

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

    /// <summary>BGM 시작 위치: 곡 음원을 가리키는 가장 앞선 오브젝트 (Parse에서 이미 위치순 정렬됨). 없으면 1마디.</summary>
    private static double FindMusicPosition(BmsChart bms, Dictionary<string, (Role role, bool isMusic)> wavRoles)
    {
        foreach (var o in bms.Objects)
        {
            if (!IsNonAudioChannel(o.Channel) && wavRoles.TryGetValue(o.Value, out var wav) && wav.isMusic) return o.Position;
        }
        return 1;
    }

    private static JsonArray ToNoteArray(List<(double start, double? end, int key)> notes, BmsChart bms, double bgmPosition, out double last, out int holds, out int pitches)
    {
        var array = new JsonArray();
        last = bgmPosition;
        holds = pitches = 0;
        foreach (var n in notes)
        {
            if (n.end != null) holds++;
            if (n.key == PitchKey) pitches++;
            last = Math.Max(last, n.end ?? n.start);
            array.Add(new JsonObject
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
        return array;
    }

    private static string DescribeLanes(IReadOnlyList<string> lanes)
    {
        var sb = new System.Text.StringBuilder(lanes.Count * 5);
        for (int i = 0; i < lanes.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(i + 1).Append('=').Append(lanes[i]);
        }
        return sb.ToString();
    }

    /// <summary>위치순 (자리, 값) 목록에 더한다. 같은 자리에 겹쳐 적으면 뒤엣것이 이긴다.</summary>
    private static void AddLastWins(List<(double pos, double value)> list, double pos, double value)
    {
        if (list.Count > 0 && Math.Abs(list[^1].pos - pos) < 1e-9) list[^1] = (pos, value);
        else list.Add((pos, value));
    }

    private static List<(double pos, double length)> ReadStops(BmsChart bms, out int unknown)
    {
        var stops = new List<(double pos, double length)>();
        unknown = 0;
        foreach (var o in bms.Objects)
        {
            if (o.Channel != "09") continue;
            if (bms.StopTable.TryGetValue(o.Value, out var length)) AddLastWins(stops, o.Position, length);
            else unknown++;
        }
        return stops;
    }

    /// <summary>
    /// BPM 변경: 03(16진 정수), 08(#BPMxx/#BPMxxx 참조). 0 이하 비정상 BPM은 무시(0으로 나누기 방지).
    /// 실제 BPM 변화가 없는(초기 BPM과 동일한 값만 반복하는) 비변속 곡은 비워서 기존 고정 BPM 경로를 유지한다.
    /// </summary>
    private static List<(double pos, double bpm)> ReadBpmChanges(BmsChart bms, double initialBpm)
    {
        var written = new List<(double pos, double bpm)>();
        foreach (var o in bms.Objects)
        {
            double bpm;
            if (o.Channel == "03" && int.TryParse(o.Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex)) bpm = hex;
            else if (o.Channel != "08" || !bms.BpmTable.TryGetValue(o.Value, out bpm)) continue;
            if (double.IsFinite(bpm) && bpm > 0) AddLastWins(written, o.Position, bpm);
        }

        double active = initialBpm;
        var changes = new List<(double pos, double bpm)>();
        foreach (var change in written)
        {
            if (Math.Abs(change.bpm - active) <= 1e-9) continue;
            changes.Add(change);
            active = change.bpm;
        }
        return changes;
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
