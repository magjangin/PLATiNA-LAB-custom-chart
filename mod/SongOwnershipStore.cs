using System.Collections.Concurrent;

namespace PLATiNALAB.Mod;

/// <summary>
/// 공식 곡의 소유·해금 판정(IsAvailable / IsNotOwned / IsLock)을 곡 ID별로 기억하는 순수 저장소.
/// 게임 타입을 쓰지 않아 하네스가 그대로 검증한다. 파일 입출력·훅은 <see cref="SongOwnership"/>이 맡는다.
///
/// 왜 필요한가: 오프라인(OfflineMode=1)에서는 서버가 내려주던 보유·해금 정보가 없어 원본 판정이 KeyNotFound를 던진다.
/// 예전(decf3b7)에는 모든 공식 곡을 무조건 해금해 소유하지 않은 유료 DLC 곡까지 열렸다.
/// 지금은 온라인(OfflineMode=0)으로 실행할 때 게임이 실제로 돌려준 값을 기록하고, 오프라인에서는 그 기록만 재현한다.
/// 기록에 없는 곡은 잠긴 쪽(사용 불가·미보유·잠김)으로 답한다.
///
/// 저장 형식: { "곡ID": 비트 } — 판정 k(0~2)마다 2비트(bit 2k = 기록 있음, bit 2k+1 = 값).
/// </summary>
internal sealed class SongOwnershipStore
{
    public const int Available = 0, NotOwned = 1, Lock = 2;
    private const int KindCount = 3;

    private readonly ConcurrentDictionary<string, int> _bits;
    private readonly object _lock = new();

    public SongOwnershipStore(Dictionary<string, int> initial = null)
    {
        _bits = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        if (initial == null) return;
        const int validMask = (1 << (KindCount * 2)) - 1;
        foreach (var (k, v) in initial)
        {
            int bits = v & validMask; // 범위 밖 비트만 있는 항목은 기록이 아니다
            if (!string.IsNullOrEmpty(k) && bits > 0) _bits[k] = bits;
        }
    }

    public int Count => _bits.Count;

    /// <summary>게임 판정을 기억한다. 값이 바뀌었으면 true (저장이 필요함).</summary>
    public bool Record(string songId, int kind, bool value)
    {
        if (string.IsNullOrEmpty(songId) || (uint)kind >= KindCount) return false;
        int known = 1 << (kind * 2), val = 1 << (kind * 2 + 1);
        // 온라인 선곡 스크롤 중 이미 기록된 곡은 락 없이 바로 건너뛴다
        if (_bits.TryGetValue(songId, out int cur) && (((cur | known) & ~val) | (value ? val : 0)) == cur)
            return false;
        lock (_lock)
        {
            _bits.TryGetValue(songId, out int old);
            int next = (old | known) & ~val | (value ? val : 0);
            if (next == old) return false;
            _bits[songId] = next;
            return true;
        }
    }

    /// <summary>오프라인 선곡 핫패스 조회: ConcurrentDictionary로 lock 없이 읽는다 (24차).</summary>
    public bool TryGet(string songId, int kind, out bool value)
    {
        value = false;
        if (string.IsNullOrEmpty(songId) || (uint)kind >= KindCount) return false;
        int known = 1 << (kind * 2), val = 1 << (kind * 2 + 1);
        if (!_bits.TryGetValue(songId, out int bits) || (bits & known) == 0) return false;
        value = (bits & val) != 0;
        return true;
    }

    /// <summary>기록이 없을 때의 답: 사용 불가·미보유·잠김 (소유를 확인할 수 없는 곡은 열지 않는다).</summary>
    public static bool LockedDefault(int kind) => kind != Available;

    /// <summary>기록이 있으면 그 값, 없으면 <see cref="LockedDefault"/>. 두 번째 값은 기록이 있었는지.</summary>
    public bool Resolve(string songId, int kind, out bool known)
    {
        known = TryGet(songId, kind, out bool value);
        return known ? value : LockedDefault(kind);
    }

    /// <summary>
    /// 게임의 곡 상태(ESD 사용 가능·사용자 보유)를 판정 3종으로 풀어 기록한다. 하나라도 바뀌었으면 true.
    /// 대응(선곡 화면 실측): 사용 가능 = 둘 다 참, 미보유 = ESD 사용 불가, 잠김 = 보유하지 않음.
    /// </summary>
    public bool RecordState(string songId, bool esdAvailable, bool userOwned)
    {
        bool changed = Record(songId, Available, esdAvailable && userOwned);
        changed |= Record(songId, NotOwned, !esdAvailable);
        changed |= Record(songId, Lock, !userOwned);
        return changed;
    }

    /// <summary>
    /// 기록을 게임의 곡 상태로 되돌린다. 기록이 하나도 없으면 false와 함께 둘 다 거짓(잠김).
    /// 예전 빌드가 남긴 일부 판정만 있는 기록도 받으며, 서로 어긋나면 잠긴 쪽을 고른다.
    /// </summary>
    public bool ResolveState(string songId, out bool esdAvailable, out bool userOwned)
    {
        bool availableKnown = TryGet(songId, Available, out bool available);
        bool notOwnedKnown = TryGet(songId, NotOwned, out bool notOwned);
        bool lockKnown = TryGet(songId, Lock, out bool locked);
        esdAvailable = notOwnedKnown ? !notOwned : available;
        userOwned = lockKnown ? !locked : available;
        if (availableKnown && !available && esdAvailable) userOwned = false;
        return availableKnown || notOwnedKnown || lockKnown;
    }

    /// <summary>
    /// 62차: 시작 때 읽지 못한(잠긴) 기록 파일을 나중에 읽었을 때 합친다. 이번 실행에서 이미 기록한 판정은 그대로 두고,
    /// 기록이 없는 판정만 파일 값으로 채운다. 합친 판정 수를 돌려준다.
    /// </summary>
    public int MergeMissing(Dictionary<string, int> older)
    {
        if (older == null || older.Count == 0) return 0;
        const int validMask = (1 << (KindCount * 2)) - 1;
        int merged = 0;
        lock (_lock)
        {
            foreach (var (k, raw) in older)
            {
                int v = raw & validMask;
                if (string.IsNullOrEmpty(k) || v == 0) continue;
                _bits.TryGetValue(k, out int cur);
                int next = cur;
                for (int kind = 0; kind < KindCount; kind++)
                {
                    int known = 1 << (kind * 2), val = 1 << (kind * 2 + 1);
                    if ((cur & known) != 0 || (v & known) == 0) continue;
                    next |= v & (known | val);
                    merged++;
                }
                if (next != cur) _bits[k] = next;
            }
        }
        return merged;
    }

    public Dictionary<string, int> Snapshot() =>
        new(_bits, StringComparer.Ordinal);
}
