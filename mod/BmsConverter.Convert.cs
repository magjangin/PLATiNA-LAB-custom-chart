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
                ["ticks"] = n.end is double e ? Ticks(n.start, e) : null,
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
        bool hasStop = false;
        foreach (var o in bms.Objects)
        {
            if (o.Channel == "09") { hasStop = true; continue; }
            double? bpm = o.Channel == "03" && int.TryParse(o.Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex) ? hex
                : o.Channel == "08" && bms.BpmTable.TryGetValue(o.Value, out var t) ? t : null;
            if (bpm > 0)
            {
                if (rawBpmChanges.Count > 0 && Math.Abs(rawBpmChanges[^1].pos - o.Position) < 1e-9)
                    rawBpmChanges[^1] = (o.Position, bpm.Value);
                else
                    rawBpmChanges.Add((o.Position, bpm.Value));
            }
        }

        var bpms = new JsonObject();
        double activeBpm = initialBpm;
        foreach (var (pos, bpm) in rawBpmChanges)
        {
            if (Math.Abs(bpm - activeBpm) > 1e-9)
            {
                bpms[pos.ToString("R", CultureInfo.InvariantCulture)] = bpm;
                activeBpm = bpm;
            }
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

        double bpm = double.IsFinite(initialBpm) && initialBpm >= 0.1 && initialBpm <= 100000 ? initialBpm : 120;

        // 비변속 곡 빠른 경로: 기존 고정 BPM 공식(startPos + seconds * bpm / 240) 직접 사용
        if (bpms == null || bpms.Count == 0)
        {
            double direct = startPos + Math.Max(seconds, 0) * bpm / 240.0;
            return double.IsFinite(direct) ? direct : startPos;
        }

        var changes = new List<(double pos, int order, double bpm)>(bpms.Count);
        bool hasEffectiveChange = false;
        int order = 0;
        foreach (var kv in bpms)
        {
            // 값의 내부 형식(int/double/JsonElement)과 무관하게 읽는다 (ReadDouble 설명 참고)
            double b = ReadDouble(kv.Value, 0);
            if (TryDouble(kv.Key, out var p) && p >= 0 && b >= 0.1 && b <= 100000)
            {
                changes.Add((p, order++, b));
                if (Math.Abs(b - bpm) > 1e-9) hasEffectiveChange = true;
            }
        }
        if (!hasEffectiveChange)
        {
            double direct = startPos + Math.Max(seconds, 0) * bpm / 240.0;
            return double.IsFinite(direct) ? direct : startPos;
        }
        changes.Sort((a, c) =>
        {
            int cmp = a.pos.CompareTo(c.pos);
            return cmp != 0 ? cmp : a.order.CompareTo(c.order);
        });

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

    /// <summary>두 위치(마디) 사이의 시간(초). PositionAfterSeconds의 반대 방향이며 같은 규칙(4/4, bpms 변속)을 쓴다.</summary>
    internal static double SecondsBetween(double from, double to, double initialBpm, JsonObject bpms)
    {
        if (!double.IsFinite(from) || !double.IsFinite(to) || to <= from) return 0;
        double bpm = double.IsFinite(initialBpm) && initialBpm >= 0.1 && initialBpm <= 100000 ? initialBpm : 120;
        var changes = new List<(double pos, int order, double bpm)>();
        if (bpms != null)
            foreach (var kv in bpms)
            {
                double b = ReadDouble(kv.Value, 0);
                if (TryDouble(kv.Key, out var p) && p >= 0 && b >= 0.1 && b <= 100000) changes.Add((p, changes.Count, b));
            }
        changes.Sort((a, c) => a.pos != c.pos ? a.pos.CompareTo(c.pos) : a.order.CompareTo(c.order));
        double pos = from, seconds = 0;
        foreach (var change in changes)
        {
            if (change.pos >= to) break;
            if (change.pos > pos) { seconds += (change.pos - pos) * 240.0 / bpm; pos = change.pos; }
            bpm = change.bpm;
        }
        return seconds + (to - pos) * 240.0 / bpm;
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
}
