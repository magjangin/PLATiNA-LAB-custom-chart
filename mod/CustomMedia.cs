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
        if (string.IsNullOrEmpty(path) || HookGuard.IsDisabled(CreateAudioClipHook)) return null;
        var stamp = CustomCharts.FileStamp(path);
        if (stamp.Length < 0) return null;
        var cachedClip = TryGetCachedClip(path, stamp);
        if (cachedClip is not null) return cachedClip;

        byte[] bytes;
        try { bytes = EncodingHelper.ReadAllBytesShared(path); }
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
        return clip is null ? null : StoreClip(path, stamp, clip);
    }

    private static HEAudioClip TryGetCachedClip(string path, (long Ticks, long Length) stamp)
    {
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
        return null;
    }

    private static HEAudioClip StoreClip(string path, (long Ticks, long Length) stamp, HEAudioClip clip)
    {
        string currentMusic = CustomSongs.Current?.Song?.MusicPath;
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
        if (bytes == null || bytes.Length == 0) return null;
        var raw = ScriptableObject.CreateInstance(Il2CppType.Of<HEAudioClip>());
        if (raw is null || raw.WasCollected) return null;
        var clip = raw.Cast<HEAudioClip>();
        if (clip is null || clip.WasCollected) return null;
        bool transferred = false;
        try
        {
            clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            // RIFF+WAVE 헤더면 wav, 아니면 ogg
            var format = bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WAVE"u8)
                ? AudioFormat.Wav : AudioFormat.Ogg;
            if (!SetClipData(clip, bytes, format)) return null;
            transferred = true;
            return clip;
        }
        finally
        {
            if (!transferred) DestroyClip(clip);
        }
    }

    private const string SetClipDataDirectHook = "CustomMedia.SetClipDataDirect";

    private static bool SetClipData(HEAudioClip clip, byte[] bytes, AudioFormat format)
    {
        if (clip is null || clip.WasCollected) return false;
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
                Core.Log.Msg($"[CustomMedia] 표준 LoadImage 바인딩 불가({e.GetType().Name}) → icall 경로로 전환합니다");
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
                Core.Log.Msg($"[CustomMedia] 표준 VideoPlayer.url 바인딩 불가({e.GetType().Name}) → icall 경로로 전환합니다");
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
        if (string.IsNullOrEmpty(path)) return null;
        long now = Environment.TickCount64;
        if (TryGetHotCover(path, now, out var hotSprite)) return hotSprite;

        var stamp = CustomCharts.FileStamp(path);
        if (stamp.Length < 0) return null;
        if (TryGetStampedCover(path, now, stamp, out var stampedSprite)) return stampedSprite;

        var bytes = TryReadCoverBytes(path, now);
        if (bytes == null) return null;
        var sprite = CreateCoverSprite(path, now, stamp, bytes, out int width, out int height);
        if (sprite is null) return null;

        var stored = StoreCover(path, now, stamp, sprite, out int cacheCount, out bool inserted);
        if (inserted)
            Core.Log.Msg($"[CustomMedia] 커버 로드: {path} ({width}x{height}) [캐시 {cacheCount}/{MaxCoverCache}]");
        return stored;
    }

    private static bool TryGetHotCover(string path, long now, out Sprite sprite)
    {
        lock (s_coverLock)
        {
            // 최근에 확인한 캐시는 stat 없이 돌려준다 (Unity == null 대신 참조 비교 + WasCollected)
            if (s_covers.TryGetValue(path, out var hot) && now - hot.CheckedAt < CoverStatIntervalMs && IsSpriteAlive(hot.Sprite))
            {
                TouchLru(s_coverLru, hot.Node);
                sprite = hot.Sprite;
                return true;
            }
            if (s_failedCovers.TryGetValue(path, out var failHot) && now - failHot.CheckedAt < CoverStatIntervalMs)
            {
                sprite = null;
                return true;
            }
        }
        sprite = null;
        return false;
    }

    private static bool TryGetStampedCover(string path, long now, (long Ticks, long Length) stamp, out Sprite sprite)
    {
        lock (s_coverLock)
        {
            if (s_covers.TryGetValue(path, out var cached) && cached.Stamp == stamp && IsSpriteAlive(cached.Sprite))
            {
                cached.CheckedAt = now;
                TouchLru(s_coverLru, cached.Node);
                sprite = cached.Sprite;
                return true;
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
                sprite = null;
                return true; // 수정되지 않은 실패 파일은 매 프레임 재시도하지 않는다
            }
        }
        sprite = null;
        return false;
    }

    private static byte[] TryReadCoverBytes(string path, long now)
    {
        try { return EncodingHelper.ReadAllBytesShared(path); }
        catch (Exception e)
        {
            // 59차: 읽기 실패(권한 없음·다른 프로그램이 잠금)는 실패 목록에 넣지 않아, 배너를 그릴 때마다 stat + 전체 읽기 + 경고가
            // 반복됐다. 스탬프를 ReadFailedStamp로 기록해 위의 1초 스로틀만 적용한다 (파일이 그대로여도 1초 뒤 다시 시도 → 잠금이 풀리면 복구).
            RecordCoverFailure(path, now, ReadFailedStamp, out bool first);
            if (first) Core.Log.Warning($"[CustomMedia] 커버 파일 읽기 실패 ({path}), 1초마다 다시 시도합니다: {e.Message}");
            return null;
        }
    }

    private static void RecordCoverFailure(string path, long now, (long Ticks, long Length) stamp, out bool first)
    {
        lock (s_coverLock)
        {
            first = !s_failedCovers.ContainsKey(path);
            if (s_failedCovers.Count >= MaxFailedCovers) s_failedCovers.Clear();
            s_failedCovers[path] = (now, stamp);
        }
    }

    private static Sprite CreateCoverSprite(string path, long now, (long Ticks, long Length) stamp, byte[] bytes, out int width, out int height)
    {
        width = height = 0;
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        bool transferred = false;
        try
        {
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (!LoadImage(tex, bytes))
            {
                RecordCoverFailure(path, now, stamp, out _);
                Core.Log.Warning($"[CustomMedia] 이미지 로드 실패: {path}");
                return null;
            }
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            if (sprite is null || sprite.WasCollected) return null;
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            width = tex.width;
            height = tex.height;
            transferred = true;
            return sprite;
        }
        finally
        {
            if (!transferred && tex is not null && !tex.WasCollected)
            {
                try { UnityEngine.Object.Destroy(tex); } catch { }
            }
        }
    }

    private static Sprite StoreCover(string path, long now, (long Ticks, long Length) stamp, Sprite sprite, out int cacheCount, out bool inserted)
    {
        lock (s_coverLock)
        {
            if (s_covers.TryGetValue(path, out var existing))
            {
                if (existing.Stamp == stamp && IsSpriteAlive(existing.Sprite))
                {
                    DestroySprite(sprite);
                    TouchLru(s_coverLru, existing.Node);
                    cacheCount = s_covers.Count;
                    inserted = false;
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
            inserted = true;
            return sprite;
        }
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
