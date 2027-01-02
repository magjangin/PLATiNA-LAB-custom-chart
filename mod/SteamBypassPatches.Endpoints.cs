using HarmonyLib;
using Il2CppCysharp.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main;
using Il2CppPlatinaLab.Main.Common.Dialog;
using Il2CppPlatinaLab.Main.Endpoint;
using Il2CppPlatinaLab.Main.Endpoint.Model;

namespace PLATiNALAB.Mod;

[OfflineOnly]
[HarmonyPatch(typeof(LoginSurface), nameof(LoginSurface.LoginSteam))]
internal static class LoginSurface_LoginSteam_Patch
{
    private const string Hook = "LoginSurface.LoginSteam";

    private static bool Prefix(ref UniTask<SurfaceResult<LoginOutcome>> __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = SuccessResult();
            Offline.LogOnce("LoginSurface.LoginSteam", "[SteamBypass] LoginSurface.LoginSteam -> 가짜 LoginOutcome 반환");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    private const string OutcomeDirectHook = "LoginSurface.CreateOutcomeDirect";

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("LoginSurface.LoginSteam")]
    private static UniTask<SurfaceResult<LoginOutcome>> SuccessResult()
    {
        var outcome = CreateOutcome();
        return UniTask.FromResult(SurfaceResult<LoginOutcome>.Success(outcome));
    }

    private static LoginOutcome CreateOutcome()
    {
        if (!HookGuard.IsDisabled(OutcomeDirectHook))
        {
            try { return CreateOutcomeDirect(); }
            catch (Exception e) { HookGuard.Fail(OutcomeDirectHook, e); }
        }
        var reflected = TryBuildOutcomeViaReflection();
        if (reflected is not null) return reflected;
        // 124차: 예전에는 직접 생성·생성자 폴백이 모두 실패해도 로그 없이 null을 성공 결과로 넘겼다 (게임 쪽 NRE의 원인을 찾을 단서가 없었다)
        if (Interlocked.Exchange(ref s_nullOutcomeWarned, 1) == 0)
            Core.Log.Warning("[SteamBypass] LoginOutcome을 만들 생성자를 찾지 못해 빈(null) 결과로 진행합니다 — 게임 업데이트로 LoginOutcome 생성자가 바뀌었는지 확인하세요");
        return null;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("LoginSurface.LoginSteam")]
    private static LoginOutcome TryBuildOutcomeViaReflection()
    {
        System.Reflection.ConstructorInfo[] ctors;
        try { ctors = typeof(LoginOutcome).GetConstructors(); }
        catch { return null; }
        Array.Sort(ctors, static (a, b) => SafeParamCount(b).CompareTo(SafeParamCount(a)));
        foreach (var ctor in ctors)
        {
            System.Reflection.ParameterInfo[] ps;
            try { ps = ctor.GetParameters(); }
            catch { continue; }
            if (ps.Length == 1 && (ps[0].ParameterType == typeof(IntPtr) || ps[0].ParameterType == typeof(LoginOutcome))) continue;
            try
            {
                var args = new object[ps.Length];
                for (int i = 0; i < ps.Length; i++)
                {
                    var pt = ps[i].ParameterType;
                    if (pt == typeof(string)) args[i] = Offline.Nickname;
                    else if (pt == typeof(bool)) args[i] = true;
                    else args[i] = pt.IsValueType ? Activator.CreateInstance(pt) : null;
                }
                if (ctor.Invoke(args) is LoginOutcome created && !created.WasCollected) return created;
            }
            catch { }
        }
        return null;
    }

    private static int SafeParamCount(System.Reflection.ConstructorInfo ctor)
    {
        try { return ctor.GetParameters().Length; }
        catch { return -1; }
    }

    private static int s_nullOutcomeWarned;

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(OutcomeDirectHook)]
    private static LoginOutcome CreateOutcomeDirect() => new(true, Offline.Nickname, true);
}

[OfflineOnly]
[HarmonyPatch(typeof(UserSurface), nameof(UserSurface.GetUserProfile))]
internal static class UserSurface_GetUserProfile_Patch
{
    private const string Hook = "UserSurface.GetUserProfile";

