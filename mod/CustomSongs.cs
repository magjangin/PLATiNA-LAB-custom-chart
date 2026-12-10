using System.Text.Json.Nodes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main.Catalog;
using Il2CppPlatinaLab.Main.Catalog.Scheme.Song;
using MelonLoader.Utils;

namespace PLATiNALAB.Mod;

/// <summary>
/// hwa\ 폴더의 곡 폴더 하나 = 커스텀 곡 하나.
/// info.txt(메타), chart_{난이도}.json 또는 chart.json(PPP 차트), music.ogg/music.wav(미리듣기+BGM), video.mp4(BGA), 썸네일.png(커버).
/// </summary>
internal sealed class CustomSong
{
    public string Id;
    public int Number;
    public string Folder;
    public string Title;
    public string Artist = "Unknown";
    public string Bpm;
    public string Patterner = "hwa";
    /// <summary>BMS 레인 1~4에 대응하는 채널 (info.txt `lanes = 16,11,12,13`). 비면 BmsConverter 기본 순서.</summary>
    public readonly List<string> Lanes = new();
    public readonly List<CustomChart> Charts = new();

    private static readonly char[] KeyValueSeparators = { ':', '=', '：', '＝' };
    private static readonly char[] ListSeparators = { ',', '，', '、' };
    // WAV도 재생·길이 읽기를 지원하므로(CustomMedia.CreateAudioClip·MediaDuration.Audio가 RIFF 헤더로 판별) 같은 이름의 .wav도 찾는다.
    // 예전에는 .ogg만 찾아서 music.wav는 무시되고 기반 곡 음원이 나왔다. 같은 이름이면 .ogg가 우선.
    private static readonly string[] MusicNames =
    {
        "music.ogg", "audio.ogg", "song.ogg", "bgm.ogg", "音乐.ogg", "音频.ogg",
        "music.wav", "audio.wav", "song.wav", "bgm.wav", "音乐.wav", "音频.wav",
    };
    private static readonly string[] VideoNames = { "video.mp4", "bga.mp4", "bg.mp4", "视频.mp4", "背景.mp4" };
    private static readonly string[] ThumbnailNames =
    {
        "썸네일.png", "thumbnail.png", "cover.png", "jacket.png",
        "封面.png", "曲绘.png", "封面.jpg", "曲绘.jpg",
        "썸네일.jpg", "thumbnail.jpg", "cover.jpg", "jacket.jpg",
    };

    // 커버(CoverManager.GetCoverSprite)·음원(SoundData.FromHEAudioClip)·BMS 탐색 훅은 호출이 잦아서,
    // 매번 디스크 조회를 반복하면 선곡·플레이 로딩에 디스크 I/O가 몰린다.
    // 확인 결과를 잠깐 기억하고, 곡 시작·미리듣기 때 RefreshMedia로 다시 확인한다 (파일을 추가·교체해도 반영됨).
    private readonly MediaSlot _music, _video, _thumbnail;

    public CustomSong()
    {
        _music = new MediaSlot(() => FirstExisting(MusicNames));
        _video = new MediaSlot(() => FirstExisting(VideoNames));
        _thumbnail = new MediaSlot(() => FirstExisting(ThumbnailNames));
    }

    public string MusicPath => _music.Get();
    public string VideoPath => _video.Get();
    public string ThumbnailPath => _thumbnail.Get();

    public void RefreshMedia()
    {
        _music.Invalidate();
        _video.Invalidate();
        _thumbnail.Invalidate();
        foreach (var c in Charts) c.InvalidateMedia();
    }

