using HarmonyLib;
using Il2CppCysharp.Threading.Tasks;
using Il2CppHighendGames.GamePlatform;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main;
using Il2CppPlatinaLab.Main.Common.Dialog;
using Il2CppPlatinaLab.Main.Director;
using Il2CppPlatinaLab.Main.Endpoint;
using Il2CppPlatinaLab.Main.Endpoint.Model;
using Il2CppPlatinaLab.Main.Repository;
using Il2CppPlatinaLab.Main.Reward;
using Il2CppPlatinaLab.Main.Select.PersonalAgendaToastBoard;
using Il2CppPlatinaLab.Main.Story;
using Il2CppPlatinaLab.Main.Tutorial;
using Il2CppSteamworks;

namespace PLATiNALAB.Mod;

/// <summary>
/// 오프라인 독립 실행 환경에서 스팀 클라이언트 없이 게임이 온전히 기동되도록 Steamworks SDK 및 플랫폼을 우회한다.
/// 모든 Prefix는 OfflineMode=1(<see cref="Offline.Enabled"/>)일 때만 동작하고, 꺼져 있으면 게임 원본을 그대로 실행한다.
/// 닉네임·사용자 ID는 config.txt의 OfflineNickname / OfflineUserId (예전에는 제작자 값이 하드코딩돼 있었다).
/// </summary>
[OfflineOnly]
[HarmonyPatch(typeof(SteamAPI), nameof(SteamAPI.Init))]
internal static class SteamAPI_Init_Patch
{
    private static bool Prefix(ref bool __result)
    {
        if (!Offline.Enabled) return true;
        __result = true;
        Core.Log.Msg("[SteamBypass] SteamAPI.Init -> true (우회)");
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(SteamAPI), nameof(SteamAPI.InitEx))]
internal static class SteamAPI_InitEx_Patch
{
    private static bool Prefix(ref ESteamAPIInitResult __result, ref string OutSteamErrMsg)
    {
        if (!Offline.Enabled) return true;
        __result = ESteamAPIInitResult.k_ESteamAPIInitResult_OK;
        OutSteamErrMsg = string.Empty;
        Core.Log.Msg("[SteamBypass] SteamAPI.InitEx -> OK (우회)");
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(SteamAPI), nameof(SteamAPI.RestartAppIfNecessary))]
internal static class SteamAPI_RestartAppIfNecessary_Patch
{
    private static bool Prefix(ref bool __result)
    {
        if (!Offline.Enabled) return true;
        __result = false;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(SteamAPI), nameof(SteamAPI.IsSteamRunning))]
internal static class SteamAPI_IsSteamRunning_Patch
{
    private static bool Prefix(ref bool __result)
    {
        if (!Offline.Enabled) return true;
        __result = true;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(SteamAPI), nameof(SteamAPI.RunCallbacks))]
internal static class SteamAPI_RunCallbacks_Patch
{
    private static bool Prefix()
    {
        if (!Offline.Enabled) return true;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(SteamUser), nameof(SteamUser.GetSteamID))]
internal static class SteamUser_GetSteamID_Patch
{
    private static unsafe bool Prefix(ref CSteamID __result)
    {
        if (!Offline.Enabled) return true;
        ulong val = Offline.SteamId64;
        __result = *(CSteamID*)&val;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(SteamUser), nameof(SteamUser.BLoggedOn))]
internal static class SteamUser_BLoggedOn_Patch
{
    private static bool Prefix(ref bool __result)
    {
        if (!Offline.Enabled) return true;
        __result = true;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(SteamUser), nameof(SteamUser.GetAuthTicketForWebApi))]
internal static class SteamUser_GetAuthTicketForWebApi_Patch
{
    private static unsafe bool Prefix(ref HAuthTicket __result)
    {
        if (!Offline.Enabled) return true;
        uint val = 1;
        __result = *(HAuthTicket*)&val;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(InteropHelp), nameof(InteropHelp.TestIfAvailableClient))]
