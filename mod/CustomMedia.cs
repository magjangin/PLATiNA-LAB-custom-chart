using HarmonyLib;
using Il2CppHighendGames.HEAudio;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main.Catalog;
using Il2CppPlatinaLab.Main.Select.Preview.Controller;
using Il2CppPlatinaLab.Main.UI.InGame;
using UnityEngine;

namespace PLATiNALAB.Mod;

/// <summary>
/// hwa\ 곡 폴더의 파일을 게임 리소스 대신 쓰게 한다.
/// - 썸네일.png → CoverManager.GetCoverSprite
/// - music.ogg / music.wav → 미리듣기 + 인게임 BGM (둘 다 SoundData.FromHEAudioClip에서 교체)
/// - video.mp4  → BGAPlayer.SetClip 직후 VideoPlayer를 URL 모드로 전환
/// 게임 음원(.fmod.ogg)은 HEAudioClip(ScriptableObject)에 ogg/wav 바이트를 담은 것이고
/// SoundData.FromHEAudioClip(clip, isLooping, afterDispose)로 재생 객체를 만든다(HighendGames.HEAudio 인터롭 실측).
/// SoundData 생성자와 PatternPlayer.SetMainTrackToPlay 패치는 발동하지 않았다(AGENTS.md Dead Ends).
/// </summary>
internal static class CustomMedia
{
    private const int MaxClipCache = 8;
    private sealed class ClipEntry
    {
        public (long Ticks, long Length) Stamp;
        public HEAudioClip Clip;
        public LinkedListNode<string> Node;
    }
    private static readonly Dictionary<string, ClipEntry> s_clips = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<string> s_clipLru = new();
    private static readonly object s_clipLock = new();

    private const int MaxCoverCache = 24;
    private const int MaxFailedCovers = 128;
    /// <summary>
    /// 같은 커버의 파일 수정 시각(stat)을 다시 확인하는 최소 간격 (21차). GetCoverSprite는 선곡 화면에서 배너마다·갱신마다
    /// 불려, 커스텀 곡 커버는 호출마다 FileInfo 조회(디스크 메타데이터 조회)를 했다. 핫리로드는 1초 늦게 반영된다.
    /// </summary>
    private const long CoverStatIntervalMs = 1_000;
    /// <summary>읽기 자체가 실패한 커버의 스탬프 표시. 실제 파일 스탬프(Length ≥ 0)와 절대 같지 않아 1초 스로틀 뒤 항상 다시 시도한다.</summary>
    private static readonly (long Ticks, long Length) ReadFailedStamp = (0, -2);

    private sealed class CoverEntry
    {
        public long CheckedAt;
        public (long Ticks, long Length) Stamp;
        public Sprite Sprite;
        public LinkedListNode<string> Node;
    }
    private static readonly Dictionary<string, CoverEntry> s_covers = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<string> s_coverLru = new();
    private static readonly Dictionary<string, (long CheckedAt, (long Ticks, long Length) Stamp)> s_failedCovers = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object s_coverLock = new();

    private static volatile bool s_standardLoadImageBroken;
    private static volatile bool s_standardSetUrlBroken;

