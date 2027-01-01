using MelonLoader;
using PLATiNALAB.Mod;

[assembly: MelonInfo(typeof(Core), "PLATiNA LAB Custom Mod", "1.13.15", "Hwa-young-wang")]
[assembly: MelonGame("HIGHEND GAMES", "PLATiNA  LAB")]

namespace PLATiNALAB.Mod;

public class Core : MelonMod
{
    public static MelonLogger.Instance Log { get; private set; }
    public static HarmonyLib.Harmony Patcher { get; private set; }

    public override void OnInitializeMelon()
    {
        Log = LoggerInstance;
        Patcher = HarmonyInstance;
        Log.Msg("==================================================");
        Log.Msg($"[PLATiNALAB.Mod] PLATiNA LAB Custom Mod v{Info.Version} Loaded!");
        Log.Msg("==================================================");
        // 초기화 단계는 서로 독립 — 한 단계가 실패해도(파일 손상·게임 업데이트) 나머지(특히 일반 곡 플레이에 쓰는 훅)는 계속 살린다.
        // 실패의 영향은 ModHealth가 점검한다 (예: Locate 패치가 없으면 커스텀 곡 주입을 끔).
        Step("설정 로드", () => ModConfig.Load("시작"));
        // 스팀 SDK 초기화보다 먼저 정해야 한다 (SteamBypassPatches가 이 값으로 우회 여부를 판단)
        Step("오프라인 모드", Offline.Init);
        Step("무인 점검", SmokeTest.Init);
        // 자동 PatchAll은 끄고([assembly: HarmonyDontPatchAll], SafePatcher.cs) 클래스마다 격리해서 적용한다
        Step("Harmony 패치 적용", () => SafePatcher.ApplyAll(HarmonyInstance, typeof(Core).Assembly));
        Step("진단 패치", () => { if (ModConfig.DiagnosticLogs) DiagnosticPatches.Apply(HarmonyInstance); });
        Step("차트 초기화", CustomCharts.Init);
        Step("커스텀 곡 스캔", CustomSongs.Scan);
        Step("Addressables 키 치환 패치", () => AddressableKeyRedirect.Apply(HarmonyInstance));
    }

    public override void OnLateInitializeMelon()
    {
        try { ModHealth.CheckOnStart(); }
        catch (Exception e) { Log.Error($"[Health] 시작 점검 실패 (모드는 계속 동작): {e}"); }
    }

    private static void Step(string name, Action action)
    {
        try { action(); }
        catch (Exception e) { Log.Error($"[Init] {name} 실패 — 이 단계만 건너뜁니다: {e}"); }
    }

    /// <summary>
    /// 63차: OnUpdate는 매 프레임 불린다. SongOwnership.Tick이 예상 밖 예외를 던지면 예전에는 MelonLoader가 프레임마다 같은 오류를
    /// 기록하고(로그 폭주) 같은 프레임의 다음 단계도 막혔다. 단계마다 격리하고, 실패한 단계는 5초 쉬었다가 다시 시도한다.
    /// (PlayOverlay.Update는 내부에서 예외를 잡고 120프레임 연속이면 스스로 꺼진다 — 21차)
    /// </summary>
    private static long s_ownershipRetryAt;
    private static int s_ownershipFailures;

    public override void OnUpdate()
    {
        PlayOverlay.Update();
        PlayAssist.Update();
        SmokeTest.Update();
        if (s_ownershipRetryAt != 0 && Environment.TickCount64 < s_ownershipRetryAt) return;
        try
        {
            SongOwnership.Tick();
            s_ownershipRetryAt = 0;
        }
        catch (Exception e)
        {
            s_ownershipRetryAt = Environment.TickCount64 + 5_000;
            if (++s_ownershipFailures <= 3)
                Log.Warning($"[Ownership] 저장 점검 예외 (5초 뒤 다시 시도{(s_ownershipFailures == 3 ? ", 이후 같은 경고 생략" : "")}): {e.Message}");
        }
    }

    public override void OnApplicationQuit()
    {
        PlayOverlay.InPlay = false;
        try { SongOwnership.Flush(); }
        catch (Exception e) { Log.Warning($"[Ownership] 종료 시 저장 실패: {e.Message}"); }
    }
}
