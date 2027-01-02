using System.Globalization;
using Il2CppPlatinaLab.Main.Catalog;
using Il2CppPlatinaLab.Main.Endpoint.Model;
using MelonLoader.Utils;

namespace PLATiNALAB.Mod;

/// <summary>
/// 완전 오프라인 독립 사본 모드 (config.txt OfflineMode=1). 기본은 꺼짐.
///
/// 켜면: 스팀 SDK·로그인·서버 오류 팝업 우회(SteamBypassPatches), 모든 곡의 로컬 세션·결과(OfflineSession),
/// 씬 전환 커튼 정리(CurtainBypassPatches), 공식 곡 소유 판정의 오프라인 재현(SongOwnership)이 동작한다.
/// 끄면: v1.3.0과 같다 — 스팀·서버는 게임 원본대로, 서버 우회는 커스텀 곡만.
///
/// 설계 이유 (19차 감사): decf3b7에서는 이 우회가 모든 사용자에게 무조건 걸려서, 스팀으로 정상 실행해도
/// 공식 곡 기록이 서버로 가지 않고, 게임 메뉴의 종료(Application.Quit)가 막히고, 소유하지 않은 유료 DLC 곡까지 열렸다.
/// 스팀 초기화는 게임 시작 직후 한 번뿐이라 값은 시작 시 한 번만 읽는다 (게임 도중 config를 바꾸면 재시작 후 적용).
/// </summary>
internal static class Offline
{
    public static bool Enabled { get; private set; }
    private static int s_initialized;
    public static bool Initialized => Volatile.Read(ref s_initialized) != 0;

    public static string Nickname { get; private set; } = ModConfig.DefaultOfflineNickname;
    public static string UserId { get; private set; } = ModConfig.DefaultOfflineUserId;

    private const ulong FallbackSteamId64 = 76561197960265729UL;
    private const long WarnThrottleWindowMs = 10_000;
    private const int MaxWarnStateEntries = 256;

    /// <summary>UserId를 CSteamID 값으로. GUID 등 숫자가 아니면 기본 64비트 스팀 ID를 돌려준다 (Init에서 1회 계산).</summary>
    public static ulong SteamId64 { get; private set; } = FallbackSteamId64;

    public static void Init()
    {
        if (Interlocked.Exchange(ref s_initialized, 1) != 0) return;
        Enabled = ModConfig.OfflineMode;
        Nickname = string.IsNullOrWhiteSpace(ModConfig.OfflineNickname) ? ModConfig.DefaultOfflineNickname : ModConfig.OfflineNickname;
        UserId = string.IsNullOrWhiteSpace(ModConfig.OfflineUserId) ? ModConfig.DefaultOfflineUserId : ModConfig.OfflineUserId;
        SteamId64 = ulong.TryParse(UserId, NumberStyles.None, CultureInfo.InvariantCulture, out var sid) && sid > 0 ? sid
            : (ulong.TryParse(ModConfig.DefaultOfflineUserId, NumberStyles.None, CultureInfo.InvariantCulture, out var def) && def > 0 ? def : FallbackSteamId64);
        s_initTick = Environment.TickCount64;
        SongOwnership.Load();
        if (Enabled)
            Core.Log.Msg($"[Offline] 오프라인 독립 실행 모드 켜짐 (닉네임 '{Nickname}', 공식 곡 소유 기록 {SongOwnership.Count}곡)");
        else
            Core.Log.Msg($"[Offline] 온라인 모드 (스팀·서버는 게임 원본, 공식 곡 소유 기록 {SongOwnership.Count}곡 → 오프라인 모드에서 재현)");
    }

    // --- Application.Quit 정책 ---
    // 오프라인에서 게임이 서버·로그인 실패로 스스로 종료하는 것은 막되, 사용자가 메뉴에서 누른 종료까지 막지는 않는다.
    // 종료를 부르는 오류 팝업(점검·미로그인·치명적 서버 오류)은 팝업 단계에서 이미 막으므로, 남은 Quit 호출은
    //  - 로그인 완료 전(부팅 중) 또는 우회한 오류 직후 15초 안 → 게임이 오류로 끄려는 것으로 보고 막는다.
    //  - 그 밖 → 사용자의 종료로 보고 허용한다.
    private const long QuitBlockWindowMs = 15_000;
    private static long s_lastBlockedErrorTick = long.MinValue;
    private static long s_lastBlockedQuitTick = long.MinValue;
    private const long RepeatQuitMinMs = 1_500;
    private static volatile bool s_bootCompleted;
    private static long s_initTick;