    private static bool Prefix(ref UniTask<SurfaceResult<UserProfile>> __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = SuccessResult();
            Offline.LogOnce("UserSurface.GetUserProfile", "[SteamBypass] UserSurface.GetUserProfile -> 가짜 UserProfile 반환");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    private const string SetProfileFieldsDirectHook = "UserSurface.SetProfileFieldsDirect";
    private const string OfflinePlayerCode = "OFFLINE";

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("UserSurface.GetUserProfile")]
    private static UniTask<SurfaceResult<UserProfile>> SuccessResult()
    {
        var profile = new UserProfile();
        SetProfileFields(profile);
        return UniTask.FromResult(SurfaceResult<UserProfile>.Success(profile));
    }

    private static void SetProfileFields(UserProfile profile)
    {
        if (profile is null || profile.WasCollected) return;
        if (!HookGuard.IsDisabled(SetProfileFieldsDirectHook))
        {
            try
            {
                SetProfileFieldsDirect(profile);
                return;
            }
            catch (Exception e) { HookGuard.Fail(SetProfileFieldsDirectHook, e); }
        }
        UpdateResilience.SafeSetFieldOrProperty(profile, "Nickname", Offline.Nickname);
        UpdateResilience.SafeSetFieldOrProperty(profile, "PlayerCode", OfflinePlayerCode);
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(SetProfileFieldsDirectHook)]
    private static void SetProfileFieldsDirect(UserProfile profile)
    {
        if (profile is null || profile.WasCollected) return;
        profile.Nickname = Offline.Nickname;
        profile.PlayerCode = OfflinePlayerCode;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(UserSurface), nameof(UserSurface.GetUnlockedFeatures))]
internal static class UserSurface_GetUnlockedFeatures_Patch
{
    private const string Hook = "UserSurface.GetUnlockedFeatures";

    private static bool Prefix(ref UniTask<SurfaceResult<Il2CppStructArray<int>>> __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = SuccessResult();
            Offline.LogOnce("UserSurface.GetUnlockedFeatures", "[SteamBypass] UserSurface.GetUnlockedFeatures -> 해금 기능 더미 반환");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("UserSurface.GetUnlockedFeatures")]
    private static UniTask<SurfaceResult<Il2CppStructArray<int>>> SuccessResult()
    {
        var arr = new Il2CppStructArray<int>(0);
        return UniTask.FromResult(SurfaceResult<Il2CppStructArray<int>>.Success(arr));
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(ContentsSurface), nameof(ContentsSurface.GetContentsAvailability))]
internal static class ContentsSurface_GetContentsAvailability_Patch
{
    private const string Hook = "ContentsSurface.GetContentsAvailability";

    private static bool Prefix(ref UniTask<SurfaceResult<CatalogPermissionResponse>> __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = SuccessResult();
            Offline.LogOnce("ContentsSurface.GetContentsAvailability", "[SteamBypass] ContentsSurface.GetContentsAvailability -> 성공 가짜 응답 반환");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("ContentsSurface.GetContentsAvailability")]
    private static UniTask<SurfaceResult<CatalogPermissionResponse>> SuccessResult()
    {
        var resp = new CatalogPermissionResponse();
        return UniTask.FromResult(SurfaceResult<CatalogPermissionResponse>.Success(resp));
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(LoginInitialize), nameof(LoginInitialize.Init))]
internal static class LoginInitialize_Init_Patch
{
    private const string Hook = "LoginInitialize.Init";

    private static bool Prefix(ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            Offline.LogOnce("LoginInitialize.Init", "[SteamBypass] LoginInitialize.Init -> 완료 처리 (오프라인)");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("LoginInitialize.Init")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(HttpRequestInterceptor), nameof(HttpRequestInterceptor.IsCriticalError))]
internal static class HttpRequestInterceptor_IsCriticalError_Patch
{
    private static bool Prefix(ref bool __result)
    {
        if (!Offline.Enabled) return true;
        __result = false;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(HttpRequestInterceptor), nameof(HttpRequestInterceptor.HandleCriticalError))]
