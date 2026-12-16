using HarmonyLib;
using Il2CppPlatinaLab.Main.Director;
using Il2CppPlatinaLab.Main.InGame;
using Il2CppPlatinaLab.Main.InGame.Pattern.Note;
using Il2CppPlatinaLab.Main.InGameSetting;
using Il2CppPlatinaLab.Main.InGameSetting.Type;

namespace PLATiNALAB.Mod;

/// <summary>
/// 오토 플레이 / 올 퍼펙트 (sxtg2 AutoPlayHook / AllPerfectJudgeHook 포팅).
///
/// 오토 플레이: 게임에 오토 플레이 모드가 이미 있다(인게임 설정 Extra = AutoPlay). InGameSettingHelper.IsAutoPlayMode()는
///   Instance.Extra(+0x20).Extra(+0x10) == 1 비교인데 호출부에 인라인돼서 패치가 안 먹는다(직접 호출 없음, 디스어셈블 확인).
///   → 플레이 씬 동안만 ExtraScheme.SetExtra(AutoPlay)로 값을 바꾸고, 씬을 나가면 원래 값으로 돌린다.
///   IsScorable()은 Extra가 AutoPlay/NoDeath/PartyTime이면 false라서 게임이 스스로 기록을 남기지 않는다.
///   InGameSettingManager.Save()가 그 사이에 불리면 원래 값으로 저장되게 Save 앞뒤로 되돌렸다가 다시 건다.
///
/// 올 퍼펙트: PatternPlayer.ProcessJudgeResult(JudgeResult)에서 Judgment를 PerfectHigh로, ProcessTickResult(롱노트 틱)도 PerfectHigh로.
///   서버 랭킹이 있는 게임이라 커스텀 곡(서버에 기록을 보내지 않음, OfflineSession)에서만 동작한다.
/// </summary>
internal static class PlayAssist
{
    private static int s_overriding;
    private static bool IsOverriding => Volatile.Read(ref s_overriding) != 0;
    // Extra 값은 int로 저장한다. 게임 enum을 정적 필드로 두면 그 타입이 바뀌거나 사라질 때 PlayAssist 클래스가 로드되지 않아
    // (TypeLoadException, 순수 .NET 6 실측) AllPerfectActive를 읽는 판정 훅이 모든 곡에서 예외를 낸다. 변환은 [Guarded] 메서드 안에서만 한다.
    private static int s_savedExtra;
    private static int s_autoPlayValue;
    private const string AutoPlayName = "AutoPlay";
    private const string AutoPlayHook = "PlayAssist.AutoPlay";
    private const string IsScorableHook = "InGameSettingHelper.IsScorable";

    public static bool AllPerfectActive => ModConfig.AllPerfect && CustomSongs.Current != null;

    public static void ApplyAutoPlay()
    {
        if (!ModConfig.AutoPlay) { RestoreAutoPlay(); return; }
        // IsScorable 안전장치가 사전 점검에서 깨졌으면 Extra.AutoPlay를 아예 켜지 않는다 (기록 보호 우선)
        if (HookGuard.IsDisabled(AutoPlayHook) || HookGuard.IsDisabled(IsScorableHook)) return;

        bool scorable;
        string savedName;
        try
        {
            if (!TryEnableAutoPlayDirect(out savedName)) return;
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(AutoPlayHook, e))
                Core.Log.Error($"[AutoPlay] 적용 실패로 끕니다: {e.Message}");
            RestoreAutoPlay();
            return;
        }