    /// <summary>
    /// 로그인 완료 신호(LoginAndLoadProfile 우회·SongSelectDirector.Awake)를 둘 다 못 받는 경우의 안전장치 (20차).
    /// 게임 업데이트로 두 훅이 모두 꺼지면 s_bootCompleted가 영영 서지 않아 메뉴 종료가 계속 막혔다.
    /// 시작 후 이 시간이 지나면 부팅이 끝난 것으로 본다.
    /// </summary>
    private const long BootTimeoutMs = 180_000;

    private static readonly LogOnceSet s_logged = new(256);

    /// <summary>
    /// 같은 우회 로그를 한 번만 남긴다 (20차). 소셜·보상·해금 더미 응답은 선곡 화면에서 곡을 넘길 때마다 불릴 수 있어
    /// 매번 Msg를 남기면 Latest.log 쓰기가 병목이 된다.
    /// </summary>
    public static void LogOnce(string key, string message)
    {
        if (s_logged.TryClaim(key)) Core.Log.Msg(message + " (이후 같은 로그 생략)");
    }

    public static void NoteBlockedError() => Interlocked.Exchange(ref s_lastBlockedErrorTick, Environment.TickCount64);

    public static void NoteBootCompleted() => s_bootCompleted = true;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, long[]> s_warnState = new();
    private static readonly object s_warnStateLock = new();
    private static int s_warnStateCount;

    /// <summary>
    /// 오류 팝업 차단 경고를 키마다 10초에 한 번만 남기고, 그 사이 생략한 횟수를 함께 적는다 (20차).
    /// 오프라인에서는 모든 API 호출이 실패하므로 APIServerError·ShowErrorForCode가 연달아 불린다.
    /// </summary>
    public static void WarnThrottled(string key, string message)
    {
        if (string.IsNullOrEmpty(key)) return;
        // 람다 GetOrAdd는 Il2Cppmscorlib 참조 환경에서 CS0656(NullableAttribute)을 낸다 → TryGetValue + TryAdd
        if (!s_warnState.TryGetValue(key, out var st))
        {
            lock (s_warnStateLock)
            {
                if (!s_warnState.TryGetValue(key, out st))
                {
                    if (s_warnStateCount >= MaxWarnStateEntries)
                    {
                        s_warnState.Clear();
                        s_warnStateCount = 0;
                    }
                    st = new long[] { long.MinValue, 0 };
                    s_warnState[key] = st;
                    s_warnStateCount++;
                }
            }
        }
        long now = Environment.TickCount64;
        lock (st)
        {
            if (st[0] != long.MinValue && now - st[0] < WarnThrottleWindowMs) { st[1]++; return; }
            long skipped = st[1];
            st[0] = now;
            st[1] = 0;
            Core.Log.Warning(skipped > 0 ? $"{message} (직전 10초간 같은 경고 {skipped}건 생략)" : message);
        }
    }

    public static bool ShouldBlockQuit(out string reason)
    {
        reason = null;
        if (!Enabled) return false;
        if (!s_bootCompleted)
        {
            // 124차: 차단 경고가 분기와 무관하게 "2초 뒤 다시 누르세요"라고 안내했지만, 두 번 눌러 허용하는 규칙은 아래 오류 분기에만 있다
            // (부팅 중에는 게임이 스스로 Quit를 반복할 수 있어 허용하지 않는다) → 분기마다 실제로 종료할 수 있는 조건을 reason에 적는다
            long elapsed = Environment.TickCount64 - s_initTick;
            if (elapsed < BootTimeoutMs)
            {
                reason = $"로그인 완료 전이라 막습니다. 로그인이 끝나거나 {(BootTimeoutMs - elapsed + 999) / 1000}초가 지나면 종료할 수 있습니다";
                return true;
            }
            s_bootCompleted = true;
            Core.Log.Warning($"[Offline] 로그인 완료 신호 없이 {BootTimeoutMs / 1000}초가 지나 부팅 완료로 간주합니다 (로그인 우회 훅이 꺼졌는지 [HookGuard]/[SafePatcher] 로그 확인).");
        }
        long lastErr = Interlocked.Read(ref s_lastBlockedErrorTick);
        if (lastErr != long.MinValue)
        {
            long now = Environment.TickCount64;
            long since = now - lastErr;
            if (since < QuitBlockWindowMs)
            {
                // 51차: 오프라인에서는 API 호출이 계속 실패해 오류 우회가 몇 초마다 다시 기록된다 → 메뉴 종료가 영영 막힐 수 있었다.
                // 직전 차단 후 1.5~15초 안에 다시 종료를 요청하면 사용자의 의도로 보고 허용한다 (게임의 오류 종료는 보통 한 번만 부른다).
                long lastQuit = Interlocked.Read(ref s_lastBlockedQuitTick);
                if (lastQuit != long.MinValue)
                {
                    long sinceQuit = now - lastQuit;
                    if (sinceQuit >= RepeatQuitMinMs && sinceQuit <= QuitBlockWindowMs)
                    {
                        Interlocked.Exchange(ref s_lastBlockedQuitTick, long.MinValue);
                        Core.Log.Msg("[Offline] 종료를 다시 요청해 허용합니다");
                        return false;
                    }
                }
                Interlocked.Exchange(ref s_lastBlockedQuitTick, now);
                reason = $"서버 오류를 우회한 지 {since / 1000}초라 막습니다. 종료하려면 2초 뒤 다시 종료를 누르세요";
                return true;
            }
        }
        return false;
    }
}

