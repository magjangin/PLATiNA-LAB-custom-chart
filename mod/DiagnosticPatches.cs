using HarmonyLib;
using Il2CppPlatinaLab.Main.Select.Category.Cache;

namespace PLATiNALAB.Mod;

/// <summary>
/// 진단용 상세 로그 패치. DiagnosticLogs=1 일 때만 수동 적용된다.
/// 평소에는 게임 메서드를 후킹하지 않아 업데이트 노출면과 로그 부하를 줄인다.
/// 대상 타입은 문자열(AccessTools.TypeByName)로 찾아, 한 타입이 사라져도 나머지 진단 패치는 계속 적용된다.
/// </summary>
internal static class DiagnosticPatches
{
    private static int s_applied;

    // 오프라인 하네스([Diag])가 이 테이블을 읽어 게임 인터롭에 대상 타입·메서드가 실제로 존재하는지 함께 검증한다.
    private static readonly (string TypeName, string MethodName, string Prefix, string Postfix)[] s_targets =
    {
        ("Il2CppPlatinaLab.Main.Director.PlayDirector", "TrySaveScoreAndGameOver", nameof(LogTrySave), null),
        ("Il2CppPlatinaLab.Main.Common.Dialog.ErrorDialogCollection", "APIServerError", nameof(LogApiServerError), null),
        ("Il2CppPlatinaLab.Main.InGameSetting.Utilities.InGameSettingHelper", "IsScorable", null, nameof(LogIsScorable)),
        ("Il2CppPlatinaLab.Main.InGame.PatternPlayer", "SetPatternDataToPlay", nameof(LogSetPatternData), null),
        ("Il2CppPlatinaLab.Main.Select.Category.Cache.AbstractPreFilteredCache", "UpdatePostProcessData", null, nameof(LogUpdatePostProcess)),
    };

    public static void Apply(HarmonyLib.Harmony harmony)
    {
        if (harmony == null || Interlocked.Exchange(ref s_applied, 1) == 1) return;

        foreach (var (typeName, methodName, prefix, postfix) in s_targets)
            TryPatch(harmony, typeName, methodName, prefix, postfix);

        Core.Log.Msg("[Diag] 진단용 로그 패치 적용 완료 (DiagnosticLogs=1)");
    }

    private static void TryPatch(HarmonyLib.Harmony harmony, string typeName, string methodName, string prefix = null, string postfix = null)
    {
        try
        {
            var targetType = AccessTools.TypeByName(typeName);
            if (targetType == null)
            {
                Core.Log.Warning($"[Diag] 대상 타입 없음: {typeName}");
                return;
            }
            var target = AccessTools.Method(targetType, methodName);
            if (target == null)
            {
                Core.Log.Warning($"[Diag] 대상 메서드 없음: {targetType.Name}.{methodName}");
                return;
            }
            var pre = prefix == null ? null : new HarmonyMethod(typeof(DiagnosticPatches), prefix);
            var post = postfix == null ? null : new HarmonyMethod(typeof(DiagnosticPatches), postfix);
            harmony.Patch(target, prefix: pre, postfix: post);
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[Diag] 패치 실패 ({typeName}.{methodName}): {e.Message}");
        }
    }

    private static void LogTrySave() => Core.Log.Msg("[Diag] PlayDirector.TrySaveScoreAndGameOver");
    private static void LogApiServerError() => Core.Log.Warning("[Diag] ErrorDialogCollection.APIServerError");
    private static void LogIsScorable(bool __result) => Core.Log.Msg($"[Diag] IsScorable={__result}");

    private static void LogSetPatternData()
    {
        var current = CustomSongs.Current;
        Core.Log.Msg($"[PatternPlayer] SetPatternDataToPlay ({(current != null ? $"커스텀 {current.Key}" : "일반 곡")})");
    }

    private static void LogUpdatePostProcess(AbstractPreFilteredCache __instance)
    {
        const string Hook = "AbstractPreFilteredCache.UpdatePostProcessData";
        if (__instance is null || __instance.WasCollected || !CustomSongs.Injected || HookGuard.IsDisabled(Hook)) return;
        try { LogCustomCategory(__instance); }
        catch (Exception e) { HookGuard.Fail(Hook, e); }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("AbstractPreFilteredCache.UpdatePostProcessData")]
    private static void LogCustomCategory(AbstractPreFilteredCache cache)
    {
        if (cache is null || cache.WasCollected || cache.Key != CustomSongs.CategoryTag) return;
        var raw = cache.RawData;
        var post = cache.PostProcessData;
        Core.Log.Msg($"[CustomSongs] custom 카테고리 raw={(raw is null || raw.WasCollected ? null : raw.Count)} post={(post is null || post.WasCollected ? null : post.Count)}");
    }
}
