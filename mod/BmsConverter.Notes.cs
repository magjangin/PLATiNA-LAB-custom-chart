namespace PLATiNALAB.Mod;

// BMS 오브젝트 → 레인에 놓인 노트(단노트·롱노트·피치).
internal static partial class BmsConverter
{
    /// <summary>
    /// #WAV 테이블의 각 키에 대해 역할과 BGM 음원 여부를 한 번만 판정해 캐시한다.
    /// 예전에는 수천 개 오브젝트 루프마다 RoleOf(ToLowerInvariant + Replace 3회)와 Path.GetFileName을 호출해 임시 문자열을 대량 할당했다 (29차).
    /// </summary>
    private static Dictionary<string, (Role role, bool isMusic)> ReadWavRoles(BmsChart bms, string musicFileName)
    {
        var roles = new Dictionary<string, (Role role, bool isMusic)>(bms.Wav.Count, StringComparer.OrdinalIgnoreCase);
        ReadOnlySpan<char> musicSpan = musicFileName.AsSpan();
        bool hasMusicName = !musicSpan.IsEmpty;
        foreach (var kv in bms.Wav)
        {
            bool isMusic = hasMusicName && System.IO.Path.GetFileName(kv.Value.AsSpan()).Equals(musicSpan, StringComparison.OrdinalIgnoreCase);
            roles[kv.Key] = (ClassifyFileRole(kv.Value), isMusic);
        }
        return roles;
    }