internal static class HttpRequestInterceptor_HandleCriticalError_Patch
{
    private const string Hook = "HttpRequestInterceptor.HandleCriticalError";

    private static bool Prefix(int errorCode, ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            Offline.WarnThrottled("HttpRequestInterceptor.HandleCriticalError", $"[SteamBypass] HttpRequestInterceptor.HandleCriticalError({errorCode}) 차단 (오프라인 유지)");
            Offline.NoteBlockedError();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("HttpRequestInterceptor.HandleCriticalError")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(ErrorDialogCollection), nameof(ErrorDialogCollection.FatalAPIServerError))]
internal static class ErrorDialogCollection_FatalAPIServerError_Patch
{
    private const string Hook = "ErrorDialogCollection.FatalAPIServerError";

    private static bool Prefix(ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            Offline.WarnThrottled("FatalAPIServerError", "[SteamBypass] FatalAPIServerError 팝업 차단 (오프라인 유지)");
            Offline.NoteBlockedError();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("ErrorDialogCollection.FatalAPIServerError")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(ErrorDialogCollection), nameof(ErrorDialogCollection.APIServerError))]
internal static class ErrorDialogCollection_APIServerError_Patch
{
    private static bool Prefix()
    {
        if (!Offline.Enabled) return true;
        Offline.WarnThrottled("APIServerError", "[SteamBypass] APIServerError 팝업 차단 (오프라인 유지)");
        Offline.NoteBlockedError();
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(ErrorDialogCollection), nameof(ErrorDialogCollection.ShowErrorForCode), new Type[] { typeof(int) })]
internal static class ErrorDialogCollection_ShowErrorForCode_Patch
{
    private const string Hook = "ErrorDialogCollection.ShowErrorForCode";

    private static bool Prefix(int errorCode, ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            Offline.WarnThrottled("ShowErrorForCode", $"[SteamBypass] ShowErrorForCode({errorCode}) 팝업 차단 (오프라인 유지)");
            Offline.NoteBlockedError();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("ErrorDialogCollection.ShowErrorForCode")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(ErrorDialogCollection), nameof(ErrorDialogCollection.ShowErrorForCode), new Type[] { typeof(SurfaceResult) })]
internal static class ErrorDialogCollection_ShowErrorForCode_SurfaceResult_Patch
{
    private const string Hook = "ErrorDialogCollection.ShowErrorForCode.SurfaceResult";

    private static bool Prefix(ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            Offline.WarnThrottled("ShowErrorForCode.SurfaceResult", "[SteamBypass] ShowErrorForCode(SurfaceResult) 팝업 차단 (오프라인 유지)");
            Offline.NoteBlockedError();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("ErrorDialogCollection.ShowErrorForCode.SurfaceResult")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(ErrorDialogCollection), nameof(ErrorDialogCollection.ShowNotLoggedInDialogAndRestart))]
internal static class ErrorDialogCollection_ShowNotLoggedInDialogAndRestart_Patch
{
    private const string Hook = "ErrorDialogCollection.ShowNotLoggedInDialogAndRestart";

    private static bool Prefix(ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            Offline.WarnThrottled("ShowNotLoggedInDialogAndRestart", "[SteamBypass] ShowNotLoggedInDialogAndRestart 팝업 차단 (오프라인 유지)");
            Offline.NoteBlockedError();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("ErrorDialogCollection.ShowNotLoggedInDialogAndRestart")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(ErrorDialogCollection), nameof(ErrorDialogCollection.ShowMaintenanceDialogAndQuit))]
internal static class ErrorDialogCollection_ShowMaintenanceDialogAndQuit_Patch
{
    private const string Hook = "ErrorDialogCollection.ShowMaintenanceDialogAndQuit";

    private static bool Prefix(ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            Offline.WarnThrottled("ShowMaintenanceDialogAndQuit", "[SteamBypass] ShowMaintenanceDialogAndQuit 팝업 차단 (오프라인 유지)");
            Offline.NoteBlockedError();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("ErrorDialogCollection.ShowMaintenanceDialogAndQuit")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}