internal static class InteropHelp_TestIfAvailableClient_Patch
{
    private static bool Prefix()
    {
        if (!Offline.Enabled) return true;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(Platform), nameof(Platform.PlatformUserId), MethodType.Getter)]
internal static class Platform_PlatformUserId_Patch
{
    private static bool Prefix(ref string __result)
    {
        if (!Offline.Enabled) return true;
        __result = Offline.UserId;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(Platform), nameof(Platform.GetAuthToken))]
internal static class Platform_GetAuthToken_Patch
{
    private const string Hook = "Platform.GetAuthToken";

    private static bool Prefix(ref UniTask<string> __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = GetAuthTokenLocal();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("Platform.GetAuthToken")]
    private static UniTask<string> GetAuthTokenLocal()
    {
        return UniTask.FromResult("platinalab-offline-auth-token");
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(LoginProcedure), nameof(LoginProcedure.LoginAndLoadProfile))]
internal static class LoginProcedure_LoginAndLoadProfile_Patch
{
    private const string Hook = "LoginProcedure.LoginAndLoadProfile";
    private const string SetupHook = "LoginProcedure.SetupOfflineSession";
    private const string DbUserIdHook = "LoginProcedure.Db.UserId";
    private const string DbNicknameHook = "LoginProcedure.Db.UserNickname";
    private const string DbNicknameValidHook = "LoginProcedure.Db.IsUserNicknameValid";
    private const string DbSessionTokenHook = "LoginProcedure.Db.UserSessionToken";
    private const string DbProfileLoadedHook = "LoginProcedure.Db.IsUserProfileLoaded";