    /// <summary>1~4번 라인에 쓸 채널. info.txt `lanes`가 먼저고, 없으면 노트가 있는 채널을 왼쪽부터 쓴다.</summary>
    private static List<string> ChooseLanes(BmsChart bms, IList<string> laneChannels, Dictionary<string, (Role role, bool isMusic)> wavRoles, string log)
    {
        var lanes = new List<string>(4);
        if (laneChannels != null)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var channel in laneChannels)
            {
                if (channel == null || channel.Length != 2 || !seen.Add(channel)) continue;
                if (lanes.Count < 4) lanes.Add(channel.ToUpperInvariant());
            }
            // 게임은 4라인(FourLines) 패턴이라 key 5 이상은 유효하지 않다
            if (seen.Count > 4)
                Core.Log.Warning($"[BMS] {log}: info.txt lanes가 {seen.Count}개 → 앞 4개만 사용");
        }
        if (lanes.Count > 0) return lanes;

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in bms.Objects)
        {
            if (IsNonAudioChannel(o.Channel)) continue;
            if (wavRoles.TryGetValue(o.Value, out var wav) && (wav.isMusic || wav.role == Role.Pitch)) continue;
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
        return lanes;
    }

    /// <summary>
    /// 오브젝트를 위치순으로 받아 노트로 놓는다. 롱노트는 세 가지로 적힌다:
    /// 키음 이름(홀드 시작/끝), LN 채널(5x·6x)의 시작·끝 쌍, #LNOBJ 끝 표식.
    /// </summary>
    private sealed class NotePlacer
    {
        public readonly List<(double start, double? end, int key)> Notes = new();
        public int Ignored { get; private set; }
        public int Unpaired { get; private set; }

        private readonly string _lnObj;
        private readonly Dictionary<string, (Role role, bool isMusic)> _wavRoles;
        private readonly Dictionary<string, int> _laneOf = new();
        private readonly Dictionary<string, (double pos, int lane)> _openHold = new();   // 채널 → 홀드 시작 (WAV 이름 규칙)
        private readonly Dictionary<string, (double pos, int lane)> _openLnType = new(); // LN 채널 → 시작 (LNTYPE 1)
        private readonly Dictionary<string, int> _lastShort = new();                     // 채널 → 마지막 단노트 인덱스 (LNOBJ)

        public NotePlacer(string lnObj, List<string> lanes, Dictionary<string, (Role role, bool isMusic)> wavRoles)
        {
            _lnObj = lnObj;
            _wavRoles = wavRoles;
            for (int i = 0; i < lanes.Count; i++) _laneOf[lanes[i]] = i + 1;
        }

        public void Place(BmsObject o)
        {
            if (IsNonAudioChannel(o.Channel)) return;
            bool hasWav = _wavRoles.TryGetValue(o.Value, out var wav);
            if (hasWav && wav.isMusic) return;

            var channel = NoteChannel(o.Channel);
            bool isLnChannel = channel != o.Channel; // 51~59 / 61~69: LNTYPE 1 시작·끝 쌍
            bool isLnObj = !isLnChannel && _lnObj != null && string.Equals(o.Value, _lnObj, StringComparison.OrdinalIgnoreCase);
            var role = hasWav ? wav.role : Role.Short;
            if (!isLnChannel && !isLnObj && role == Role.Pitch)
            {
                Notes.Add((o.Position, null, PitchKey));
                return;
            }
            if (!_laneOf.TryGetValue(channel, out int lane))
            {
                Ignored++;
                return;
            }

            if (isLnChannel) PlaceLnChannel(channel, lane, o.Position);
            else if (isLnObj) PlaceLnObjEnd(channel, o.Position);
            else if (role == Role.HoldStart) PlaceHoldStart(channel, lane, o.Position);
            else if (role == Role.HoldEnd) PlaceHoldEnd(channel, lane, o.Position);
            else
            {
                _lastShort[channel] = Notes.Count;
                Notes.Add((o.Position, null, lane));
            }
        }

        /// <summary>끝이 없는 홀드는 단노트로.</summary>
        public void CloseOpenNotes()
        {
            foreach (var start in _openHold.Values) AddOrphanStart(start);
            foreach (var start in _openLnType.Values) AddOrphanStart(start);
        }

        // 122차: 롱노트(LN 채널·홀드 시작·홀드 끝)도 이 채널의 "직전 노트"다. _lastShort를 비워 두지 않으면
        // 뒤따르는 #LNOBJ가 그 앞의 단노트를 롱노트 너머로 늘린다.
        private void PlaceLnChannel(string channel, int lane, double pos)
        {
            _lastShort.Remove(channel);
            if (_openLnType.Remove(channel, out var start)) AddHold(start, pos, lane);
            else _openLnType[channel] = (pos, lane);
        }

        private void PlaceHoldStart(string channel, int lane, double pos)
        {
            _lastShort.Remove(channel);
            if (_openHold.TryGetValue(channel, out var open)) AddOrphanStart(open);
            _openHold[channel] = (pos, lane);
        }

        private void PlaceHoldEnd(string channel, int lane, double pos)
        {
            _lastShort.Remove(channel);
            if (_openHold.Remove(channel, out var start)) AddHold(start, pos, lane);
            else Unpaired++;
        }

        private void PlaceLnObjEnd(string channel, double pos)
        {
            // 122차: 앞선 단노트가 없는 #LNOBJ 끝도 짝 안 맞는 오브젝트로 센다 (경고 집계 누락)
            if (!_lastShort.Remove(channel, out int index) || pos <= Notes[index].start)
            {
                Unpaired++;
                return;
            }
            var note = Notes[index];
            Notes[index] = (note.start, pos, note.key);
            if (_openHold.TryGetValue(channel, out var held) && held.pos >= note.start && held.pos <= pos)
            {
                _openHold.Remove(channel);
                Unpaired++;
            }
        }

        private void AddHold((double pos, int lane) start, double end, int lane)
        {
            if (end > start.pos) Notes.Add((start.pos, end, lane));
            else AddOrphanStart(start);
        }

        private void AddOrphanStart((double pos, int lane) start)
        {
            Notes.Add((start.pos, null, start.lane));
            Unpaired++;
        }
    }

    /// <summary>
    /// 같은 위치·같은 레인의 노트가 겹치면 게임에서 한 노트가 두 번 판정 대상이 된다
    /// (BGM 채널에 키음을 겹쳐 쓰거나 같은 마디를 두 번 적은 BMS) → 긴 것 하나만 남긴다.
    /// 정렬된 순서에서 레인별 마지막 인덱스만 비교하고, 1e-9 허용 오차로 1-ULP 차이도 병합한다.
    /// </summary>
    private static List<(double start, double? end, int key)> MergeOverlaps(List<(double start, double? end, int key)> notes, string log)
    {
        notes.Sort(static (a, b) =>
        {
            int cmp = a.start.CompareTo(b.start);
            return cmp != 0 ? cmp : a.key.CompareTo(b.key);
        });

        var lastIndexByKey = new Dictionary<int, int>(8);
        var unique = new List<(double start, double? end, int key)>(notes.Count);
        foreach (var n in notes)
        {
            if (!lastIndexByKey.TryGetValue(n.key, out var at) || Math.Abs(n.start - unique[at].start) >= 1e-9)
            {
                lastIndexByKey[n.key] = unique.Count;
                unique.Add(n);
            }
            else if ((n.end ?? n.start) > (unique[at].end ?? unique[at].start)) unique[at] = n;
        }
        int merged = notes.Count - unique.Count;
        if (merged > 0)
            Core.Log.Warning($"[BMS] {log}: 같은 위치·레인에 겹친 노트 {merged}개를 하나로 합쳤습니다");
        return unique;
    }
}
