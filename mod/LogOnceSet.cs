using System.Collections.Concurrent;

namespace PLATiNALAB.Mod;

/// <summary>
/// 같은 키의 로그를 실행 중 한 번만 남기기 위한 상한 있는 동시성 집합.
/// 로그 스팸과 메모리 무한 증가를 함께 막는다 (모드 전역 공용).
/// </summary>
internal sealed class LogOnceSet
{
    private readonly ConcurrentDictionary<string, byte> _seen;
    private readonly int _limit;
    private int _count;

    public LogOnceSet(int limit, StringComparer comparer = null)
    {
        _limit = limit;
        _seen = new ConcurrentDictionary<string, byte>(comparer ?? StringComparer.Ordinal);
    }

    /// <summary>처음 보는 키이고 상한 안쪽이면 true를 돌려준다 (한 번만).</summary>
    public bool TryClaim(string key, bool allowEmpty = false)
    {
        if (key == null || (!allowEmpty && key.Length == 0)) return false;
        if (Volatile.Read(ref _count) >= _limit || !_seen.TryAdd(key, 0)) return false;
        Interlocked.Increment(ref _count);
        return true;
    }
}
