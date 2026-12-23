using HarmonyLib;
using Il2CppHighendGames.HEAudio;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main.Catalog;
using Il2CppPlatinaLab.Main.Select.Preview.Controller;
using Il2CppPlatinaLab.Main.UI.InGame;
using UnityEngine;

namespace PLATiNALAB.Mod;

[HarmonyPatch(typeof(CoverManager), nameof(CoverManager.GetCoverSprite))]
internal static class CoverManager_GetCoverSprite_Patch
{
    private const string Hook = "CoverManager.GetCoverSprite";

    private static void Postfix(string songId, ref Sprite __result)
    {
        // 선곡 화면에서 모든 곡의 배너마다 불린다 → 접두사 단락 후 ById 1회 조회로 끝낸다
        if (HookGuard.IsDisabled(Hook) || songId == null || !songId.StartsWith(CustomSongs.IdPrefix, StringComparison.Ordinal)) return;
        var song = CustomSongs.ById(songId);
        var path = song?.ThumbnailPath;
        if (path == null) return;
        try
        {
            var sprite = CustomMedia.GetCover(path);
            if (sprite is not null) __result = sprite;
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e)) Core.Log.Error($"[CustomMedia] 커버 처리 실패: {e}");
        }
    }
}

/// <summary>
/// 선곡 화면(목록·상세)은 커버를 비동기로 불러와 Image에 직접 그린다 (빌드 27621406부터). 커스텀 곡은 원본을 건너뛰고 바로 그린다.
/// 먼저 Clear로 그 Image에 걸린 이전 곡의 로딩을 취소해야 늦게 끝난 공식 곡 커버가 커스텀 커버를 덮지 않는다.
/// 커버 파일이 없는 곡은 원본대로 (AddressableKeyRedirect를 거쳐 기반 곡 커버가 나온다).
/// </summary>
[HarmonyPatch(typeof(CoverManager), nameof(CoverManager.Display))]
internal static class CoverManager_Display_Patch
{
    private const string Hook = "CoverManager.Display";

    private static bool Prefix(CoverManager __instance, UnityEngine.UI.Image image, string songId)
    {
        if (HookGuard.IsDisabled(Hook) || songId == null || !songId.StartsWith(CustomSongs.IdPrefix, StringComparison.Ordinal)) return true;
        var path = CustomSongs.ById(songId)?.ThumbnailPath;
        if (path == null || __instance is null || image is null) return true;
        try { return !TryDisplay(__instance, image, path); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e)) Core.Log.Error($"[CustomMedia] 선곡 화면 커버 처리 실패: {e}");
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static bool TryDisplay(CoverManager manager, UnityEngine.UI.Image image, string path)
    {
        if (manager.WasCollected || image.WasCollected) return false;
        var sprite = CustomMedia.GetCover(path);
        if (sprite is null) return false;
        manager.Clear(image);
        image.sprite = sprite;
        var color = image.color;
        color.a = 1f;
        image.color = color;
        return true;
    }
}

[HarmonyPatch(typeof(PreviewSoundController), nameof(PreviewSoundController.Play))]
internal static class PreviewSoundController_Play_Patch
{
    private const string Hook = "PreviewSoundController.Play";

    private static void Prefix(string songId)
    {
        CustomSongs.Current = null; // 선곡 화면으로 돌아왔으므로 플레이 중 곡 해제
        if (HookGuard.IsDisabled(Hook)) return;
        try
        {
            var song = CustomSongs.ById(songId);
            song?.RefreshMedia(); // 곡 폴더에 커버·음원을 추가했으면 다시 확인
            CustomMedia.PreviewSong = song;
        }
        catch (Exception e) { HookGuard.Fail(Hook, e); }
    }
}

[HarmonyPatch(typeof(PreviewSoundController), nameof(PreviewSoundController.Stop))]
internal static class PreviewSoundController_Stop_Patch
{
    private static void Prefix()
    {
        CustomMedia.PreviewSong = null;
    }
}

/// <summary>
/// 미리듣기/인게임 BGM 교체. PreviewSoundController의 로더와 PatternPlayer.SetMainTrackToPlay는 실측상 패치가 발동하지 않고
/// SoundData 생성자는 IL2CPP 패치 백엔드 초기화에 실패해서, 모든 음원이 거치는 정적 SoundData.FromHEAudioClip에서 바꾼다.
/// 커스텀 곡 리소스 키는 AddressableKeyRedirect로 기반 곡 것을 로드하므로, 클립 이름에 기반 곡 ID가 들어 있으면
/// (미리듣기 "wits_biz", BGM "wits_biz_156bpm" 등) 해당 곡의 music.ogg 클립으로 바꾼다.
/// </summary>
[HarmonyPatch(typeof(SoundData), nameof(SoundData.FromHEAudioClip), typeof(HEAudioClip), typeof(bool), typeof(Il2CppSystem.Action))]
internal static class SoundData_FromHEAudioClip_Patch
{
    private const string Hook = "SoundData.FromHEAudioClip";
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> s_seen = new();
    private static int s_seenCount;