        try
        {
            scorable = ReadIsScorable();
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(IsScorableHook, e))
                Core.Log.Error($"[AutoPlay] IsScorable 확인 실패로 끕니다: {e.Message}");
            RestoreAutoPlay();
            return;
        }

        if (scorable)
        {
            Core.Log.Error("[AutoPlay] 오토 플레이 상태인데 기록이 남는 설정으로 확인되어 끕니다");
            RestoreAutoPlay();
            return;
        }
        Core.Log.Msg($"[AutoPlay] 켬 (원래 Extra={savedName})");
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(AutoPlayHook)]
    private static bool TryEnableAutoPlayDirect(out string savedName)
    {
        savedName = null;
        // enum 상수는 컴파일 시 숫자로 박히므로, 게임이 값을 재배치해도 맞도록 런타임에 이름으로 찾는다
        if (!Enum.TryParse(AutoPlayName, out InGameSettingType.Extra autoPlay))
        {
            Core.Log.Error($"[AutoPlay] Extra.{AutoPlayName} 값을 찾지 못해 끕니다");
            RestoreAutoPlay();
            return false;
        }

        var mgr = InGameSettingManager.Instance;
        var extra = (mgr is null || mgr.WasCollected) ? null : mgr.Extra;
        if (extra is null || extra.WasCollected)
        {
            Core.Log.Warning("[AutoPlay] InGameSettingManager 없음");
            return false;
        }

        var currentExtra = extra.Extra;
        int savedBefore = IsOverriding ? s_savedExtra : (int)currentExtra;
        s_autoPlayValue = (int)autoPlay;
        extra.SetExtra(autoPlay);
        s_savedExtra = savedBefore;
        Volatile.Write(ref s_overriding, 1);
        savedName = ((InGameSettingType.Extra)s_savedExtra).ToString();
        return true;
    }

    /// <summary>RestoreAutoPlay(나가기·씬 종료 경로)가 게임 enum을 직접 참조하지 않도록 변환까지 여기서 한다.</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(AutoPlayHook)]
    private static bool TrySetExtraRaw(int raw, out string name)
    {
        var value = (InGameSettingType.Extra)raw;
        name = value.ToString();
        var mgr = InGameSettingManager.Instance;
        var extra = (mgr is null || mgr.WasCollected) ? null : mgr.Extra;
        if (extra is null || extra.WasCollected) return false;
        extra.SetExtra(value);
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(IsScorableHook)]
    private static bool ReadIsScorable() => Il2CppPlatinaLab.Main.InGameSetting.Utilities.InGameSettingHelper.IsScorable();

    public static void RestoreAutoPlay()
    {
        if (Interlocked.Exchange(ref s_overriding, 0) == 0) return;
        if (HookGuard.IsDisabled(AutoPlayHook)) return;
        try
        {
            if (TrySetExtraRaw(s_savedExtra, out var name))
                Core.Log.Msg($"[AutoPlay] 끔 → Extra={name}");
        }
        catch (Exception e)
        {
            HookGuard.Fail(AutoPlayHook, e);
        }
    }

    [HarmonyPatch(typeof(PlayDirector), "Awake")]
    private static class PlayDirector_Awake_Patch
    {
        private static void Prefix()
        {
            ModConfig.Load("곡 시작");
            PlayOverlay.Reset();
            PlayOverlay.InPlay = true;
            try { ApplyAutoPlay(); }
            catch (Exception e) { Core.Log.Error($"[AutoPlay] 적용 실패: {e}"); }
        }
    }

    [HarmonyPatch(typeof(PlayDirector), "OnDestroy")]
    private static class PlayDirector_OnDestroy_Patch
    {
        private static void Postfix()
        {
            PlayOverlay.InPlay = false;
            try { RestoreAutoPlay(); }
            catch (Exception e) { Core.Log.Error($"[AutoPlay] 복원 실패: {e}"); }
            ModHealth.ReportPlay();
        }
    }

    [HarmonyPatch(typeof(InGameSettingManager), nameof(InGameSettingManager.Save))]
    private static class InGameSettingManager_Save_Patch
    {
        private const string Hook = "InGameSettingManager.Save";

        // 설정 저장은 오토 플레이와 무관하게 늘 불린다 → 게임 멤버 접근은 별도 메서드로 격리 (HookGuard 설명 참고)
        private static void Prefix(InGameSettingManager __instance) => Set(__instance, s_savedExtra);

        // Postfix는 원본 Save가 예외를 던지면 실행되지 않아 오토 플레이 값이 꺼진 채로 남는다 → 예외와 무관하게 도는 Finalizer (예외는 그대로 다시 던져진다)
        private static void Finalizer(InGameSettingManager __instance) => Set(__instance, s_autoPlayValue);

        private static void Set(InGameSettingManager manager, int value)
        {
            if (!IsOverriding || manager is null || manager.WasCollected || HookGuard.IsDisabled(Hook)) return;
            try { SetExtraDirect(manager, value); }
            catch (Exception e) { HookGuard.Fail(Hook, e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining), Guarded("InGameSettingManager.Save")]
        private static void SetExtraDirect(InGameSettingManager manager, int value)
        {
            var extra = manager.Extra;
            if (extra is not null && !extra.WasCollected)
                extra.SetExtra((InGameSettingType.Extra)value);
        }
    }

    [HarmonyPatch(typeof(PatternPlayer), nameof(PatternPlayer.ProcessJudgeResult))]
    private static class PatternPlayer_ProcessJudgeResult_Patch
    {
        private const string Hook = "PatternPlayer.ProcessJudgeResult";
        private static int s_logged;
        private static int s_setFailureLogged;

        /// <summary>
        /// 노트마다 게임 루프 스레드에서 불린다. 판정바도 올 퍼펙트도 꺼져 있으면 아무것도 읽지 않는다
        /// (예전에는 판정바를 꺼도 판정을 모아 두기만 하고 비우지 않았다).
        /// </summary>
        private static void Prefix(JudgeResult judgeResult)
        {
            bool bar = PlayOverlay.InPlay && ModConfig.EnableJudgmentBar;
            bool allPerfect = AllPerfectActive;
            if ((!bar && !allPerfect) || judgeResult is null || HookGuard.IsDisabled(Hook)) return;
            try { Handle(judgeResult, bar, allPerfect); }
            catch (Exception e) { HookGuard.Fail(Hook, e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining), Guarded("PatternPlayer.ProcessJudgeResult")]
        private static void Handle(JudgeResult judgeResult, bool bar, bool allPerfect)
        {
            if (judgeResult.WasCollected) return;
            var judgment = judgeResult.Judgment;
            if (bar)
            {
                var id = judgeResult.Id;
                // 타이밍이 있는 판정만 판정바에 (미스·롱노트 끝 처리는 오차 의미 없음)
                if ((id == JudgeResult.IdType.ProcessShortNote || id == JudgeResult.IdType.StartProcessingLongNote)
                    && judgment != JudgmentType.Miss && judgment != JudgmentType.Undefined)
                {
                    double error = judgeResult.Error;
                    if (Volatile.Read(ref s_logged) < 5 && Interlocked.Increment(ref s_logged) <= 5)
                    {
                        Core.Log.Msg($"[JudgmentBar] 판정 {judgment} error={error} offsetMs={ReadTimingOffset(judgeResult)}");
                    }
                    PlayOverlay.RegisterHit(error, judgment);
                }
            }
            if (allPerfect && judgment != JudgmentType.PerfectHigh && judgment != JudgmentType.Undefined)
                ForcePerfect(judgeResult);
        }

        private const string SetPerfectHook = "PlayAssist.SetPerfectDirect";
        private const string TimingOffsetHook = "PlayAssist.ReadTimingOffset";

        private static double ReadTimingOffset(JudgeResult judgeResult)
        {
            if (!HookGuard.IsDisabled(TimingOffsetHook))
            {
                try { return ReadTimingOffsetDirect(judgeResult); }
                catch (Exception e) { HookGuard.Fail(TimingOffsetHook, e); }
            }
            return UpdateResilience.SafeGetFieldOrProperty(judgeResult, "TimingOffsetMilliseconds", double.NaN);
        }

        [MethodImpl(MethodImplOptions.NoInlining), Guarded(TimingOffsetHook)]
        private static double ReadTimingOffsetDirect(JudgeResult judgeResult) => judgeResult.TimingOffsetMilliseconds;

        /// <summary>
        /// 1차: 프로퍼티 세터 직접 호출. 2차(세터가 없어졌거나 실패): 이름 기반 리플렉션.
        /// 예전에는 노트마다 두 경로를 모두 실행했다 (같은 세터를 두 번 호출, 리플렉션 비용).
        /// 바인딩 실패 시 SetPerfectDirect만 비활성화해 이후 노트에서는 예외 없이 바로 리플렉션으로 간다.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining), Guarded("PatternPlayer.ProcessJudgeResult")] // 리플렉션 폴백이 JudgmentType을 박싱한다
        private static void ForcePerfect(JudgeResult judgeResult)
        {
            if (judgeResult is null || judgeResult.WasCollected) return;
            if (!HookGuard.IsDisabled(SetPerfectHook))
            {
                try
                {
                    SetPerfectDirect(judgeResult);
                    return;
                }
                catch (Exception e) { HookGuard.Fail(SetPerfectHook, e); }
            }
            if (!UpdateResilience.SafeSetFieldOrProperty(judgeResult, "Judgment", JudgmentType.PerfectHigh) && Interlocked.Exchange(ref s_setFailureLogged, 1) == 0)
            {
                Core.Log.Warning("[PlayAssist] 올 퍼펙트: JudgeResult.Judgment 설정 실패");
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining), Guarded(SetPerfectHook)]
        private static void SetPerfectDirect(JudgeResult judgeResult) => judgeResult.Judgment = JudgmentType.PerfectHigh;
    }

    [HarmonyPatch(typeof(PatternPlayer), nameof(PatternPlayer.ProcessTickResult))]
    private static class PatternPlayer_ProcessTickResult_Patch
    {
        private static void Prefix(ref JudgmentType tickResult)
        {
            if (AllPerfectActive && tickResult != JudgmentType.Undefined) tickResult = JudgmentType.PerfectHigh;
        }
    }
}
