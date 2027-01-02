using HarmonyLib;
using Il2CppCysharp.Threading.Tasks;
using Il2CppHighendGames.GamePlatform;
using Il2CppPlatinaLab.Main;
using Il2CppPlatinaLab.Main.Director;
using Il2CppPlatinaLab.Main.Repository;
using Il2CppSteamworks;
using Il2CppPlatinaLab.Main.InGame.Skin;
using Il2CppPlatinaLab.Main.User.Profile;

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
    private const string DbPlayItemsHook = "LoginProcedure.Db.PlayItems";
    private const string DbVoiceSetHook = "LoginProcedure.Db.VoiceSet";
    private const string DbProfileItemsHook = "LoginProcedure.Db.ProfileItems";

    /// <summary>게임이 처음부터 주는 기본 꾸미기 항목의 번호 (캐릭터 1 = "airing", 기기 스킨 1 = "default", 노트 스킨 1 = "default_bar" — 2026-12-23 빌드 27621406 실측).</summary>
    private const int DefaultItemId = 1;
    private const string OfflineSessionToken = "platinalab-offline-session";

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
        TrySetDbItems(db);
        TrySetDbProfileLoaded(db);
    }

    /// <summary>
    /// 장착 항목을 기본값으로 채운다. 빌드 27621406부터 장착 항목이 카탈로그 번호(값 형식)라, 비워 두면 0번을 찾다가
    /// KeyNotFoundException으로 플레이 로딩이 멈춘다 (실측: DeviceSkinConfigDirector.Initialize). 해금 상태는 건드리지 않는다.
    /// </summary>
    private static void TrySetDbItems(RuntimeDatabase db)
    {
        if (!HookGuard.IsDisabled(DbPlayItemsHook))
        {
            try { SetDbPlayItemsDirect(db); }
            catch (Exception e) { HookGuard.Fail(DbPlayItemsHook, e); }
        }
        if (!HookGuard.IsDisabled(DbVoiceSetHook))
        {
            try { SetDbVoiceSetDirect(db); }
            catch (Exception e) { HookGuard.Fail(DbVoiceSetHook, e); }
        }
        if (!HookGuard.IsDisabled(DbProfileItemsHook))
        {
            try { SetDbProfileItemsDirect(db); }
            catch (Exception e) { HookGuard.Fail(DbProfileItemsHook, e); }
        }
    }

    /// <summary>플레이에 꼭 필요한 항목 (캐릭터, 기기·노트 스킨, 타격음). 하나라도 0번이면 곡 소개 화면에서 멈춘다.</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbPlayItemsHook)]
    private static void SetDbPlayItemsDirect(RuntimeDatabase db)
    {
        if (db is null || db.WasCollected) return;
        var character = db.UserCurrentCharacter;
        if (character is not null && !character.WasCollected && character.Value.CharacterId == 0)
            character.Value = (Il2CppPlatinaLab.Main.Character.Character)DefaultItemId;
        var deviceSkin = db.UserCurrentDeviceSkin;
        if (deviceSkin is not null && !deviceSkin.WasCollected && deviceSkin.Value.Id == 0)
            deviceSkin.Value = (InGameDeviceSkin)DefaultItemId;
        var noteSkin = db.UserCurrentNoteSkin;
        if (noteSkin is not null && !noteSkin.WasCollected && noteSkin.Value.Id == 0)
            noteSkin.Value = (InGameNoteSkin)DefaultItemId;
        var hitSound = db.UserCurrentHitSound;
        if (hitSound is not null && !hitSound.WasCollected && hitSound.Value.Id == 0)
            hitSound.Value = (HitSound)DefaultItemId;
    }

    /// <summary>
    /// 장착 캐릭터의 음성 세트. 비어 있으면 CharacterSpeechHandler.Initialize의 KeyNotFoundException이
    /// ResultDirector.Prepare까지 올라가 결과 화면이 검게 멈춘다 (2026-12-23 실측).
    /// 인터롭으로 부르는 멤버는 게임이 직접 쓰는 TryGetValue·set_Item만 쓴다 (다른 제네릭 멤버는 네이티브 본문이 없을 수 있다).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbVoiceSetHook)]
    private static void SetDbVoiceSetDirect(RuntimeDatabase db)
    {
        if (db is null || db.WasCollected) return;
        var charProp = db.UserCurrentCharacter;
        if (charProp is null || charProp.WasCollected) return;
        int character = charProp.Value.CharacterId;
        if (character == 0) return;
        var selected = db.UserCharacterSelectedVoiceSetId;
        if (selected is null || selected.WasCollected) return;
        if (selected.TryGetValue(character, out int current) && current != 0) return;
        var voiceManager = Il2CppPlatinaLab.Main.Character.Voice.VoiceSetManager.Instance;
        if (voiceManager is null || voiceManager.WasCollected) return;
        int voiceSet = voiceManager.GetDefaultVoiceSetId(character);
        if (voiceSet == 0)
        {
            Offline.LogOnce("Db.VoiceSet", $"[SteamBypass] 캐릭터 {character}의 기본 음성 세트를 찾지 못함 (결과 화면이 멈출 수 있음)");
            return;
        }
        selected[character] = voiceSet;
    }

    /// <summary>화면 표시용 항목 (프로필 아이콘·배경판·칭호, 메인 메뉴 배경). 비어도 멈추지는 않지만 화면이 비고 예외 로그가 쌓인다.</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbProfileItemsHook)]
    private static void SetDbProfileItemsDirect(RuntimeDatabase db)
    {
        if (db is null || db.WasCollected) return;
        var bg = db.UserMainMenuBackgroundId;
        if (bg is not null && !bg.WasCollected && bg.Value == 0) bg.Value = DefaultItemId;
        var icon = db.UserCurrentProfileIcon;
        if (icon is not null && !icon.WasCollected && icon.Value.Id == 0) icon.Value = (ProfileIcon)DefaultItemId;
        var plate = db.UserCurrentProfilePlate;
        if (plate is not null && !plate.WasCollected && plate.Value.Id == 0) plate.Value = (ProfilePlate)DefaultItemId;
        var subtitle = db.UserCurrentProfileSubtitle;
        if (subtitle is not null && !subtitle.WasCollected && subtitle.Value.Id == 0) subtitle.Value = (ProfileSubtitle)DefaultItemId;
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
        SetReactiveValue(UpdateResilience.SafeGetFieldOrProperty<object>(db, "UserSessionToken"), OfflineSessionToken);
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
        var prop = db.UserId;
        if (prop is not null && !prop.WasCollected)
            prop.Value = new Il2CppPlatinaLab.Main.User.UserId(new Il2CppSystem.Guid(BuildOfflineUserGuidString()));
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbNicknameHook)]
    private static void SetDbNicknameDirect(RuntimeDatabase db)
    {
        var prop = db.UserNickname;
        if (prop is not null && !prop.WasCollected) prop.Value = Offline.Nickname;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbNicknameValidHook)]
    private static void SetDbNicknameValidDirect(RuntimeDatabase db)
    {
        var prop = db.IsUserNicknameValid;
        if (prop is not null && !prop.WasCollected) prop.Value = true;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbSessionTokenHook)]
    private static void SetDbSessionTokenDirect(RuntimeDatabase db)
    {
        var prop = db.UserSessionToken;
        if (prop is not null && !prop.WasCollected) prop.Value = OfflineSessionToken;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DbProfileLoadedHook)]
    private static void SetDbProfileLoadedDirect(RuntimeDatabase db)
    {
        var prop = db.IsUserProfileLoaded;
        if (prop is not null && !prop.WasCollected) prop.Value = true;
    }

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
        if (reactive == null || (reactive is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase il2 && il2.WasCollected)) return;
        try
        {
            var prop = FindWritableValueProperty(reactive.GetType());
            if (prop == null || !prop.CanWrite) return;
            if (value is string s && prop.PropertyType != typeof(string) && prop.PropertyType != typeof(object)
                && TryConvertStringForProperty(prop.PropertyType, s, out var converted))
            {
                value = converted;
            }
            prop.SetValue(reactive, value);
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[SteamBypass] RuntimeDatabase 리플렉션 설정 실패(계속 진행): {e.Message}");
        }
    }

    private static System.Reflection.PropertyInfo FindWritableValueProperty(Type startType)
    {
        const System.Reflection.BindingFlags declared =
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
        for (var cur = startType; cur != null && cur != typeof(object); cur = cur.BaseType)
        {
            try
            {
                var candidate = cur.GetProperty("Value", declared);
                if (candidate != null && candidate.GetIndexParameters().Length == 0 && candidate.CanWrite)
                    return candidate;
            }
            catch (System.Reflection.AmbiguousMatchException)
            {
                try
                {
                    foreach (var p in cur.GetProperties(declared))
                    {
                        if (p.Name == "Value" && p.GetIndexParameters().Length == 0 && p.CanWrite)
                            return p;
                    }
                }
                catch { }
            }
            catch { }
        }
        return null;
    }

    private static bool TryConvertStringForProperty(Type propertyType, string text, out object converted)
    {
        converted = null;
        System.Reflection.ConstructorInfo[] ctors;
        try { ctors = propertyType.GetConstructors(); }
        catch { return false; }
        foreach (var ctor in ctors)
        {
            System.Reflection.ParameterInfo[] ps;
            try { ps = ctor.GetParameters(); }
            catch { continue; }
            if (ps.Length != 1) continue;
            var pt = ps[0].ParameterType;
            try
            {
                if (pt == typeof(string))
                {
                    converted = ctor.Invoke(new object[] { text });
                    return true;
                }
                if (pt.Name == "Guid")
                {
                    var guidObj = pt.GetConstructor(new[] { typeof(string) })?.Invoke(new object[] { BuildOfflineUserGuidString() });
                    if (guidObj != null)
                    {
                        converted = ctor.Invoke(new object[] { guidObj });
                        return true;
                    }
                }
            }
            catch { }
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("LoginProcedure.LoginAndLoadProfile")]
    private static UniTask<LoginResultType> SuccessResult()
    {
        return UniTask.FromResult(LoginResultType.Success);
    }
}