    private static (long Ticks, long Length) GetFileStamp(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            return fi.Exists ? (fi.LastWriteTimeUtc.Ticks, fi.Length) : (0, -1);
        }
        catch { return (0, -1); }
    }

    private static void TouchLru(LinkedList<string> lru, LinkedListNode<string> node)
    {
        if (node == null || node.List != lru) return;
        lru.Remove(node);
        lru.AddLast(node);
    }

    private static void RemoveLruNode(LinkedList<string> lru, LinkedListNode<string> node)
    {
        if (node != null && node.List == lru) lru.Remove(node);
    }

    private static void DestroyClip(HEAudioClip clip)
    {
        if (clip is null || clip.WasCollected) return;
        try { UnityEngine.Object.Destroy(clip); } catch { }
    }

    private static bool IsSpriteAlive(Sprite sprite) =>
        sprite is not null && !sprite.WasCollected && sprite.texture is not null && !sprite.texture.WasCollected;

    private static void DestroySprite(Sprite sprite)
    {
        if (sprite is null || sprite.WasCollected) return;
        try
        {
            if (sprite.texture is not null && !sprite.texture.WasCollected)
                UnityEngine.Object.Destroy(sprite.texture);
            UnityEngine.Object.Destroy(sprite);
        }
        catch { }
    }

    public static HEAudioClip GetClip(string path)
    {
        if (HookGuard.IsDisabled(CreateAudioClipHook)) return null;
        var stamp = GetFileStamp(path);
        if (stamp.Length < 0) return null;
        lock (s_clipLock)
        {
            if (s_clips.TryGetValue(path, out var cached) && cached.Stamp == stamp && cached.Clip is not null && !cached.Clip.WasCollected)
            {
                TouchLru(s_clipLru, cached.Node);
                return cached.Clip;
            }
            if (s_clips.Remove(path, out var stale))
            {
                RemoveLruNode(s_clipLru, stale.Node);
                DestroyClip(stale.Clip);
            }
        }

        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception e)
        {
            Core.Log.Warning($"[CustomMedia] 음원 파일 읽기 실패 ({path}): {e.Message}");
            return null;
        }
        HEAudioClip clip;
        try { clip = CreateAudioClip(bytes); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(CreateAudioClipHook, e))
                Core.Log.Error($"[CustomMedia] HEAudioClip 생성 실패: {e.Message}");
            return null;
        }
        if (clip is null) return null;

        string currentMusic = CustomSongs.Current?.Song.MusicPath;
        string previewMusic = PreviewSong?.MusicPath;
        lock (s_clipLock)
        {
            if (s_clips.TryGetValue(path, out var race) && race.Stamp == stamp && race.Clip is not null && !race.Clip.WasCollected)
            {
                DestroyClip(clip);
                TouchLru(s_clipLru, race.Node);
                return race.Clip;
            }
            if (s_clips.Remove(path, out var old))
            {
                RemoveLruNode(s_clipLru, old.Node);
                DestroyClip(old.Clip);
            }
            EvictClipsIfFull(currentMusic, previewMusic);
            var node = s_clipLru.AddLast(path);
            s_clips[path] = new ClipEntry { Stamp = stamp, Clip = clip, Node = node };
        }
        return clip;
    }

    private static void EvictClipsIfFull(string currentMusic, string previewMusic)
    {
        if (s_clips.Count < MaxClipCache) return;
        var node = s_clipLru.First;
        while (s_clips.Count >= MaxClipCache && node != null)
        {
            var next = node.Next;
            var candidate = node.Value;
            if (!string.Equals(candidate, currentMusic, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(candidate, previewMusic, StringComparison.OrdinalIgnoreCase))
            {
                s_clipLru.Remove(node);
                if (s_clips.Remove(candidate, out var evicted))
                    DestroyClip(evicted.Clip);
            }
            node = next;
        }
    }

    private const string CreateAudioClipHook = "CustomMedia.CreateAudioClip";

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CreateAudioClipHook)]
    private static HEAudioClip CreateAudioClip(byte[] bytes)
    {
        var clip = ScriptableObject.CreateInstance(Il2CppType.Of<HEAudioClip>()).Cast<HEAudioClip>();
        if (clip is null) return null;
        clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
        // RIFF+WAVE 헤더면 wav, 아니면 ogg
        var format = bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WAVE"u8)
            ? AudioFormat.Wav : AudioFormat.Ogg;
        if (!SetClipData(clip, bytes, format))
        {
            DestroyClip(clip);
            return null;
        }
        return clip;
    }

    private const string SetClipDataDirectHook = "CustomMedia.SetClipDataDirect";

    private static bool SetClipData(HEAudioClip clip, byte[] bytes, AudioFormat format)
    {
        var il2cppBytes = new Il2CppStructArray<byte>(bytes);
        if (!HookGuard.IsDisabled(SetClipDataDirectHook))
        {
            try
            {
                SetClipDataDirect(clip, il2cppBytes, format);
                return true;
            }
            catch (Exception e)
            {
                if (!HookGuard.Fail(SetClipDataDirectHook, e))
                    Core.Log.Warning($"[CustomMedia] HEAudioClip 직접 설정 실패, 리플렉션 폴백: {e.Message}");
            }
        }
        bool okBytes = UpdateResilience.SafeSetFieldOrProperty(clip, "bytes", il2cppBytes);
        bool okFormat = UpdateResilience.SafeSetFieldOrProperty(clip, "audioFormat", format);
        if (!okBytes || !okFormat)
        {
            Core.Log.Warning($"[CustomMedia] HEAudioClip 리플렉션 설정 불완전 (bytes={okBytes}, audioFormat={okFormat})");
            return false;
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(SetClipDataDirectHook)]
    private static void SetClipDataDirect(HEAudioClip clip, Il2CppStructArray<byte> bytes, AudioFormat format)
    {
        clip._bytes = bytes;
        clip._audioFormat = format;
    }

    /// <summary>
    /// 이미지 로드 이중 래퍼 (Double-Wrapper):
    /// 1차: Unity 공식 ImageConversion.LoadImage 시도 (MelonLoader/Unity 인터롭 정상화 시 동작)
    /// 2차: MissingMethodException(ReadOnlySpan 버그) 시 네이티브 icall(LoadImage_Injected) 직접 호출
    /// 첫 호출에서 ReadOnlySpan 누락을 감지하면 이후 호출은 예외 없이 바로 icall을 쓴다.
    /// </summary>
    private static bool LoadImage(Texture2D tex, byte[] bytes)
    {
        if (tex is null || tex.WasCollected || bytes == null || bytes.Length == 0) return false;

        // 1차: 표준 공식 API 시도 (ReadOnlySpan 누락이 확인된 뒤엔 건너뛴다)
        if (!s_standardLoadImageBroken)
        {
            try
            {
                if (LoadImageStandard(tex, bytes)) return true;
            }
            catch (Exception e) when (HookGuard.IsBindingFailure(e))
            {
                s_standardLoadImageBroken = true;
            }
            catch (Exception e)
            {
                Core.Log.Warning($"[CustomMedia] 표준 LoadImage 예외 발생, icall 폴백 시도: {e.Message}");
            }
        }

        // 2차: 네이티브 icall 직접 호출
        const string icallHook = "CustomMedia.LoadImageIcall";
        if (HookGuard.IsDisabled(icallHook)) return false;
        try
        {
            return LoadImageIcall(tex, bytes);
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(icallHook, e))
                Core.Log.Error($"[CustomMedia] LoadImage icall 폴백 실패: {e.Message}");
            return false;
        }
    }

    // 두 경로를 별도 메서드로 나눈다. 한 메서드에 두면 어느 한쪽 심볼이 사라질 때 JIT 단계에서 양쪽 다 실패한다.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool LoadImageStandard(Texture2D tex, byte[] bytes) => ImageConversion.LoadImage(tex, bytes);

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("CustomMedia.LoadImageIcall")]
    private static unsafe bool LoadImageIcall(Texture2D tex, byte[] bytes)
    {
        var texPtr = UnityEngine.Object.MarshalledUnityObject.MarshalNotNull(tex);
        fixed (byte* begin = bytes)
        {
            var span = new UnityEngine.Bindings.ManagedSpanWrapper(begin, bytes.Length);
            return ImageConversion.LoadImage_Injected(texPtr, ref span, false);
        }
    }

    /// <summary>
    /// VideoPlayer.url 설정 이중 래퍼:
    /// 1차: 표준 player.url 세터 시도
    /// 2차: ReadOnlySpan 버그로 실패 시 set_url_Injected icall 직접 호출
    /// </summary>
    public static void SetUrl(UnityEngine.Video.VideoPlayer player, string url)
    {
        if (player is null || player.WasCollected || string.IsNullOrEmpty(url)) return;

        // 1차: 표준 프로퍼티 시도
        if (!s_standardSetUrlBroken)
        {
            try
            {
                SetUrlStandard(player, url);
                return;
            }
            catch (Exception e) when (HookGuard.IsBindingFailure(e))
            {
                s_standardSetUrlBroken = true;
            }
            catch (Exception e)
            {
                Core.Log.Warning($"[CustomMedia] 표준 VideoPlayer.url 예외 발생, icall 폴백 시도: {e.Message}");
            }
        }

        // 2차: 네이티브 icall 직접 호출
        const string icallHook = "CustomMedia.SetUrlIcall";
        if (HookGuard.IsDisabled(icallHook)) return;
        try
        {
            SetUrlIcall(player, url);
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(icallHook, e))
                Core.Log.Error($"[CustomMedia] VideoPlayer.url icall 폴백 실패: {e.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SetUrlStandard(UnityEngine.Video.VideoPlayer player, string url) => player.url = url;

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("CustomMedia.SetUrlIcall")]
    private static unsafe void SetUrlIcall(UnityEngine.Video.VideoPlayer player, string url)
    {
        var self = UnityEngine.Object.MarshalledUnityObject.MarshalNotNull(player);
        fixed (char* begin = url)
        {
            var span = new UnityEngine.Bindings.ManagedSpanWrapper(begin, url.Length);
            UnityEngine.Video.VideoPlayer.set_url_Injected(self, ref span);
        }
    }

    /// <summary>미리듣기 중인 커스텀 곡 (PreviewSoundController.Play에서 설정). 오디오 스레드에서도 읽는다.</summary>
    public static volatile CustomSong PreviewSong;

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("CoverManager.GetCoverSprite")]
    public static Sprite GetCover(string path)
    {
        long now = Environment.TickCount64;
        lock (s_coverLock)
        {
            // 최근에 확인한 캐시는 stat 없이 돌려준다 (Unity == null 대신 참조 비교 + WasCollected)
            if (s_covers.TryGetValue(path, out var hot) && now - hot.CheckedAt < CoverStatIntervalMs && IsSpriteAlive(hot.Sprite))
            {
                TouchLru(s_coverLru, hot.Node);
                return hot.Sprite;
            }
            if (s_failedCovers.TryGetValue(path, out var failHot) && now - failHot.CheckedAt < CoverStatIntervalMs)
                return null;
        }
        var stamp = GetFileStamp(path);
        if (stamp.Length < 0) return null;
        lock (s_coverLock)
        {
            if (s_covers.TryGetValue(path, out var cached) && cached.Stamp == stamp && IsSpriteAlive(cached.Sprite))
            {
                cached.CheckedAt = now;
                TouchLru(s_coverLru, cached.Node);
                return cached.Sprite;
            }
            // 캐시에 있던 스프라이트가 수집됐거나 파일이 수정됐으면 항목을 지운다.
            if (s_covers.Remove(path, out var stale))
            {
                RemoveLruNode(s_coverLru, stale.Node);
                DestroySprite(stale.Sprite);
            }
            if (s_failedCovers.TryGetValue(path, out var failed) && failed.Stamp == stamp)
            {
                s_failedCovers[path] = (now, stamp);
                return null; // 수정되지 않은 실패 파일은 매 프레임 재시도하지 않는다
            }
        }

        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception e)
        {
            // 59차: 읽기 실패(권한 없음·다른 프로그램이 잠금)는 실패 목록에 넣지 않아, 배너를 그릴 때마다 stat + 전체 읽기 + 경고가
            // 반복됐다. 스탬프를 ReadFailedStamp로 기록해 위의 1초 스로틀만 적용한다 (파일이 그대로여도 1초 뒤 다시 시도 → 잠금이 풀리면 복구).
            bool first;
            lock (s_coverLock)
            {
                first = !s_failedCovers.ContainsKey(path);
                if (s_failedCovers.Count >= MaxFailedCovers) s_failedCovers.Clear();
                s_failedCovers[path] = (now, ReadFailedStamp);
            }
            if (first) Core.Log.Warning($"[CustomMedia] 커버 파일 읽기 실패 ({path}), 1초마다 다시 시도합니다: {e.Message}");
            return null;
        }
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
        if (!LoadImage(tex, bytes))
        {
            lock (s_coverLock)
            {
                if (s_failedCovers.Count >= MaxFailedCovers) s_failedCovers.Clear();
                s_failedCovers[path] = (now, stamp);
            }
            Core.Log.Warning($"[CustomMedia] 이미지 로드 실패: {path}");
            UnityEngine.Object.Destroy(tex);
            return null;
        }
        Sprite sprite;
        try
        {
            sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }
        catch
        {
            UnityEngine.Object.Destroy(tex);
            throw;
        }
        int cacheCount;
        lock (s_coverLock)
        {
            if (s_covers.TryGetValue(path, out var existing))
            {
                if (existing.Stamp == stamp && IsSpriteAlive(existing.Sprite))
                {
                    DestroySprite(sprite);
                    TouchLru(s_coverLru, existing.Node);
                    return existing.Sprite;
                }
                RemoveLruNode(s_coverLru, existing.Node);
                DestroySprite(existing.Sprite);
            }
            EvictCoversIfFull();
            var node = s_coverLru.AddLast(path);
            s_covers[path] = new CoverEntry { CheckedAt = now, Stamp = stamp, Sprite = sprite, Node = node };
            s_failedCovers.Remove(path);
            cacheCount = s_covers.Count;
        }
        Core.Log.Msg($"[CustomMedia] 커버 로드: {path} ({tex.width}x{tex.height}) [캐시 {cacheCount}/{MaxCoverCache}]");
        return sprite;
    }

    private static void EvictCoversIfFull()
    {
        while (s_covers.Count >= MaxCoverCache && s_coverLru.First != null)
        {
            var oldest = s_coverLru.First.Value;
            s_coverLru.RemoveFirst();
            if (s_covers.Remove(oldest, out var oldEntry))
                DestroySprite(oldEntry.Sprite);
        }
    }
}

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
        if (afterDispose is not null) afterDispose = UpdateResilience.WrapAction(afterDispose);

        Core.Log.Msg($"[CustomMedia] 음원 '{name}' -> {path} ({(CustomSongs.Current != null ? "인게임" : "미리듣기")})");
    }
}

[HarmonyPatch(typeof(BGAPlayer), nameof(BGAPlayer.SetClip))]
internal static class BGAPlayer_SetClip_Patch
{
    private const string Hook = "BGAPlayer.SetClip";

    private static void Postfix(BGAPlayer __instance, bool isLooping)
    {
        var path = CustomSongs.Current?.Song.VideoPath;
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
        if (bga is null || bga.WasCollected) return;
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
