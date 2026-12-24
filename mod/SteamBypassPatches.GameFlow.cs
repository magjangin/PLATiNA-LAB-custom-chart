using HarmonyLib;
using Il2CppCysharp.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main.Campaign;
using Il2CppPlatinaLab.Main.Director;
using Il2CppPlatinaLab.Main.Endpoint;
using Il2CppPlatinaLab.Main.Endpoint.Model;
using Il2CppPlatinaLab.Main.Reward;
using Il2CppPlatinaLab.Main.Select.PersonalAgendaToastBoard;
using Il2CppPlatinaLab.Main.Story;
using Il2CppPlatinaLab.Main.Tutorial;

namespace PLATiNALAB.Mod;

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
        if (instance is null || instance.WasCollected) return;
        var existing = instance._newRewardMap;
        if (existing is null || existing.WasCollected)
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
            SongOwnership.ApplyOffline(); // 이 메서드가 하던 보유 곡 조회(GetUserSongsV3 → SongService.ApplyUserSongs)를 기록으로 대신한다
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

/// <summary>
/// 선곡 화면 왼쪽 알림판(행사 진행도·친구 점수). 둘 다 로그인할 때 서버가 준 자료로 채워지므로 오프라인에는 보여 줄 것이 없다.
/// 그대로 두면 행사 칸이 <c>CampaignManager.MainCampaignState</c>를 읽다 NullReferenceException을 던지고, 그 예외가
/// <c>SongSelectDirector.Prepare</c>를 통째로 중단시킨다. 그러면 게임이 커튼을 걷지 못하고 <c>OnSceneVisible</c>도 오지 않아
/// 그 안에서 풀리는 미리듣기 잠금(<c>PreviewManager.AllowPlayback</c>)이 끝까지 남는다(2026-12-24 무인 점검에서 발견).
/// 게임이 알림판을 만들지 못했을 때와 똑같이 판을 끈다. 행사 칸만 끄면 게임이 빈 첫 칸을 골라 흰 상자만 남는다.
/// </summary>
[OfflineOnly]
[HarmonyPatch(typeof(PersonalAgendaToastBoard), nameof(PersonalAgendaToastBoard.Init))]
internal static class PersonalAgendaToastBoard_Init_Patch
{
    private const string Hook = "PersonalAgendaToastBoard.Init";

    private static bool Prefix(PersonalAgendaToastBoard __instance)
    {
        if (!Offline.Enabled) return true;
        if (HookGuard.IsDisabled(Hook)) return true;
        try
        {
            if (!HideWithoutServerData(__instance)) return true;
            Offline.LogOnce(Hook, "[SteamBypass] 행사·친구 자료가 없어 선곡 화면 알림판을 숨깁니다 (오프라인)");
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    /// <summary>행사 자료가 있으면 false(원본대로), 없으면 알림판을 끄고 true.</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static bool HideWithoutServerData(PersonalAgendaToastBoard board)
    {
        if (board is null || board.WasCollected) return false;
        if (CampaignManager.s_idAndMainQuestLineMap is not null && CampaignManager.s_idAndResearchQuestLineMap is not null) return false;
        // 판이 꺼질 때(OnDisable) 게임이 지금 칸을 PlayerPrefs에 저장한다 → 온라인에서 고른 칸이 바뀌지 않게 저장된 값을 넣어 둔다
        int saved = UnityEngine.PlayerPrefs.GetInt("PersonalAgendaToastBoard", -1);
        if (saved >= 0) board._currentVisiblePage = (PersonalAgendaToastBoardPageType)saved;
        board.gameObject.SetActive(false);
        return true;
    }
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
        Offline.WarnThrottled("Application.Quit", $"[SteamBypass] Application.Quit() 차단 (오프라인 실행 유지): {reason}");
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
        Offline.WarnThrottled("Application.QuitExitCode", $"[SteamBypass] Application.Quit({exitCode}) 차단 (오프라인 실행 유지): {reason}");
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

    /// <summary>
    /// 프롤로그 대신 넘어갈 씬 이름. 인터롭에 드러나지 않는 문자열 의존이라, 하네스 [Scene](124차)이 게임 빌드 씬 목록
    /// (*_Data\globalgamemanagers의 Assets/…/MainMenu.unity)에 그대로 있는지 확인한다. 이름이 바뀌면 LoadNextScene이
    /// 예외 없이 아무 씬으로도 넘어가지 않아 61차의 "타이틀에서 영구 대기"가 다시 생길 수 있다.
    /// </summary>
    internal const string MainMenuScene = "MainMenu";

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
                Offline.LogOnce(Hook + ".fallback", $"[SteamBypass] TitleDirector.LoadPrologueScene: {MainMenuScene} 직행 실패 → 원본(프롤로그) 실행");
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
        Core.Log.Msg($"[SteamBypass] TitleDirector.LoadPrologueScene 스킵 -> {MainMenuScene}로 직행");
        instance.LoadNextScene(MainMenuScene);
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
        Offline.LogOnce("TutorialLauncher.Enter", "[SteamBypass] TutorialLauncher.Enter 차단 (튜토리얼 스킵)");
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