    public string FirstExisting(params string[] names)
    {
        foreach (var n in names)
        {
            var p = Path.Combine(Folder, n);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>
    /// info.txt: 한 줄에 "키 : 값" 또는 "키 = 값". 사용자 실제 형식 예:
    ///   곡 제목 : どりーむもーど / 아티스트 : 화영왕 / 난이도 : easy, normal, hard / easy = 8
    /// </summary>
    public static CustomSong Load(string folder, int number)
    {
        var song = new CustomSong
        {
            Id = $"{CustomSongs.IdPrefix}{number:D3}",
            Number = number,
            Folder = folder,
            Title = Path.GetFileName(folder),
        };
        var difficulties = new List<string>();
        var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        bool hasTitle = false, hasArtist = false;

        var info = Path.Combine(folder, "info.txt");
        if (File.Exists(info))
        {
            foreach (var raw in EncodingHelper.ReadAllLinesSafe(info))
            {
                var line = raw.Trim();
                if (line.Length > 0 && line[0] == '\uFEFF') line = line.TrimStart('\uFEFF').TrimStart();
                int sep = line.IndexOfAny(KeyValueSeparators);
                if (line.StartsWith("#", StringComparison.Ordinal) || sep <= 0) continue;
                var key = TextSanitizer.NormalizeKey(line[..sep]);
                var value = line[(sep + 1)..].Trim();
                switch (key)
                {
                    case "곡제목": case "제목": case "title":
                    case "歌名": case "曲名": case "标题":
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            var sanitized = TextSanitizer.Sanitize(value);
                            if (!string.IsNullOrWhiteSpace(sanitized)) { song.Title = sanitized; hasTitle = true; }
                        }
                        break;
                    case "아티스트": case "artist":
                    case "曲师": case "作曲": case "艺术家": case "作者":
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            var sanitized = TextSanitizer.Sanitize(value);
                            if (!string.IsNullOrWhiteSpace(sanitized)) { song.Artist = sanitized; hasArtist = true; }
                        }
                        break;
                    case "bpm":
                        if (!string.IsNullOrWhiteSpace(value)) song.Bpm = value;
                        break;
                    case "패턴제작자": case "채보": case "patterner":
                    case "谱师": case "谱面": case "谱面制作者": case "作谱":
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            var sanitized = TextSanitizer.Sanitize(value);
                            if (!string.IsNullOrWhiteSpace(sanitized)) song.Patterner = sanitized;
                        }
                        break;
                    case "레인": case "lanes":
                    case "轨道": case "键位": case "按键":
                        song.Lanes.Clear();
                        foreach (var rawLane in value.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        {
                            var lane = rawLane.ToUpperInvariant();
                            if (lane.Length == 2 && !song.Lanes.Contains(lane))
                                song.Lanes.Add(lane);
                        }
                        break;
                    case "난이도": case "difficulty": case "difficulties":
                    case "难度":
                        foreach (var rawDiff in value.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                            difficulties.Add(NormalizeDifficulty(rawDiff));
                        break;
                    default:
                        var normKey = NormalizeDifficulty(key);
                        if (BmsConverter.TryPlayLevel(value, out var lv)) levels[normKey] = lv;
                        break;
                }
            }
        }

        if (difficulties.Count == 0) difficulties.Add("easy");
        else if (difficulties.Count > 1)
        {
            var seenDiffs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var uniqueDiffs = new List<string>(difficulties.Count);
            foreach (var d in difficulties)
            {
                if (seenDiffs.Add(d)) uniqueDiffs.Add(d);
                else Core.Log.Warning($"[CustomSongs] {song.Id} info.txt에 중복된 난이도 '{d}'가 있어 하나만 사용합니다.");
            }
            difficulties = uniqueDiffs;
        }

        // info.txt에 없는 메타(#TITLE, #ARTIST, #BPM, #PLAYLEVEL)는 같은 폴더 BMS 헤더에서 한 번에 채운다.
        var firstBms = BmsConverter.FindFor(folder, difficulties[0]);
        BmsConverter.BmsChart firstHeader = null;
        if (firstBms != null && (!hasTitle || !hasArtist || string.IsNullOrWhiteSpace(song.Bpm) || (!levels.ContainsKey(difficulties[0]) && !levels.ContainsKey("level"))))
        {
            firstHeader = TryParseHeader(firstBms);
            if (firstHeader != null)
            {
                if (!hasTitle && !string.IsNullOrWhiteSpace(firstHeader.Title)) song.Title = firstHeader.Title;
                if (!hasArtist && !string.IsNullOrWhiteSpace(firstHeader.Artist)) song.Artist = firstHeader.Artist;
                if (string.IsNullOrWhiteSpace(song.Bpm) && firstHeader.Bpm > 0)
                    song.Bpm = firstHeader.Bpm.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        // PatternIndex = 990000 + 곡번호*10 + i 이므로 곡당 10개까지. 예전에는 11번째부터 경고 없이 사라졌다 (47차)
        if (difficulties.Count > 10)
            Core.Log.Warning($"[CustomSongs] {song.Id} info.txt 난이도 {difficulties.Count}개 중 앞 10개만 사용합니다 (곡당 최대 10개): 제외 {string.Join(", ", difficulties.Skip(10))}");
        for (int i = 0; i < difficulties.Count && i < 10; i++)
        {
            var d = difficulties[i];
            int lv;
            if (levels.TryGetValue(d, out var explicitLv))
                lv = explicitLv;
            else if (levels.TryGetValue("level", out var defaultLv))
                lv = defaultLv;
            else
            {
                var bmsPath = BmsConverter.FindFor(folder, d);
                var hdr = bmsPath == null ? null :
                    string.Equals(bmsPath, firstBms, StringComparison.OrdinalIgnoreCase) && firstHeader != null ? firstHeader :
                    TryParseHeader(bmsPath);
                lv = hdr != null && hdr.PlayLevel > 0 ? hdr.PlayLevel : 1;
            }
            song.Charts.Add(new CustomChart
            {
                Song = song,
                Difficulty = d,
                Level = lv,
                PatternIndex = CustomSongs.PatternIndexBase + number * 10 + i,
            });
        }
        return song;
    }

    private static BmsConverter.BmsChart TryParseHeader(string path)
    {
        try { return BmsConverter.ParseHeader(path); }
        catch (Exception e)
        {
            Core.Log.Warning($"[CustomSongs] BMS 헤더 읽기 실패 ({Path.GetFileName(path)}): {e.Message}");
            return null;
        }
    }

    public static string NormalizeDifficulty(string d) => BmsConverter.NormalizeDifficulty(d);
}

internal sealed class MediaSlot
{
    private const long TtlMs = 5000;
    // record는 Nullable 특성을 요구해 이 프로젝트에서 CS0656이 난다 (AGENTS.md Dead End) → 일반 클래스
    private sealed class Resolved
    {
        public readonly string Path;
        public readonly long At;
        public Resolved(string path, long at) { Path = path; At = at; }
    }
    private readonly Func<string> _resolver;
    private volatile Resolved _resolved; // 여러 스레드(로딩·게임 루프)에서 읽으므로 경로와 시각을 한 객체로 바꿔 끼운다

    public MediaSlot(Func<string> resolver) => _resolver = resolver;

    public string Get()
    {
        long now = Environment.TickCount64;
        var r = _resolved;
        if (r != null && now - r.At < TtlMs) return r.Path;
        var path = _resolver();
        _resolved = new Resolved(path, now);
        return path;
    }

    public void Invalidate() => _resolved = null;
}

/// <summary>커스텀 곡의 난이도 하나 = 게임 패턴 하나.</summary>
internal sealed class CustomChart
{
    public CustomSong Song;
    /// <summary>info.txt에 적힌 난이도 이름 (차트 파일명에 사용)</summary>
    public string Difficulty;
    /// <summary>게임 _difficultyTypeInfos에 실제로 있는 난이도 키 (Inject에서 결정)</summary>
    public string GameDifficulty;
    public int Level;
    public int PatternIndex;
    public PatternInfo Pattern;
    private MediaSlot _bms;

    /// <summary>곡 폴더에 BMS가 있으면 이걸 변환해서 쓴다 (JSON보다 우선). 파일명에 난이도가 들어간 BMS → 없으면 첫 BMS. 5초 캐시 + RefreshMedia로 갱신.</summary>
    public string BmsPath => (_bms ?? InitBmsSlot()).Get();

    private MediaSlot InitBmsSlot()
    {
        Interlocked.CompareExchange(ref _bms, new MediaSlot(() => BmsConverter.FindFor(Song.Folder, Difficulty)), null);
        return _bms;
    }
    public void InvalidateMedia() => _bms?.Invalidate();
    /// <summary>BMS가 없을 때: chart_{난이도}.json 우선, 없으면 chart.json. 둘 다 없으면 chart_{난이도}.json으로 템플릿을 만든다.</summary>
    public string ChartPath => Song.FirstExisting($"chart_{Difficulty}.json", "chart.json") ?? Path.Combine(Song.Folder, $"chart_{Difficulty}.json");
    public string Key => $"{Song.Id}_{Difficulty}";
}

/// <summary>
/// 선곡 화면에 "custom" 카테고리를 추가하고, hwa\ 폴더의 곡들을 기존 곡을 복제해 넣는다.
/// - 곡 데이터(SongInfo/PatternInfo/SongMetaDataInfo)는 기반 패턴(BasePatternKey)의 것을 복제.
/// - 패턴 FilePath는 기반 곡 그대로 둬서 Addressables 차트 로드가 성공하게 하고,
///   실제 차트는 CustomCharts의 Parse 후킹에서 곡 폴더의 chart.json으로 교체된다.
/// - PatternIndex는 존재하지 않는 값(990001~)을 써서 서버 기록/랭킹에 원곡 이름으로 점수가 올라가지 않게 한다.
/// </summary>
internal static class CustomSongs
{
    public const string CategoryTag = "custom";
    public const string IdPrefix = "hwa_";
    public const int PatternIndexBase = 990000;
    public const string BasePatternKey = "FourLines_Easy";

    public static readonly string RootDir = Path.Combine(MelonEnvironment.GameRootDirectory, "hwa");
    public static readonly List<CustomSong> All = new();

    /// <summary>지금 플레이 중인 커스텀 패턴 (RequestGameStart에서 설정, 일반 곡이면 null). 메인·입력·오디오 스레드가 함께 읽는다.</summary>
    public static volatile CustomChart Current;

    /// <summary>
    /// 가장 최근 RequestGameStart의 곡 (일반 곡이면 null). Current와 달리 플레이 종료 정리(PlayDirector.Exit·선곡 복귀)에서
    /// 지우지 않는다. SendGameEnd가 패턴 번호를 못 읽을 때 "방금 플레이한 곡이 커스텀이었는지"를 정리 순서와 무관하게 판정하는 데 쓴다.
    /// </summary>
    public static volatile CustomChart LastStarted;

    /// <summary>기반 패턴의 리소스 파일명. 커스텀 패턴도 이 리소스를 로드해야 Parse 후킹까지 도달한다.</summary>
    internal static volatile string s_baseFileName;
    /// <summary>
    /// 기반 곡 SongInfo. PlayDirector.LoadGame은 차트 등 리소스 주소를 SongInfo.Id로 만든다
    /// (실측: Concat(prefix, SongInfo.Id, sep, GetPatternFileName()) → Addressables.LoadAssetAsync).
    /// 그래서 Addressables 키의 커스텀 ID를 이 곡 ID로 치환한다 (AddressableKeyRedirect).
    /// </summary>
    internal static SongInfo s_baseSong;
    /// <summary>s_baseSong.Id를 관리 문자열로 한 번만 받아 둔다 (Locate·음원 훅에서 매번 IL2CPP 문자열을 변환하지 않도록).</summary>
    internal static volatile string s_baseSongId;

    /// <summary>커스텀 곡이 게임 데이터에 들어갔는지. 그 전에는 커스텀 SongInfo가 없으므로 SongInfo 훅이 Id를 읽지 않고 넘어간다.</summary>
    public static volatile bool Injected;

    // 곡 ID·패턴 번호·차트 키 → 곡/차트 사전. 선곡·판정 훅이 일반 곡마다 조회하므로 목록 순회 대신 사전을 쓴다.
    // Scan에서 새 사전을 만들어 통째로 바꿔 끼운다 (다른 스레드는 읽기만 함).
    private static Dictionary<string, CustomSong> s_byId = new();
    private static Dictionary<int, CustomChart> s_byPatternIndex = new();
    private static Dictionary<string, CustomChart> s_byKey = new();
    private static CustomSong[] s_songsByIdLengthDesc = Array.Empty<CustomSong>();

    public static bool HasSongs => s_byId.Count > 0;

    /// <summary>
    /// 등록된 커스텀 곡 ID인지. 접두사(hwa_)만 보면 공식 곡 ID가 우연히 hwa_로 시작할 때 커스텀으로 오인해
    /// 잠금·보유 판정이 바뀌므로, 실제로 Scan에 등록된 ID인지까지 확인한다.
    /// </summary>
    public static bool IsCustomId(string songId) =>
        songId != null && songId.StartsWith(IdPrefix, StringComparison.Ordinal) && s_byId.ContainsKey(songId);
    public static CustomSong ById(string songId) => songId != null && s_byId.TryGetValue(songId, out var s) ? s : null;

    /// <summary>
    /// 문자열(리소스 키 등)에 든 커스텀 곡 ID. 가장 긴 ID를 고른다 — 곡이 1000개를 넘으면
    /// "hwa_1000"이 "hwa_100"도 포함하므로 처음 맞는 것을 쓰면 다른 곡으로 치환된다.
    /// Scan()에서 ID 길이 내림차순 배열을 미리 만들어 두므로 첫 매치에서 바로 반환한다.
    /// </summary>
    public static CustomSong FindIdIn(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        int idx = text.IndexOf(IdPrefix, StringComparison.Ordinal);
        if (idx < 0) return null;
        foreach (var s in s_songsByIdLengthDesc)
            if (s.Id != null && text.IndexOf(s.Id, idx, StringComparison.Ordinal) >= 0)
                return s;
        return null;
    }
    public static CustomChart ByPatternIndex(int index) => s_byPatternIndex.TryGetValue(index, out var c) ? c : null;

    public static CustomChart ByKey(string key) => key != null && s_byKey.TryGetValue(key, out var c) ? c : null;

    // 인터롭 게터(PatternIndex, Id)는 il2cpp_runtime_invoke를 거치고 Id는 관리 문자열까지 만든다.
    // 모든 곡·패턴에서 도는 판정 훅은 백킹 필드를 직접 읽고, 처음 32건은 게터 결과와 맞춰 본다 (NativeField 설명 참고).
    internal const string PatternIndexHook = "PatternInfo.PatternIndex";
    private static readonly NativeField s_patternIndexField = new("PatternInfo.PatternIndex", "<PatternIndex>k__BackingField");
    private static readonly NativeField s_songIdField = new("SongInfo.Id", "<Id>k__BackingField");

    /// <summary>PatternInfo.PatternIndex를 직접 읽는 격리 래퍼 (사전 점검 실패 시 즉시 단락해 매 호출 예외 반복 차단).</summary>
    public static CustomChart Of(PatternInfo info)
    {
        if (info is null || s_byPatternIndex.Count == 0 || HookGuard.IsDisabled(PatternIndexHook)) return null;
        try { return OfDirect(info); }
        catch (Exception e)
        {
            HookGuard.Fail(PatternIndexHook, e, required: true);
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(PatternIndexHook, required: true)]
    private static CustomChart OfDirect(PatternInfo info)
    {
        if (info is null || info.WasCollected) return null;
        // SongInfo·PatternInfo는 게임 record라 `== null`이 인터롭에서 op_Equality(il2cpp_runtime_invoke)가 된다 → `is null` (하네스 [Body] 검사)
        if (s_patternIndexField.TryReadInt32(info.Pointer, out int native))
        {
            if (!s_patternIndexField.NeedsSelfCheck) return ByPatternIndex(native);
            int managed = info.PatternIndex;
            s_patternIndexField.ReportCheck(native == managed, $"{native} != {managed}");
            return ByPatternIndex(managed);
        }
        return ByPatternIndex(info.PatternIndex);
    }

    public static bool IsCustom(PatternInfo info) => Of(info) != null;

    private const string SongIdHook = "SongInfo.Id";

    /// <summary>
    /// SongInfo 판정 훅(IsHiddenFromDefaultList/IsNewSongMarkTarget)용.
    /// 주입 전에는 Id를 읽지 않고, 주입 후에는 Id 백킹 필드의 IL2CPP 문자열에서 접두사(hwa_)를 직접 확인한다.
    /// </summary>
    public static bool IsCustomSong(SongInfo song) =>
        Injected && s_byId.Count > 0 && TryReadCustomOrId(song, resolveIfNotCustom: false, out _);

    /// <summary>
    /// 커스텀 곡 여부 판정과 공식 곡 ID 읽기를 네이티브 필드 1회 조회로 함께 처리한다 (선곡 스크롤 핫패스).
    /// 커스텀 곡이면 true, 공식 곡이면 false와 함께 캐시된 songId를 돌려준다.
    /// </summary>
    public static bool TryCheckCustomOrReadId(SongInfo song, out string songId) =>
        TryReadCustomOrId(song, resolveIfNotCustom: true, out songId);

    private static bool TryReadCustomOrId(SongInfo song, bool resolveIfNotCustom, out string songId)
    {
        songId = null;
        if (song is null || song.WasCollected || HookGuard.IsDisabled(SongIdHook)) return false;
        bool checkCustom = Injected && s_byId.Count > 0;
        try
        {
            if (s_songIdField.TryReadPointer(song.Pointer, out var idPtr))
            {
                if (!s_songIdField.NeedsSelfCheck)
                {
                    if (checkCustom && NativeStrings.StartsWith(idPtr, IdPrefix))
                    {
                        var id = ResolveSongIdFromPtr(idPtr);
                        if (IsCustomId(id)) return true;
                        songId = id;
                        return false;
                    }
                    if (resolveIfNotCustom) songId = ResolveSongIdFromPtr(idPtr);
                    return false;
                }
                // 접두사 판정만 비교하면 일반 곡(모두 false)으로는 잘못된 오프셋을 못 잡는다 → 문자열 전체를 비교
                var managed = ReadSongId(song);
                s_songIdField.ReportCheck(NativeStrings.EqualsManaged(idPtr, managed), $"'{managed}'");
                if (checkCustom && IsCustomId(managed)) return true;
                songId = managed;
                return false;
            }
            var fallback = ReadSongId(song);
            if (checkCustom && IsCustomId(fallback)) return true;
            songId = fallback;
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(SongIdHook, e, required: true);
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("SongInfo.Id", required: true)]
    private static string ReadSongId(SongInfo song) => song.Id;

    /// <summary>EncryptedBool 암시 변환을 훅 본문 밖으로 뺀다 (변환 연산자가 바뀌어도 훅 본문 JIT가 실패하지 않게).</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded("EncryptedBool")]
    internal static Il2CppPlatinaLab.Common.EncryptedPrimitives.EncryptedBool EncryptedFalse() => false;

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("EncryptedBool")]
    internal static Il2CppPlatinaLab.Common.EncryptedPrimitives.EncryptedBool EncryptedOf(bool value) => value;

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("EncryptedBool")]
    internal static bool DecodeEncrypted(Il2CppPlatinaLab.Common.EncryptedPrimitives.EncryptedBool value) => value;

    // 판정 게터는 곡마다 여러 번(로딩 스레드 포함) 불린다 → lock 없이 읽는 ConcurrentDictionary (21차, 예전엔 조회마다 lock 2회)
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<IntPtr, string> s_idByNativeString = new();

    private static string ResolveSongIdFromPtr(IntPtr idPtr)
    {
        if (idPtr == IntPtr.Zero) return null;
        if (s_idByNativeString.TryGetValue(idPtr, out var cached) && NativeStrings.EqualsManaged(idPtr, cached)) return cached;
        var id = Il2CppInterop.Runtime.IL2CPP.Il2CppStringToManaged(idPtr);
        if (id == null) return null;
        if (s_idByNativeString.Count >= 8192) s_idByNativeString.Clear(); // 카탈로그 재생성이 반복돼도 무한히 자라지 않게
        s_idByNativeString[idPtr] = id;
        return id;
    }

    public static void Scan()
    {
        Directory.CreateDirectory(RootDir);
        // '.'으로 시작하는 폴더(.git, 동기화 도구의 숨김 폴더 등)는 곡이 아니다 → 건너뛴다 (47차: 예전에는 빈 곡으로 등록돼 번호를 차지했다)
        var rawDirs = Directory.GetDirectories(RootDir);
        var folders = new List<string>(rawDirs.Length);
        for (int i = 0; i < rawDirs.Length; i++)
        {
            var dir = rawDirs[i];
            if (!Path.GetFileName(dir).StartsWith(".", StringComparison.Ordinal))
                folders.Add(dir);
        }
        folders.Sort(StringComparer.OrdinalIgnoreCase);
        if (folders.Count == 0)
        {
            var sample = Path.Combine(RootDir, "sample");
            Directory.CreateDirectory(sample);
            File.WriteAllText(Path.Combine(sample, "info.txt"),
                "# 커스텀 곡 정보 (key=value)\ntitle=Sample Song\nartist=hwa\nbpm=120\nlevel=1\npatterner=hwa\n");
            folders.Add(sample);
        }
        All.Clear();
        // 곡 번호(= 곡 ID·패턴 번호)를 UserData\PLATiNALAB\song_ids.json에 폴더명 기준으로 영속화해,
        // 새 폴더를 추가하거나 앞의 폴더를 지워도 기존 곡의 hwa_NNN·PatternIndex가 밀리지 않게 한다.
        var idMap = LoadSongIdMap(out bool idMapUnreadable);
        var usedNumbers = new HashSet<int>();
        var reservedNumbers = new HashSet<int>(idMap.Values);
        int nextNumber = 1;
        foreach (var v in idMap.Values)
            if (v >= nextNumber) nextNumber = v + 1;
        bool mapDirty = false;
        foreach (var folder in folders)
        {
            var name = Path.GetFileName(folder);
            if (!idMap.TryGetValue(name, out var number) || !usedNumbers.Add(number))
            {
                number = FindAvailableSongNumber(usedNumbers, reservedNumbers, ref nextNumber);
                usedNumbers.Add(number);
                reservedNumbers.Add(number);
                idMap[name] = number;
                mapDirty = true;
            }
            try { All.Add(CustomSong.Load(folder, number)); }
            catch (Exception e) { Core.Log.Error($"[CustomSongs] 곡 폴더 '{name}' 읽기 실패, 이 곡만 건너뜁니다: {e.Message}"); }
        }
        // 62차: song_ids.json이 잠겨 못 읽었으면 임시 번호로만 쓰고 저장하지 않는다 (덮어쓰면 기존 곡 번호가 전부 바뀐다)
        if (mapDirty && idMapUnreadable)
            Core.Log.Warning("[CustomSongs] song_ids.json을 읽지 못해(잠김) 이번 실행은 임시 곡 번호를 쓰고 파일은 그대로 둡니다. 게임을 다시 시작하세요.");
        else if (mapDirty) SaveSongIdMap(idMap);
        var byId = new Dictionary<string, CustomSong>(StringComparer.Ordinal);
        var byIndex = new Dictionary<int, CustomChart>();
        var byKey = new Dictionary<string, CustomChart>(StringComparer.Ordinal);
        foreach (var s in All)
        {
            byId[s.Id] = s;
            foreach (var c in s.Charts)
            {
                byIndex[c.PatternIndex] = c;
                byKey[c.Key] = c;
            }
        }
        s_byId = byId;
        s_byPatternIndex = byIndex;
        s_byKey = byKey;
        s_songsByIdLengthDesc = All.ToArray();
        Array.Sort(s_songsByIdLengthDesc, static (a, b) => (b.Id?.Length ?? 0).CompareTo(a.Id?.Length ?? 0));
        var chartsSb = new System.Text.StringBuilder(64);
        foreach (var s in All)
        {
            chartsSb.Clear();
            for (int i = 0; i < s.Charts.Count; i++)
            {
                if (i > 0) chartsSb.Append(", ");
                var c = s.Charts[i];
                chartsSb.Append(c.Difficulty).Append(':').Append(c.Level);
                if (c.BmsPath != null) chartsSb.Append("(BMS ").Append(Path.GetFileName(c.BmsPath)).Append(')');
                else if (!File.Exists(c.ChartPath)) chartsSb.Append("(템플릿)");
            }
            Core.Log.Msg($"[CustomSongs] {s.Id} '{s.Title}' ({Path.GetFileName(s.Folder)}) music={s.MusicPath != null} video={s.VideoPath != null} cover={s.ThumbnailPath != null} charts=[{chartsSb}]");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("CustomSongs.Inject", required: true)]
    public static void Inject()
    {
        if (!ModHealth.CustomSongsAllowed) return;
        var mgr = SongDataManager.Instance;
        if (mgr is null || mgr.WasCollected) { Core.Log.Warning("[CustomSongs] SongDataManager 없음"); return; }

        var songs = mgr.SongInfoCollection;
        var patterns = mgr.PatternRawData;
        if (songs is null || songs.WasCollected || patterns is null || patterns.WasCollected)
        {
            Core.Log.Warning($"[CustomSongs] 데이터 미로드 songs={(songs is null || songs.WasCollected ? null : songs.Count)} patterns={(patterns is null || patterns.WasCollected ? null : patterns.Count)}");
            return;
        }
        if (All.Count == 0) return;
        // BuildNameBanners·CreateAll마다 불린다. 같은 목록에 이미 넣었으면 패턴 전체(곡 수 × 난이도)를 다시 훑지 않는다.
        // 게임이 데이터를 새 목록으로 다시 만들거나 같은 목록을 비우고 채우면(개수 변화) 아래에서 다시 확인한다.
        if (Injected && patterns.Pointer == s_injectedList && patterns.Count == s_injectedCount) return;
        int firstIndex = All[0].Charts[0].PatternIndex;
        foreach (var p in patterns)
            if (p.PatternIndex == firstIndex) { MarkInjected(patterns.Pointer, patterns.Count); return; } // 이미 주입됨

        // 기반 패턴: 일반 기본곡(lock=none, ESD=default)의 4라인 Easy.
        // 튜토리얼(tutorial_kr, lock=unlisted)을 쓰면 BGA 영상/타임 이벤트에 튜토리얼 안내가 섞여 나온다(실측).
        PatternInfo basePattern = null, fallback = null;
        foreach (var p in patterns)
        {
            var path = p.FilePath;
            if (path == null || path.IndexOf(BasePatternKey, StringComparison.Ordinal) < 0) continue;
            if (Path.GetFileNameWithoutExtension(path.Replace('\\', '/')) != BasePatternKey) continue;
            fallback ??= p;
            if (IsPreferredBaseSong(p))
            {
                basePattern = p;
                break;
            }
        }
        basePattern ??= fallback;
        if (basePattern is null) { Core.Log.Warning($"[CustomSongs] 기반 패턴 {BasePatternKey} 없음"); return; }

        var baseSong = basePattern.FindSongInfo();
        if (baseSong is null) { Core.Log.Warning("[CustomSongs] 기반 곡 SongInfo 없음"); return; }
        s_baseSong = baseSong;
        s_baseSongId = baseSong.Id;
        s_baseFileName = basePattern.GetPatternFileName();
        Core.Log.Msg($"[CustomSongs] 기반: song={baseSong.Id} idx={basePattern.PatternIndex} diff={basePattern.Difficulty} path={basePattern.FilePath}");

        // 난이도 문자열은 _difficultyTypeInfos에 있는 키여야 한다. 없는 키(실측: "normal")를 쓰면
        // 선곡 화면 로딩 중 "DifficultyTypeInfo is not available" 예외로 ACCESSING 화면에서 멈춘다.
        var validDifficulties = ReadValidDifficulties(mgr);
        Core.Log.Msg($"[CustomSongs] 게임 난이도 키: {string.Join(", ", validDifficulties)}");
        foreach (var custom in All)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unmatched = new List<CustomChart>();
            // 1차: 게임에 존재하는 정확한 난이도 키 먼저 배정
            for (int ci = 0; ci < custom.Charts.Count; ci++)
            {
                var chart = custom.Charts[ci];
                string match = null;
                for (int vi = 0; vi < validDifficulties.Count; vi++)
                {
                    if (string.Equals(validDifficulties[vi], chart.Difficulty, StringComparison.OrdinalIgnoreCase))
                    {
                        match = validDifficulties[vi];
                        break;
                    }
                }
                if (match != null && used.Add(match))
                    chart.GameDifficulty = match;
                else
                    unmatched.Add(chart);
            }
            // 2차: 없는/중복 난이도는 레벨 오름차순으로 남은 유효 키(easy → hard → over → plus → ...)에 순서대로 배정
            unmatched.Sort((a, b) => a.Level.CompareTo(b.Level));
            for (int ui = 0; ui < unmatched.Count; ui++)
            {
                var chart = unmatched[ui];
                string replacement = null;
                for (int vi = 0; vi < validDifficulties.Count; vi++)
                {
                    if (!used.Contains(validDifficulties[vi]))
                    {
                        replacement = validDifficulties[vi];
                        break;
                    }
                }
                Core.Log.Warning($"[CustomSongs] {custom.Id} 난이도 '{chart.Difficulty}'(Lv{chart.Level})는 게임에 없거나 중복 → '{replacement ?? "없음"}'");
                if (replacement != null) { chart.GameDifficulty = replacement; used.Add(replacement); }
            }
        }

        // 기반 곡의 난이도별 원본 패턴을 한 번만 모아 두어 곡 수에 비례한 IL2CPP 게터 반복 호출을 없앤다.
        var basePatternsByDiff = new Dictionary<string, PatternInfo>(StringComparer.OrdinalIgnoreCase);
        if (!CollectBasePatterns(patterns, basePattern, basePatternsByDiff))
            basePatternsByDiff.Clear();

        // 패턴 목록만 새로 만들어지고 곡 목록(SongInfoCollection)은 그대로인 재구성에서 같은 커스텀 SongInfo가 두 번 들어가
        // 선곡 목록에 중복 배너가 생길 수 있다 → 이미 든 커스텀 곡 ID는 SongInfo를 다시 넣지 않는다 (47차, 주입 때만 1회 순회)
        var existingCustomIds = ReadExistingCustomIds(songs);
        foreach (var custom in All)
        {
            // 곡 ID로 조회하는 사전(_songMetaData)에 먼저 등록해야 IsHiddenFromDefaultList 등이 예외 없이 동작한다
            RegisterSongMeta(mgr, custom, s_baseSongId);

            bool songExists = existingCustomIds.Contains(custom.Id);
            var song = songExists ? null : new SongInfo(baseSong);
            if (!songExists)
            {
                SetSongField(song, "Id", custom.Id);
                SetSongField(song, "SonglistCategorizationTags", new Il2CppStringArray(new[] { CategoryTag }));
                // 실측 lockType 분포: none=180, unlisted=5(튜토리얼 등), anonymous=6, lock=4, hidden=2.
                // 보유/잠금 판정 사전은 이 시점에 아직 비어 있어 다른 곡에서 차용할 수 없으므로 일반 곡 값으로 고정.
                SetSongField(song, "LockTypeString", "none");
                songs.Add(song);
            }
            else Core.Log.Msg($"[CustomSongs] {custom.Id} SongInfo가 이미 곡 목록에 있어 패턴만 다시 넣습니다");

            foreach (var chart in custom.Charts)
            {
                if (chart.GameDifficulty == null) continue;
                // 같은 기반 곡에서 난이도가 일치하는 4라인 패턴을 복제해 Difficulty 문자열이 게임에서 유효하게 한다
                var source = basePatternsByDiff.GetValueOrDefault(chart.GameDifficulty, basePattern);
                var pattern = new PatternInfo(source);
                SetPatternField(pattern, "GroupId", custom.Id);
                SetPatternField(pattern, "PatternIndex", chart.PatternIndex);
                SetPatternField(pattern, "Level", chart.Level);
                SetPatternField(pattern, "PreciseLevel", (float)chart.Level);
                SetPatternField(pattern, "Patterner", custom.Patterner);
                SetPatternField(pattern, "Difficulty", chart.GameDifficulty);
                patterns.Add(pattern);
                chart.Pattern = pattern;
                Core.Log.Msg($"[CustomSongs] 주입: {custom.Id} '{custom.Title}' {chart.GameDifficulty} Lv{chart.Level} (pattern {chart.PatternIndex}, 기반 {source.FilePath}) -> {pattern.FindSongInfo()?.Id ?? "null"}");
            }
        }
        MarkInjected(patterns.Pointer, patterns.Count);
    }

    private const string ExistingCustomIdsHook = "CustomSongs.ReadExistingCustomIds";

    private static HashSet<string> ReadExistingCustomIds(Il2CppSystem.Collections.Generic.List<SongInfo> songs)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (HookGuard.IsDisabled(ExistingCustomIdsHook)) return set; // 확인을 못 하면 예전처럼 항상 추가
        try { ReadExistingCustomIdsDirect(songs, set); }
        catch (Exception e)
        {
            HookGuard.Fail(ExistingCustomIdsHook, e);
            set.Clear();
        }
        return set;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(ExistingCustomIdsHook)]
    private static void ReadExistingCustomIdsDirect(Il2CppSystem.Collections.Generic.List<SongInfo> songs, HashSet<string> into)
    {
        foreach (var s in songs)
        {
            if (s is null) continue;
            var id = s.Id;
            if (id != null && id.StartsWith(IdPrefix, StringComparison.Ordinal)) into.Add(id);
        }
    }

    private static int FindAvailableSongNumber(HashSet<int> used, HashSet<int> reserved, ref int nextNumber)
    {
        while (nextNumber is >= 1 and <= 99999 && (used.Contains(nextNumber) || reserved.Contains(nextNumber)))
            nextNumber++;
        if (nextNumber is >= 1 and <= 99999)
            return nextNumber++;
        for (int candidate = 1; candidate <= 99999; candidate++)
            if (!reserved.Contains(candidate) && !used.Contains(candidate)) return candidate;
        for (int candidate = 1; candidate <= 99999; candidate++)
            if (!used.Contains(candidate)) return candidate;
        return nextNumber++;
    }

    private static IntPtr s_injectedList;
    private static int s_injectedCount;

    private static string SongIdMapPath => Path.Combine(MelonEnvironment.UserDataDirectory, "PLATiNALAB", "song_ids.json");

    /// <summary>
    /// 곡 번호 영속화 파일을 읽는다. 본 파일이 손상됐으면 직전 저장본(.bak)으로 복구하고, 손상 파일은 .corrupt로 옮겨 남긴다.
    /// 예전에는 읽기 실패 시 빈 맵으로 시작해 곧바로 덮어써서, 저장 도중 종료 한 번으로 모든 곡의 hwa_NNN·PatternIndex가 다시 매겨졌다.
    /// 읽기·교체 저장은 song_ownership.json과 같은 JsonMapFile을 쓴다 (19차 감사에서 공용화).
    /// 손상되거나 비정상적인 거대 번호(오버플로/음수)는 필터링한다 (PatternIndex = 990000 + number * 10 + i 대비 1~99999).
    /// </summary>
    private static Dictionary<string, int> LoadSongIdMap(out bool unreadable)
    {
        var raw = JsonMapFile.LoadWithRecovery(SongIdMapPath, w => Core.Log.Warning($"[CustomSongs] {w}"), out var result, minValue: 1);
        unreadable = result == JsonMapFile.LoadResult.Unreadable;
        var filtered = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in raw)
        {
            if (v is >= 1 and <= 99999) filtered[k] = v;
            else Core.Log.Warning($"[CustomSongs] song_ids.json의 '{k}' 번호 {v}가 유효 범위(1~99999)를 벗어나 무시합니다.");
        }
        return filtered;
    }

    /// <summary>임시 파일에 쓴 뒤 교체한다 (도중 종료로 본 파일이 잘리지 않게). 직전 본은 .bak으로 남는다.</summary>
    private static void SaveSongIdMap(Dictionary<string, int> map) =>
        JsonMapFile.Write(SongIdMapPath, map, w => Core.Log.Warning($"[CustomSongs] {w}"));

    private static void MarkInjected(IntPtr list, int count)
    {
        s_injectedList = list;
        s_injectedCount = count;
        Injected = true;
    }

    // 아래 세 곳은 실패해도 주입을 계속할 수 있는 선택 경로다. 게임 멤버 접근은 *Direct 메서드로 빼고 여기서 try로 감싼다.
    // 예전에는 try가 같은 메서드 안에 있어서, 멤버가 사라지면 JIT 단계 예외가 그 try를 건너뛰고 Inject 전체(= 커스텀 곡 주입)를 실패시켰다.

    // 세 키 모두 HookGuard.IsDisabled로 단락한다. IsPreferredBaseSong은 패턴 수(수백)만큼 불려서, 단락이 없으면
    // 업데이트 후 주입 때마다 패턴 수만큼 예외가 반복된다 (하네스 [GuardKey]가 Fail 전용 키를 잡는다).
    private const string PreferredBaseSongHook = "CustomSongs.IsPreferredBaseSong";
    private const string CollectBasePatternsHook = "CustomSongs.CollectBasePatterns";
    private const string DifficultyKeysHook = "CustomSongs.ReadDifficultyKeys";
    private const string RegisterSongMetaHook = "CustomSongs.RegisterSongMeta";

    private static bool CollectBasePatterns(
        Il2CppSystem.Collections.Generic.List<PatternInfo> patterns,
        PatternInfo basePattern,
        Dictionary<string, PatternInfo> into)
    {
        if (HookGuard.IsDisabled(CollectBasePatternsHook)) return false;
        try
        {
            CollectBasePatternsDirect(patterns, basePattern, into);
            return true;
        }
        catch (Exception e)
        {
            HookGuard.Fail(CollectBasePatternsHook, e);
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CollectBasePatternsHook)]
    private static void CollectBasePatternsDirect(
        Il2CppSystem.Collections.Generic.List<PatternInfo> patterns,
        PatternInfo basePattern,
        Dictionary<string, PatternInfo> into)
    {
        foreach (var p in patterns)
        {
            if (p.GroupId == s_baseSongId && p.LineModeType == basePattern.LineModeType && !string.IsNullOrEmpty(p.Difficulty))
                into.TryAdd(p.Difficulty, p);
        }
    }

    private static bool IsPreferredBaseSong(PatternInfo p)
    {
        if (HookGuard.IsDisabled(PreferredBaseSongHook)) return false; // 기반 곡 선호 조건만 포기 (FilePath가 맞는 첫 패턴 사용)
        try { return IsPreferredBaseSongDirect(p); }
        catch (Exception e)
        {
            HookGuard.Fail(PreferredBaseSongHook, e);
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(PreferredBaseSongHook)]
    private static bool IsPreferredBaseSongDirect(PatternInfo p)
    {
        var s = p.FindSongInfo();
        return s is not null && s.LockTypeString == "none" && s.ESDProduct == "default";
    }

    /// <summary>실측 키(2026-10-30). _difficultyTypeInfos를 못 읽을 때 쓴다.</summary>
    private static readonly string[] DefaultDifficulties = { "easy", "hard", "over", "plus", "testpattern" };

    private static List<string> ReadValidDifficulties(SongDataManager mgr)
    {
        var valid = new List<string>();
        if (!HookGuard.IsDisabled(DifficultyKeysHook))
        {
            try { ReadDifficultyKeysDirect(mgr, valid); }
            catch (Exception e)
            {
                HookGuard.Fail(DifficultyKeysHook, e);
                valid.Clear();
                Core.Log.Warning($"[CustomSongs] _difficultyTypeInfos 읽기 실패, 기본 난이도 목록 사용: {e.Message}");
            }
        }
        if (valid.Count == 0) valid.AddRange(DefaultDifficulties);
        return valid;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DifficultyKeysHook)]
    private static void ReadDifficultyKeysDirect(SongDataManager mgr, List<string> into)
    {
        var infos = mgr._difficultyTypeInfos;
        if (infos == null) return;
        foreach (var kv in infos) into.Add(kv.Key);
    }

    private static void RegisterSongMeta(SongDataManager mgr, CustomSong custom, string baseSongId)
    {
        if (HookGuard.IsDisabled(RegisterSongMetaHook)) return;
        try { RegisterSongMetaDirect(mgr, custom, baseSongId); }
        catch (Exception e)
        {
            HookGuard.Fail(RegisterSongMetaHook, e);
            Core.Log.Warning($"[CustomSongs] _songMetaData 등록 실패 ({custom.Id}): {e.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(RegisterSongMetaHook)]
    private static void RegisterSongMetaDirect(SongDataManager mgr, CustomSong custom, string baseSongId)
    {
        var metas = mgr._songMetaData;
        if (metas == null || metas.ContainsKey(custom.Id)) return;
        var baseMeta = metas.ContainsKey(baseSongId) ? metas[baseSongId] : null;
        var meta = new SongMetaDataInfo();
        PopulateSongMeta(meta, baseMeta, custom);
        metas.Add(custom.Id, meta);
    }

    private const string PopulateSongMetaDirectHook = "CustomSongs.PopulateSongMetaDirect";
    private const string SetSongFieldDirectHook = "CustomSongs.SetSongFieldDirect";
    private const string SetPatternFieldDirectHook = "CustomSongs.SetPatternFieldDirect";

    private static void PopulateSongMeta(SongMetaDataInfo meta, SongMetaDataInfo baseMeta, CustomSong custom)
    {
        if (!HookGuard.IsDisabled(PopulateSongMetaDirectHook))
        {
            try
            {
                PopulateSongMetaDirect(meta, baseMeta, custom);
                return;
            }
            catch (Exception e) { HookGuard.Fail(PopulateSongMetaDirectHook, e); }
        }

        UpdateResilience.SafeSetFieldOrProperty(meta, "Id", custom.Id);
        UpdateResilience.SafeSetFieldOrProperty(meta, "Title", custom.Title);
        UpdateResilience.SafeSetFieldOrProperty(meta, "Artist", custom.Artist);
        UpdateResilience.SafeSetFieldOrProperty(meta, "Composer", custom.Artist);
        string baseBpm = baseMeta is not null ? UpdateResilience.SafeGetFieldOrProperty<string>(baseMeta, "BPM") : null;
        UpdateResilience.SafeSetFieldOrProperty(meta, "BPM", custom.Bpm ?? baseBpm);
        if (baseMeta is not null)
        {
            var genre = UpdateResilience.SafeGetFieldOrProperty<string>(baseMeta, "Genre");
            if (genre != null) UpdateResilience.SafeSetFieldOrProperty(meta, "Genre", genre);
            var licensed = UpdateResilience.SafeGetFieldOrProperty<string>(baseMeta, "LicensedBy");
            if (licensed != null) UpdateResilience.SafeSetFieldOrProperty(meta, "LicensedBy", licensed);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(PopulateSongMetaDirectHook)]
    private static void PopulateSongMetaDirect(SongMetaDataInfo meta, SongMetaDataInfo baseMeta, CustomSong custom)
    {
        if (baseMeta is not null) { meta.Genre = baseMeta.Genre; meta.LicensedBy = baseMeta.LicensedBy; }
        meta.Id = custom.Id;
        meta.Title = custom.Title;
        meta.Artist = custom.Artist;
        meta.Composer = custom.Artist;
        meta.BPM = custom.Bpm ?? baseMeta?.BPM;
    }

    /// <summary>훅에서 Inject를 부를 때의 공통 처리. 바인딩 실패면 주입을 끄고, 그 밖의 예외는 전체 스택을 남긴다.</summary>
    internal static void InjectGuarded()
    {
        const string hook = "CustomSongs.Inject";
        if (HookGuard.IsDisabled(hook)) return;
        try { Inject(); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(hook, e, required: true)) Core.Log.Error($"[CustomSongs] 주입 실패: {e}");
        }
    }

    /// <summary>
    /// SongInfo 멤버를 이름으로 찾아 설정하고, 실패하면 직접 필드 대입으로 넘어간다.
    /// 직접 대입은 별도 메서드로 분리한다. 같은 메서드에 두면 그 필드가 사라질 때 JIT 단계에서 이름 기반 경로까지 함께 실패한다.
    /// </summary>
    private static void SetSongField(SongInfo song, string propName, object value)
    {
        if (UpdateResilience.SafeSetFieldOrProperty(song, propName, value)) return;
        if (HookGuard.IsDisabled(SetSongFieldDirectHook)) return;
        try { SetSongFieldDirect(song, propName, value); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(SetSongFieldDirectHook, e))
                Core.Log.Warning($"[CustomSongs] SongInfo.{propName} 설정 폴백 실패: {e.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(SetSongFieldDirectHook)]
    private static void SetSongFieldDirect(SongInfo song, string propName, object value)
    {
        switch (propName)
        {
            case "Id": song._Id_k__BackingField = (string)value; break;
            case "SonglistCategorizationTags": song._SonglistCategorizationTags_k__BackingField = (Il2CppStringArray)value; break;
            case "LockTypeString": song._LockTypeString_k__BackingField = (string)value; break;
        }
    }

    /// <summary>
    /// PatternInfo 멤버를 이름으로 찾아 설정하고, 실패하면 직접 필드 대입으로 넘어간다 (분리 이유는 SetSongField와 같다).
    /// </summary>
    private static void SetPatternField(PatternInfo pattern, string propName, object value)
    {
        if (UpdateResilience.SafeSetFieldOrProperty(pattern, propName, value)) return;
        if (HookGuard.IsDisabled(SetPatternFieldDirectHook)) return;
        try { SetPatternFieldDirect(pattern, propName, value); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(SetPatternFieldDirectHook, e))
                Core.Log.Warning($"[CustomSongs] PatternInfo.{propName} 설정 폴백 실패: {e.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(SetPatternFieldDirectHook)]
    private static void SetPatternFieldDirect(PatternInfo pattern, string propName, object value)
    {
        switch (propName)
        {
            case "GroupId": pattern._GroupId_k__BackingField = (string)value; break;
            case "PatternIndex": pattern._PatternIndex_k__BackingField = (int)value; break;
            case "Level": pattern._Level_k__BackingField = (int)value; break;
            case "PreciseLevel": pattern._PreciseLevel_k__BackingField = Convert.ToSingle(value); break;
            case "Patterner": pattern._Patterner_k__BackingField = (string)value; break;
            case "Difficulty": pattern._Difficulty_k__BackingField = (string)value; break;
        }
    }

    /// <summary>기반 차트에서 가장 앞의 노트 하나만 남긴 PPP JSON (곡 폴더에 chart.json이 없을 때 템플릿).</summary>
    public static byte[] MakeFirstNoteChart(byte[] original)
    {
        if (original == null || original.Length == 0 || JsonNode.Parse(original) is not JsonObject root)
            return original ?? Array.Empty<byte>();
        var kept = new JsonArray();
        double firstPos = double.MaxValue;
        if (root["notes"] is JsonArray notes)
        {
            JsonNode first = null;
            foreach (var n in notes)
            {
                double pos = BmsConverter.ReadDouble(n?["startPosition"], double.NaN);
                if (double.IsNaN(pos) || double.IsInfinity(pos) || pos < 0) continue;
                if (first == null || pos < firstPos) { first = n; firstPos = pos; }
            }
            if (first != null)
            {
                kept.Add(JsonNode.Parse(first.ToJsonString()));
                double endPos = BmsConverter.ReadDouble(root["endPosition"], 0);
                if (endPos < firstPos + 2) root["endPosition"] = Math.Ceiling(firstPos) + 2;
            }
        }
        root["notes"] = kept;
        // 기반 곡의 HideUI/ShowUI 같은 연출 이벤트는 커스텀 곡에 맞지 않으므로 제거
        root["timeTriggeredEvents"] = new JsonArray();
        return System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(root);
    }

    /// <summary>
    /// 커스텀 차트의 bgms[].sound를 기반 차트의 BGM 파일명으로 바꾼다.
    /// 게임은 Data/Patterns/{기반곡}/{sound}를 Addressables로 로드하므로 존재하는 이름이어야 로딩이 통과한다.
    /// 실제 재생 음원은 SoundData.FromHEAudioClip 패치에서 music.ogg로 교체된다.
    /// </summary>
    public static byte[] PrepareChart(byte[] custom, byte[] baseChart, CustomSong song)
    {
        if (custom == null || custom.Length == 0) return baseChart ?? Array.Empty<byte>();
        try
        {
            var root = JsonNode.Parse(custom)!.AsObject();
            JsonObject baseRoot = null;
            if (baseChart != null && baseChart.Length > 0)
            {
                try { baseRoot = JsonNode.Parse(baseChart) as JsonObject; }
                catch (Exception e) { Core.Log.Warning($"[CustomSongs] 기반 차트 JSON 파싱 실패(무시하고 진행): {e.Message}"); }
            }
            return PrepareChart(root, baseRoot, song);
        }
        catch (Exception e)
        {
            // 47차: 예전에는 깨진 custom JSON을 그대로 돌려줘 게임 파서가 로딩 중 실패했다 → 기반 차트의 첫 노트 템플릿으로 진행
            Core.Log.Error($"[CustomSongs] {song?.Id} 차트 JSON이 깨져 첫 노트 템플릿으로 대체합니다 (차트 파일을 확인하세요): {e.Message}");
            if (baseChart != null && baseChart.Length > 0)
            {
                try { return MakeFirstNoteChart(baseChart); }
                catch (Exception te) { Core.Log.Warning($"[CustomSongs] 템플릿 생성도 실패, 기반 차트 그대로 사용: {te.Message}"); }
                return baseChart;
            }
            return custom;
        }
    }

    /// <summary>이미 파싱된 JsonObject를 재직렬화/재파싱 없이 마무리하고 UTF-8 바이트로 1회 직렬화한다.</summary>
    public static byte[] PrepareChart(JsonObject root, JsonObject baseRoot, CustomSong song)
    {
        try
        {
            string baseSound = null;
            if (baseRoot?["bgms"] is JsonArray baseBgms)
            {
                foreach (var entry in baseBgms)
                {
                    if (entry?["sound"] is JsonValue sv && sv.TryGetValue<string>(out var bs) && !string.IsNullOrEmpty(bs))
                    {
                        baseSound = bs;
                        break;
                    }
                }
            }
            var bgms = root["bgms"] as JsonArray;
            if (bgms == null || bgms.Count == 0)
            {
                bgms = new JsonArray { new JsonObject { ["position"] = 1.0, ["sound"] = baseSound ?? "", ["column"] = 0 } };
                root["bgms"] = bgms;
            }
            if (baseSound != null)
                foreach (var b in bgms)
                    if (b is JsonObject bo) bo["sound"] = baseSound;

            ExtendToMediaLength(root, song);
            if (BmsConverter.ReadDouble(root["endPosition"], 0) <= 0)
                root["endPosition"] = 10;
            return System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(root);
        }
        catch (Exception e)
        {
            Core.Log.Error($"[CustomSongs] PrepareChart 처리 예외 발생: {e.Message}");
            return System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(root);
        }
    }

    /// <summary>
    /// 게임은 endPosition(마디)에서 곡을 끝내고 결과 화면으로 간다. 차트(특히 기반 곡 템플릿)의 endPosition이
    /// music.ogg / video.mp4보다 짧으면 BGM·BGA 중간에 끝나버리므로(실측), 둘 중 긴 길이 + 1초까지 늘린다.
    /// 위치 = BGM 시작 위치 + 초 × BPM / 240 (4/4, 고정 BPM 기준).
    /// </summary>
    private static void ExtendToMediaLength(JsonObject root, CustomSong song)
    {
        double? music = song.MusicPath != null ? MediaDuration.Audio(song.MusicPath) : null;
        double? video = song.VideoPath != null ? MediaDuration.Mp4(song.VideoPath) : null;
        if (music is { } mv && (double.IsNaN(mv) || double.IsInfinity(mv) || mv <= 0 || mv > 7200)) music = null;
        if (video is { } vv && (double.IsNaN(vv) || double.IsInfinity(vv) || vv <= 0 || vv > 7200)) video = null;
        // 길이를 못 읽으면 endPosition이 기반 곡 길이 그대로라 BGM·BGA 중간에서 결과 화면으로 넘어간다 → 조용히 넘기지 않는다
        if (song.MusicPath != null && music == null)
            Core.Log.Warning($"[CustomSongs] {song.Id} 음원 길이를 읽지 못했습니다 ({Path.GetFileName(song.MusicPath)}: Ogg Vorbis/WAV만 지원). 곡이 중간에 끝날 수 있으니 chart endPosition을 직접 확인하세요.");
        if (song.VideoPath != null && video == null)
            Core.Log.Warning($"[CustomSongs] {song.Id} 영상 길이를 읽지 못했습니다 ({Path.GetFileName(song.VideoPath)}: moov가 앞/뒤에 있는 MP4와 mehd가 있는 조각 MP4만 지원).");
        double seconds = Math.Max(music ?? 0, video ?? 0);
        if (seconds <= 0) return;

        // 값을 읽을 때 GetValue<double>()을 쓰면 int로 만든 값·문자열 숫자에서 예외가 나 연장 전체가 빠진다 → ReadDouble
        double bpm = BmsConverter.ReadDouble(root["initialBpm"], 120);
        if (bpm < 0.1 || bpm > 100000) bpm = 120;
        double bgmPos = 1;
        if (root["bgms"] is JsonArray bgmsArr)
        {
            foreach (var entry in bgmsArr)
            {
                if (entry is JsonObject bo)
                {
                    bgmPos = BmsConverter.ReadDouble(bo["position"], 1);
                    break;
                }
            }
        }
        if (bgmPos < 0) bgmPos = 1;
        // BPM 변속은 구간별로 반영한다 (STOP·박자 변경은 반영하지 못한다)
        var bpms = root["bpms"] as JsonObject;
        double needed = Math.Ceiling(BmsConverter.PositionAfterSeconds(bgmPos, seconds + 1.0, bpm, bpms));
        double current = BmsConverter.ReadDouble(root["endPosition"], 0);
        if (double.IsNaN(needed) || double.IsInfinity(needed) || needed <= current) return;
        root["endPosition"] = needed;
        Core.Log.Msg($"[CustomSongs] {song.Id} endPosition {current} → {needed} (music {(music.HasValue ? $"{music.Value:F1}s" : "없음")}, video {(video.HasValue ? $"{video.Value:F1}s" : "없음")}, bpm {bpm})");
    }
}
