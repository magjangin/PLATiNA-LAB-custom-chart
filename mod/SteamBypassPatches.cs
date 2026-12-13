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