/// <summary>
/// 공식 곡 소유·해금 판정 기록 (UserData\PLATiNALAB\song_ownership.json). 저장소 로직은 <see cref="SongOwnershipStore"/>.
/// 온라인 모드에서 게임이 실제로 돌려준 값을 기록하고(값이 바뀔 때만), 오프라인 모드에서 재현한다.
/// 판정 게터는 게임 스레드에서 자주 불리므로 저장은 메인 스레드(Core.OnUpdate)에서 변경 후 3초 뒤 한 번, 종료 시 한 번 한다.
/// </summary>
internal static class SongOwnership
{
    private const long SaveDelayMs = 3_000;
    private static SongOwnershipStore s_store = new();
    private static int s_dirty;
    private static long s_dirtySince;
    private static int s_missingLogged;
    private const long MergeRetryMs = 5_000;
    private static int s_pendingMerge;
    private static long s_nextMergeTry;

    /// <summary>시작 때 잠겨 있던 기록 파일을 다시 읽어 합친다 (메인 스레드). 성공하면 true.</summary>
    private static bool TryMergePending()
    {
        Interlocked.Exchange(ref s_nextMergeTry, Environment.TickCount64 + MergeRetryMs);
        if (!JsonMapFile.TryRead(FilePath, out var map, out _, minValue: 1)) return false;
        int merged = s_store.MergeMissing(map);
        Volatile.Write(ref s_pendingMerge, 0);
        Core.Log.Msg($"[Ownership] 시작 때 잠겨 있던 소유 기록을 다시 읽어 합쳤습니다 (판정 {merged}건, 총 {s_store.Count}곡)");
        return true;
    }

    private static readonly string FilePath = Path.Combine(MelonEnvironment.UserDataDirectory, "PLATiNALAB", "song_ownership.json");

    public static int Count => s_store.Count;

    public static void Load()
    {
        try
        {
            var map = JsonMapFile.LoadWithRecovery(FilePath, w => Core.Log.Warning($"[Ownership] {w}"), out var result, minValue: 1);
            s_store = new SongOwnershipStore(map);
            // 62차: 잠겨서 못 읽었으면(.bak 임시 복구 포함) 그 파일을 덮어쓰지 않고, Tick에서 다시 읽어 합친 뒤에야 저장한다
            if (result is JsonMapFile.LoadResult.Unreadable or JsonMapFile.LoadResult.RecoveredFromBackupUnreadable)
            {
                Volatile.Write(ref s_pendingMerge, 1);
                Interlocked.Exchange(ref s_nextMergeTry, Environment.TickCount64 + MergeRetryMs);
            }
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[Ownership] 소유 기록 읽기 실패 (빈 기록으로 진행): {e.Message}");
        }
    }

    /// <summary>온라인에서 게임이 서버로부터 받은 곡 상태를 기록한다 (판정 3종으로 풀어 예전 기록 파일과 같은 형식으로 저장).</summary>
    public static void Record(string songId, bool esdAvailable, bool userOwned)
    {
        if (string.IsNullOrEmpty(songId) || Offline.Enabled) return;
        if (s_store.RecordState(songId, esdAvailable, userOwned))
        {
            Interlocked.Exchange(ref s_dirtySince, Environment.TickCount64);
            Interlocked.Exchange(ref s_dirty, 1);
        }
    }

    private const string ApplyOfflineHook = "SongOwnership.ApplyOffline";
    private static volatile string[] s_officialSongs = Array.Empty<string>();
    private static int s_appliedSongs = -1;

    /// <summary>게임 카탈로그의 공식 곡 ID 목록 (오프라인에서 기록이 없는 곡도 "잠김"으로 목록에 올리기 위해).</summary>
    public static void SetOfficialSongs(IReadOnlyCollection<string> songIds) =>
        s_officialSongs = songIds == null ? Array.Empty<string>() : songIds.ToArray();