    /// <summary>
    /// 효과음을 포함한 모든 음원 생성에서 불린다. 커스텀 곡이 선택되지 않았으면 클립을 건드리지 않고,
    /// 클립 이름 읽기 등 Unity/게임 멤버 접근은 TryReplace로 격리한다 (HookGuard 설명 참고).
    /// </summary>
    private static void Prefix(ref HEAudioClip audioClip, ref Il2CppSystem.Action afterDispose)
    {
        var song = CustomSongs.Current?.Song ?? CustomMedia.PreviewSong;
        var baseId = CustomSongs.s_baseSongId;
        // 효과음마다 불리는 경로 → Unity Object의 == null(IL2CPP 호출) 대신 참조 비교
        if (song == null || baseId == null || audioClip is null || HookGuard.IsDisabled(Hook)) return;
        var path = song.MusicPath;
        if (path == null) return;
        try { TryReplace(ref audioClip, ref afterDispose, baseId, path); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e)) Core.Log.Error($"[CustomMedia] 음원 교체 실패: {e}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("SoundData.FromHEAudioClip")]
    private static void TryReplace(ref HEAudioClip audioClip, ref Il2CppSystem.Action afterDispose, string baseId, string path)
    {
        if (audioClip.WasCollected) return;
        var name = audioClip.name ?? "";
        if (Volatile.Read(ref s_seenCount) < 1024 && s_seen.TryAdd(name, 0))
        {
            Interlocked.Increment(ref s_seenCount);
            Core.Log.Msg($"[CustomMedia] 음원 로드 감지: '{name}'");
        }
        if (!name.Contains(baseId, StringComparison.Ordinal)) return;
        var customClip = CustomMedia.GetClip(path);
        if (customClip is null) return;
        audioClip = customClip;
        ModHealth.Mark("Music");

        // afterDispose 실행 중 예외를 경고 로그로 격리하는 try-catch 래퍼 (GC 수명 대책은 아님)
        if (afterDispose is not null && !afterDispose.WasCollected) afterDispose = UpdateResilience.WrapAction(afterDispose);

        Core.Log.Msg($"[CustomMedia] 음원 '{name}' -> {path} ({(CustomSongs.Current != null ? "인게임" : "미리듣기")})");
    }
}

[HarmonyPatch(typeof(BGAPlayer), nameof(BGAPlayer.SetClip))]
internal static class BGAPlayer_SetClip_Patch
{
    private const string Hook = "BGAPlayer.SetClip";

    private static void Postfix(BGAPlayer __instance, bool isLooping)
    {
        var path = CustomSongs.Current?.Song?.VideoPath;
        if (path == null || __instance is null || HookGuard.IsDisabled(Hook)) return;
        try { Apply(__instance, isLooping, path); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e)) Core.Log.Error($"[CustomMedia] BGA 처리 실패: {e}");
        }
    }

    private const string VideoPlayerHook = "BGAPlayer.GetVideoPlayerDirect";

    // _videoPlayer 등 게임 필드 접근 격리 (일반 곡의 BGA 설정도 이 훅을 지나간다)
    [MethodImpl(MethodImplOptions.NoInlining), Guarded("BGAPlayer.SetClip")]
    private static void Apply(BGAPlayer bga, bool isLooping, string path)
    {
        if (string.IsNullOrEmpty(path) || bga is null || bga.WasCollected) return;
        var player = GetVideoPlayer(bga);
        if (player is null || player.WasCollected) return;
        player.source = UnityEngine.Video.VideoSource.Url;
        CustomMedia.SetUrl(player, Path.GetFullPath(path));
        ModHealth.Mark("Video");
        player.isLooping = isLooping;
        player.Prepare();
        Core.Log.Msg($"[CustomMedia] BGA <- {path}");
    }

    private static UnityEngine.Video.VideoPlayer GetVideoPlayer(BGAPlayer bga)
    {
        if (!HookGuard.IsDisabled(VideoPlayerHook))
        {
            try { return GetVideoPlayerDirect(bga); }
            catch (Exception e) { HookGuard.Fail(VideoPlayerHook, e); }
        }
        return UpdateResilience.SafeGetFieldOrProperty<UnityEngine.Video.VideoPlayer>(bga, "videoPlayer");
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(VideoPlayerHook)]
    private static UnityEngine.Video.VideoPlayer GetVideoPlayerDirect(BGAPlayer bga) => bga._videoPlayer;
}