    private static bool Prefix(ref UniTask<LoginResultType> __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            TrySetupOfflineSession();
            __result = SuccessResult();
            Offline.NoteBootCompleted();
            Core.Log.Msg("[SteamBypass] LoginProcedure.LoginAndLoadProfile -> Success (오프라인 세션 설정 완료)");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    private static void TrySetupOfflineSession()
    {
        if (HookGuard.IsDisabled(SetupHook)) return;
        RuntimeDatabase db = null;
        try { db = GetDatabaseDirect(); }
        catch (Exception e) { HookGuard.Fail(SetupHook, e); }
        if (db is null || db.WasCollected) return;
        TrySetDbUserId(db);
        TrySetDbNickname(db);
        TrySetDbNicknameValid(db);
        TrySetDbSessionToken(db);
        TrySetDbProfileLoaded(db);
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(SetupHook)]
    private static RuntimeDatabase GetDatabaseDirect() => RuntimeDatabase.Instance;

    private static void TrySetDbUserId(RuntimeDatabase db)
    {
        if (!HookGuard.IsDisabled(DbUserIdHook))
        {
            try { SetDbUserIdDirect(db); return; }
            catch (Exception e) { HookGuard.Fail(DbUserIdHook, e); }
        }
        SetReactiveValue(UpdateResilience.SafeGetFieldOrProperty<object>(db, "UserId"), Offline.UserId);
    }

    private static void TrySetDbNickname(RuntimeDatabase db)
    {
        if (!HookGuard.IsDisabled(DbNicknameHook))
        {
            try { SetDbNicknameDirect(db); return; }
            catch (Exception e) { HookGuard.Fail(DbNicknameHook, e); }
        }
        SetReactiveValue(UpdateResilience.SafeGetFieldOrProperty<object>(db, "UserNickname"), Offline.Nickname);
    }

    private static void TrySetDbNicknameValid(RuntimeDatabase db)
    {
        if (!HookGuard.IsDisabled(DbNicknameValidHook))
        {
            try { SetDbNicknameValidDirect(db); return; }
            catch (Exception e) { HookGuard.Fail(DbNicknameValidHook, e); }
        }
        SetReactiveValue(UpdateResilience.SafeGetFieldOrProperty<object>(db, "IsUserNicknameValid"), true);
    }

    private static void TrySetDbSessionToken(RuntimeDatabase db)
    {
        if (!HookGuard.IsDisabled(DbSessionTokenHook))
        {
            try { SetDbSessionTokenDirect(db); return; }
            catch (Exception e) { HookGuard.Fail(DbSessionTokenHook, e); }
        }
        SetReactiveValue(UpdateResilience.SafeGetFieldOrProperty<object>(db, "UserSessionToken"), "platinalab-offline-session");
    }

    private static void TrySetDbProfileLoaded(RuntimeDatabase db)
    {
        if (!HookGuard.IsDisabled(DbProfileLoadedHook))
        {
            try { SetDbProfileLoadedDirect(db); return; }
            catch (Exception e) { HookGuard.Fail(DbProfileLoadedHook, e); }
        }
        SetReactiveValue(UpdateResilience.SafeGetFieldOrProperty<object>(db, "IsUserProfileLoaded"), true);
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbUserIdHook)]
    private static void SetDbUserIdDirect(RuntimeDatabase db)
    {
        if (db.UserId is not null)
            db.UserId.Value = new Il2CppPlatinaLab.Main.User.UserId(new Il2CppSystem.Guid(BuildOfflineUserGuidString()));
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbNicknameHook)]
    private static void SetDbNicknameDirect(RuntimeDatabase db) { if (db.UserNickname is not null) db.UserNickname.Value = Offline.Nickname; }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbNicknameValidHook)]
    private static void SetDbNicknameValidDirect(RuntimeDatabase db) { if (db.IsUserNicknameValid is not null) db.IsUserNicknameValid.Value = true; }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbSessionTokenHook)]
    private static void SetDbSessionTokenDirect(RuntimeDatabase db) { if (db.UserSessionToken is not null) db.UserSessionToken.Value = "platinalab-offline-session"; }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbProfileLoadedHook)]
    private static void SetDbProfileLoadedDirect(RuntimeDatabase db) { if (db.IsUserProfileLoaded is not null) db.IsUserProfileLoaded.Value = true; }

    private static string BuildOfflineUserGuidString()
    {
        if (Guid.TryParse(Offline.UserId, out var parsed)) return parsed.ToString("D");
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes("platinalab-offline:" + (Offline.UserId ?? "")));
        var bytes = new byte[16];
        Array.Copy(hash, bytes, 16);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50); // RFC 4122 v5
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // RFC 4122 variant
        return new Guid(bytes).ToString("D");
    }

    private static void SetReactiveValue(object reactive, object value)
    {
        if (reactive == null) return;
        try
        {
            const System.Reflection.BindingFlags declared =
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
            System.Reflection.PropertyInfo prop = null;
            for (var cur = reactive.GetType(); cur != null && cur != typeof(object); cur = cur.BaseType)
            {
                try
                {
                    var candidate = cur.GetProperty("Value", declared);
                    if (candidate != null && candidate.GetIndexParameters().Length == 0 && candidate.CanWrite)
                    {
                        prop = candidate;
                        break;
                    }
                }
                catch (System.Reflection.AmbiguousMatchException)
                {
                    foreach (var p in cur.GetProperties(declared))
                    {
                        if (p.Name == "Value" && p.GetIndexParameters().Length == 0 && p.CanWrite)
                        {
                            prop = p;
                            break;
                        }
                    }
                    if (prop != null) break;
                }
            }
            if (prop != null && prop.CanWrite)
            {
                if (value is string s && prop.PropertyType != typeof(string) && prop.PropertyType != typeof(object))
                {
                    foreach (var ctor in prop.PropertyType.GetConstructors())
                    {
                        var ps = ctor.GetParameters();
                        if (ps.Length != 1) continue;
                        var pt = ps[0].ParameterType;
                        try
                        {
                            if (pt == typeof(string))
                            {
                                value = ctor.Invoke(new object[] { s });
                                break;
                            }
                            if (pt.Name == "Guid")
                            {
                                var guidObj = pt.GetConstructor(new[] { typeof(string) })?.Invoke(new object[] { BuildOfflineUserGuidString() });
                                if (guidObj != null)
                                {
                                    value = ctor.Invoke(new object[] { guidObj });
                                    break;
                                }
                            }
                        }
                        catch { }
                    }
                }
                prop.SetValue(reactive, value);
            }
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[SteamBypass] RuntimeDatabase 리플렉션 설정 실패(계속 진행): {e.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("LoginProcedure.LoginAndLoadProfile")]
    private static UniTask<LoginResultType> SuccessResult()
    {
        return UniTask.FromResult(LoginResultType.Success);
    }
}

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
        var ctors = typeof(LoginOutcome).GetConstructors();
        Array.Sort(ctors, static (a, b) => b.GetParameters().Length.CompareTo(a.GetParameters().Length));
        foreach (var ctor in ctors)
        {
            var ps = ctor.GetParameters();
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
                if (ctor.Invoke(args) is LoginOutcome created) return created;
            }
            catch { }
        }
        return null;
    }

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
        UpdateResilience.SafeSetFieldOrProperty(profile, "PlayerCode", "OFFLINE");
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(SetProfileFieldsDirectHook)]
    private static void SetProfileFieldsDirect(UserProfile profile)
    {
        profile.Nickname = Offline.Nickname;
        profile.PlayerCode = "OFFLINE";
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

[OfflineOnly]
[HarmonyPatch(typeof(RewardManager), nameof(RewardManager.Load))]
internal static class RewardManager_Load_Patch
{
    private const string Hook = "RewardManager.Load";

    private static bool Prefix(RewardManager __instance, ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            EnsureRewardMap(__instance);
            __result = CompletedTask();
            Offline.LogOnce("RewardManager.Load", "[SteamBypass] RewardManager.Load -> 성공 완료 (오프라인)");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    private const string EnsureRewardMapDirectHook = "RewardManager.EnsureRewardMapDirect";
    private const string CreateRewardMapFallbackHook = "RewardManager.CreateRewardMapFallback";

    private static void EnsureRewardMap(RewardManager instance)
    {
        if (instance is null || instance.WasCollected) return;
        if (!HookGuard.IsDisabled(EnsureRewardMapDirectHook))
        {
            try
            {
                EnsureRewardMapDirect(instance);
                return;
            }
            catch (Exception e) { HookGuard.Fail(EnsureRewardMapDirectHook, e); }
        }
        try
        {
            if (UpdateResilience.SafeGetFieldOrProperty<object>(instance, "_newRewardMap") == null && !HookGuard.IsDisabled(CreateRewardMapFallbackHook))
            {
                var map = CreateRewardMapFallback();
                if (map != null) UpdateResilience.SafeSetFieldOrProperty(instance, "_newRewardMap", map);
            }
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(CreateRewardMapFallbackHook, e))
                Core.Log.Warning($"[SteamBypass] EnsureRewardMap 폴백 실패: {e.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(EnsureRewardMapDirectHook)]
    private static void EnsureRewardMapDirect(RewardManager instance)
    {
        if (instance._newRewardMap is null)
            instance._newRewardMap = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppPlatinaLab.DataModel.Reward>();
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CreateRewardMapFallbackHook)]
    private static object CreateRewardMapFallback() =>
        new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppPlatinaLab.DataModel.Reward>();

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("RewardManager.Load")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(RewardManager), nameof(RewardManager.FetchAllUnlockStates))]
internal static class RewardManager_FetchAllUnlockStates_Patch
{
    private const string Hook = "RewardManager.FetchAllUnlockStates";

    private static bool Prefix(ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            Offline.LogOnce("RewardManager.FetchAllUnlockStates", "[SteamBypass] RewardManager.FetchAllUnlockStates -> 성공 완료 (오프라인)");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("RewardManager.FetchAllUnlockStates")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(PersonalAgendaToastBoardFriendsPage), nameof(PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI))]
internal static class PersonalAgendaToastBoardFriendsPage_FetchFocusInfoViaAPI_Patch
{
    private const string Hook = "PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI";

    private static bool Prefix(ref UniTask<Il2CppReferenceArray<Il2CppSystem.ValueTuple<string, Il2CppSystem.Nullable<int>>>> __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = SuccessResult();
            Offline.LogOnce("PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI", "[SteamBypass] PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI -> 빈 배열 반환");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI")]
    private static UniTask<Il2CppReferenceArray<Il2CppSystem.ValueTuple<string, Il2CppSystem.Nullable<int>>>> SuccessResult()
    {
        var arr = new Il2CppReferenceArray<Il2CppSystem.ValueTuple<string, Il2CppSystem.Nullable<int>>>(0);
        return UniTask.FromResult(arr);
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(SocialSurface), nameof(SocialSurface.GetScoreRecordsOfFocusedUsers))]
internal static class SocialSurface_GetScoreRecordsOfFocusedUsers_Patch
{
    private const string Hook = "SocialSurface.GetScoreRecordsOfFocusedUsers";

    private static bool Prefix(ref UniTask<SurfaceResult<Il2CppReferenceArray<SocialFocusedUserScoreRecordEntry>>> __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = SuccessResult();
            Offline.LogOnce("SocialSurface.GetScoreRecordsOfFocusedUsers", "[SteamBypass] SocialSurface.GetScoreRecordsOfFocusedUsers -> 빈 배열 반환");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("SocialSurface.GetScoreRecordsOfFocusedUsers")]
    private static UniTask<SurfaceResult<Il2CppReferenceArray<SocialFocusedUserScoreRecordEntry>>> SuccessResult()
    {
        var arr = new Il2CppReferenceArray<SocialFocusedUserScoreRecordEntry>(0);
        return UniTask.FromResult(SurfaceResult<Il2CppReferenceArray<SocialFocusedUserScoreRecordEntry>>.Success(arr));
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(SocialSurface), nameof(SocialSurface.GetFollowingList))]
internal static class SocialSurface_GetFollowingList_Patch
{
    private const string Hook = "SocialSurface.GetFollowingList";

    private static bool Prefix(ref UniTask<SurfaceResult<Il2CppReferenceArray<SocialUserFollowingListEntry>>> __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = SuccessResult();
            Offline.LogOnce("SocialSurface.GetFollowingList", "[SteamBypass] SocialSurface.GetFollowingList -> 빈 배열 반환");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("SocialSurface.GetFollowingList")]
    private static UniTask<SurfaceResult<Il2CppReferenceArray<SocialUserFollowingListEntry>>> SuccessResult()
    {
        var arr = new Il2CppReferenceArray<SocialUserFollowingListEntry>(0);
        return UniTask.FromResult(SurfaceResult<Il2CppReferenceArray<SocialUserFollowingListEntry>>.Success(arr));
    }
}

/// <summary>
/// 오프라인 모드에서 게임이 로그인·서버 실패로 스스로 종료하는 것만 막는다. 사용자가 메뉴에서 누른 종료는 허용한다
/// (decf3b7에서는 모든 종료를 막아 게임 메뉴로 끌 수 없었다). 판단 기준은 <see cref="Offline.ShouldBlockQuit"/>.
/// </summary>
[OfflineOnly]
[HarmonyPatch(typeof(UnityEngine.Application), nameof(UnityEngine.Application.Quit), new Type[] { })]
internal static class Application_Quit_Patch
{
    private static bool Prefix()
    {
        if (!Offline.ShouldBlockQuit(out var reason)) return true;
        Offline.WarnThrottled("Application.Quit", $"[SteamBypass] Application.Quit() 차단 ({reason}) — 오프라인 실행 유지. 종료하려면 2초 뒤 다시 종료를 누르세요.");
        return false;
    }
}

/// <summary>
/// Application.Quit(int) 오버로드도 같은 정책으로 막는다 (20차). 인자 없는 Quit()만 막으면 게임이 종료 코드를 넘기는
/// 경로로 바꾸거나 이미 그렇게 부르는 경우 오프라인 실행이 그대로 꺼진다.
/// </summary>
[OfflineOnly]
[HarmonyPatch(typeof(UnityEngine.Application), nameof(UnityEngine.Application.Quit), new Type[] { typeof(int) })]
internal static class Application_QuitExitCode_Patch
{
    private static bool Prefix(int exitCode)
    {
        if (!Offline.ShouldBlockQuit(out var reason)) return true;
        Offline.WarnThrottled("Application.QuitExitCode", $"[SteamBypass] Application.Quit({exitCode}) 차단 ({reason}) — 오프라인 실행 유지. 종료하려면 2초 뒤 다시 종료를 누르세요.");
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(StoryManager), nameof(StoryManager.IsPrologueFirstHalfRead), MethodType.Getter)]
internal static class StoryManager_IsPrologueFirstHalfRead_Patch
{
    private static bool Prefix(ref bool __result)
    {
        if (!Offline.Enabled) return true;
        __result = true;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(StoryManager), nameof(StoryManager.IsPrologueSecondHalfRead), MethodType.Getter)]
internal static class StoryManager_IsPrologueSecondHalfRead_Patch
{
    private static bool Prefix(ref bool __result)
    {
        if (!Offline.Enabled) return true;
        __result = true;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(StoryManager), nameof(StoryManager.IsStoryRead))]
internal static class StoryManager_IsStoryRead_Patch
{
    private static bool Prefix(ref bool __result)
    {
        if (!Offline.Enabled) return true;
        __result = true;
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(TitleDirector), nameof(TitleDirector.LoadPrologueScene))]
internal static class TitleDirector_LoadPrologueScene_Patch
{
    private const string Hook = "TitleDirector.LoadPrologueScene";
    private const string NextSceneHook = "TitleDirector.LoadNextSceneDirect";

    private static bool Prefix(TitleDirector __instance, ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            // 61차: 다음 씬 전환에 실패했는데도 원본을 막고 완료를 돌려주면 타이틀 화면에서 아무 씬으로도 넘어가지 않아 영구히 멈춘다
            // (무한 대기). 전환을 실제로 요청했을 때만 원본(프롤로그)을 건너뛰고, 아니면 원본을 실행해 프롤로그를 보여 준다.
            if (!TryLoadNextScene(__instance))
            {
                Offline.LogOnce(Hook + ".fallback", "[SteamBypass] TitleDirector.LoadPrologueScene: MainMenu 직행 실패 → 원본(프롤로그) 실행");
                return true;
            }
            __result = CompletedTask();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    private static bool TryLoadNextScene(TitleDirector instance)
    {
        if (instance is null || instance.WasCollected || HookGuard.IsDisabled(NextSceneHook)) return false;
        try { return LoadNextSceneDirect(instance); }
        catch (Exception e)
        {
            HookGuard.Fail(NextSceneHook, e);
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(NextSceneHook)]
    private static bool LoadNextSceneDirect(TitleDirector instance)
    {
        Core.Log.Msg("[SteamBypass] TitleDirector.LoadPrologueScene 스킵 -> MainMenu로 직행");
        instance.LoadNextScene("MainMenu");
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(TutorialLauncher), nameof(TutorialLauncher.Enter))]
internal static class TutorialLauncher_Enter_Patch
{
    private static bool Prefix()
    {
        if (!Offline.Enabled) return true;
        Core.Log.Msg("[SteamBypass] TutorialLauncher.Enter 차단 (튜토리얼 스킵)");
        return false;
    }
}

[OfflineOnly]
[HarmonyPatch(typeof(StorySequenceDirector), nameof(StorySequenceDirector.AskTutorialAndProceed))]
internal static class StorySequenceDirector_AskTutorialAndProceed_Patch
{
    private const string Hook = "StorySequenceDirector.AskTutorialAndProceed";

    private static bool Prefix(ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("StorySequenceDirector.AskTutorialAndProceed")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}

[OfflineOnly]
[HarmonyPatch(typeof(StorySequenceDirector), nameof(StorySequenceDirector.LoadTutorialScene))]
internal static class StorySequenceDirector_LoadTutorialScene_Patch
{
    private const string Hook = "StorySequenceDirector.LoadTutorialScene";

    private static bool Prefix(ref UniTask __result)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = CompletedTask();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("StorySequenceDirector.LoadTutorialScene")]
    private static UniTask CompletedTask() => UniTask.CompletedTask;
}