    /// <summary>
    /// 오프라인 모드에서만: 서버 응답 대신 기록으로 만든 보유 곡 사전을 게임에 넣는다. 기록이 없는 곡은 잠긴 상태로 올린다.
    /// 카탈로그 로드와 해금 조회 중 어느 쪽이 먼저 와도 되도록 두 곳에서 부르고, 곡 목록이 그대로면 다시 하지 않는다.
    /// </summary>
    public static void ApplyOffline()
    {
        if (!Offline.Enabled || HookGuard.IsDisabled(ApplyOfflineHook)) return;
        var songs = s_officialSongs;
        if (Volatile.Read(ref s_appliedSongs) == songs.Length) return;
        try
        {
            if (ApplyOfflineDirect(songs))
                Volatile.Write(ref s_appliedSongs, songs.Length);
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(ApplyOfflineHook, e)) Core.Log.Error($"[Ownership] 오프라인 보유 상태 적용 실패: {e}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(ApplyOfflineHook)]
    private static bool ApplyOfflineDirect(string[] songs)
    {
        var service = SongService.Instance;
        if (service is null || service.WasCollected) return false;
        var map = new Il2CppSystem.Collections.Generic.Dictionary<string, UserSongCatalogItem>();
        int missing = 0;
        string sample = null;
        foreach (var id in songs)
        {
            if (!s_store.ResolveState(id, out bool esdAvailable, out bool userOwned)) { missing++; sample ??= id; }
            map.Add(id, CreateItem(esdAvailable, userOwned));
        }
        service.ApplyUserSongs(map.Cast<Il2CppSystem.Collections.Generic.IReadOnlyDictionary<string, UserSongCatalogItem>>());
        Core.Log.Msg($"[Ownership] 오프라인 보유 상태 적용: 공식 곡 {songs.Length}개 (기록 없음 {missing}개)");
        if (missing > 0 && Interlocked.Exchange(ref s_missingLogged, 1) == 0)
            Core.Log.Warning($"[Ownership] 소유 기록이 없는 공식 곡('{sample}' 등 {missing}개)은 잠긴 상태로 표시합니다. " +
                             "OfflineMode=0으로 스팀 온라인 실행 후 로비까지 한 번 들어가면 보유한 곡이 기록됩니다.");
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("SongService.ApplyUserSongs", required: true)]
    internal static UserSongCatalogItem CreateItem(bool esdAvailable, bool userOwned)
    {
        var item = new UserSongCatalogItem();
        item._IsESDAvailable_k__BackingField = esdAvailable;
        item._IsUserOwned_k__BackingField = userOwned;
        return item;
    }

    /// <summary>메인 스레드 매 프레임. 평소에는 volatile 읽기 하나로 끝난다.</summary>
    public static void Tick()
    {
        if (Volatile.Read(ref s_pendingMerge) != 0 && Environment.TickCount64 >= Interlocked.Read(ref s_nextMergeTry)) TryMergePending();
        if (Volatile.Read(ref s_dirty) == 0) return;
        if (Environment.TickCount64 - Interlocked.Read(ref s_dirtySince) < SaveDelayMs) return;
        Flush();
    }

    public static void Flush()
    {
        if (Volatile.Read(ref s_pendingMerge) != 0 && !TryMergePending())
        {
            // 원래 파일을 아직 못 읽었다 → 덮어쓰면 기존 기록이 사라진다. 다음 기회로 미룬다 (종료 때면 이번 실행 기록만 잃는다)
            if (Volatile.Read(ref s_dirty) != 0) Interlocked.Exchange(ref s_dirtySince, Environment.TickCount64);
            return;
        }
        if (Interlocked.Exchange(ref s_dirty, 0) == 0) return;
        if (!JsonMapFile.Write(FilePath, s_store.Snapshot(), w => Core.Log.Warning($"[Ownership] {w}")))
        {
            // 매 프레임 재시도하지 않도록 대기 시간을 다시 잰다
            Interlocked.Exchange(ref s_dirtySince, Environment.TickCount64);
            Interlocked.Exchange(ref s_dirty, 1);
        }
    }
}

/// <summary>
/// OfflineMode=1일 때만 동작해야 하는 패치 클래스 표시. 하네스 [Offline]이 이 클래스의 Prefix/Postfix가
/// Offline.Enabled(또는 Offline.ShouldBlockQuit)를 직접 확인하는지, 스팀·플랫폼 타입을 겨냥한 패치에 이 표시가 있는지 검사한다.
/// (게이트를 빠뜨리면 스팀으로 정상 실행하는 사용자의 로그인·기록 전송이 조용히 막힌다)
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
internal sealed class OfflineOnlyAttribute : Attribute { }
