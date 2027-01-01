using System.Text.Json.Nodes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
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
        if (string.IsNullOrEmpty(Folder) || names == null) return null;
        foreach (var n in names)
        {
            if (string.IsNullOrEmpty(n)) continue;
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
            Title = TextNormalizer.Compose(Path.GetFileName(folder)), // 맥에서 압축한 폴더는 한글 이름이 자모로 풀려 있다
        };
        var info = new SongInfo();
        var infoPath = Path.Combine(folder, "info.txt");
        if (File.Exists(infoPath))
            foreach (var raw in EncodingHelper.ReadAllLinesSafe(infoPath)) song.ApplyInfoLine(raw, info);

        var difficulties = song.DistinctDifficulties(info.Difficulties);
        var firstBms = BmsConverter.FindFor(folder, difficulties[0]);
        var firstHeader = song.FillFromHeader(info, firstBms, difficulties[0]);

        // PatternIndex = 990000 + 곡번호*10 + i 이므로 곡당 MaxChartsPerSong(10)개까지. 예전에는 11번째부터 경고 없이 사라졌다 (47차)
        const int MaxChartsPerSong = 10;
        if (difficulties.Count > MaxChartsPerSong)
            Core.Log.Warning($"[CustomSongs] {song.Id} info.txt 난이도 {difficulties.Count}개 중 앞 {MaxChartsPerSong}개만 사용합니다 (곡당 최대 {MaxChartsPerSong}개): 제외 {string.Join(", ", difficulties.GetRange(MaxChartsPerSong, difficulties.Count - MaxChartsPerSong))}");
        for (int i = 0; i < difficulties.Count && i < MaxChartsPerSong; i++)
        {
            var d = difficulties[i];
            if (!info.Levels.TryGetValue(d, out int level) && !info.Levels.TryGetValue("level", out level))
                level = LevelFromHeader(folder, d, firstBms, firstHeader);
            song.Charts.Add(new CustomChart
            {
                Song = song,
                Difficulty = d,
                Level = level,
                PatternIndex = CustomSongs.PatternIndexBase + number * 10 + i,
            });
        }
        return song;
    }

    /// <summary>info.txt를 읽는 동안만 쓰는 값.</summary>
    private sealed class SongInfo
    {
        public readonly List<string> Difficulties = new();
        public readonly Dictionary<string, int> Levels = new(StringComparer.OrdinalIgnoreCase);
        public bool HasTitle, HasArtist;
    }

    private void ApplyInfoLine(string raw, SongInfo info)
    {
        var line = raw.Trim();
        if (line.Length > 0 && line[0] == '\uFEFF') line = line.TrimStart('\uFEFF').TrimStart();
        int sep = line.IndexOfAny(KeyValueSeparators);
        if (line.StartsWith("#", StringComparison.Ordinal) || sep <= 0) return;
        var key = TextSanitizer.NormalizeKey(line[..sep]);
        var value = line[(sep + 1)..].Trim();
        switch (InfoFields.GetValueOrDefault(key))
        {
            case InfoField.Title:
                info.HasTitle |= TrySetText(ref Title, value);
                break;
            case InfoField.Artist:
                info.HasArtist |= TrySetText(ref Artist, value);
                break;
            case InfoField.Bpm:
                if (!string.IsNullOrWhiteSpace(value)) Bpm = value;
                break;
            case InfoField.Patterner:
                TrySetText(ref Patterner, value);
                break;
            case InfoField.Lanes:
                SetLanes(value);
                break;
            case InfoField.Difficulties:
                foreach (var item in SplitList(value))
                {
                    var name = TextSanitizer.SanitizeFileName(NormalizeDifficulty(item));
                    if (!string.IsNullOrEmpty(name)) info.Difficulties.Add(name);
                }
                break;
            default: // "easy = 8" 같은 난이도별 레벨
                var difficulty = TextSanitizer.SanitizeFileName(NormalizeDifficulty(key));
                if (!string.IsNullOrEmpty(difficulty) && BmsConverter.TryPlayLevel(value, out var level)) info.Levels[difficulty] = level;
                break;
        }
    }

    private enum InfoField { Unknown, Title, Artist, Bpm, Patterner, Lanes, Difficulties }

    /// <summary>info.txt 키(NormalizeKey를 거친 모양) → 항목. 한국어·영어·중국어·일본어를 다른 리듬게임 모드와 같게 받는다.</summary>
    private static readonly Dictionary<string, InfoField> InfoFields = BuildInfoFields();

    private static Dictionary<string, InfoField> BuildInfoFields()
    {
        var fields = new Dictionary<string, InfoField>(StringComparer.Ordinal);
        void Add(InfoField field, params string[] keys)
        {
            foreach (var key in keys) fields.Add(key, field);
        }
        Add(InfoField.Title, "곡제목", "제목", "title", "name", "歌名", "曲名", "曲目", "标题", "標題", "タイトル");
        Add(InfoField.Artist, "아티스트", "artist", "작곡", "composer", "曲师", "曲師", "作曲", "艺术家", "藝術家", "作者", "アーティスト");
        Add(InfoField.Bpm, "bpm");
        Add(InfoField.Patterner, "패턴제작자", "채보", "patterner", "谱师", "谱面", "谱面制作者", "作谱");
        Add(InfoField.Lanes, "레인", "lanes", "轨道", "键位", "按键");
        Add(InfoField.Difficulties, "난이도", "difficulty", "difficulties", "难度", "難度", "難易度");
        return fields;
    }

    private void SetLanes(string value)
    {
        Lanes.Clear();
        foreach (var item in SplitList(value))
        {
            var lane = TextNormalizer.ToHalfWidth(item).Trim().ToUpperInvariant();
            if (lane.Length == 2 && !Lanes.Contains(lane)) Lanes.Add(lane);
        }
    }

    private static string[] SplitList(string value) =>
        value.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>쓸 수 있는 글자가 남을 때만 바꾸고 true.</summary>
    private static bool TrySetText(ref string field, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = TextSanitizer.Sanitize(value);
        if (string.IsNullOrWhiteSpace(text)) return false;
        field = text;
        return true;
    }

    /// <summary>적힌 순서대로 중복을 뺀 난이도 목록. 하나도 없으면 easy.</summary>
    private List<string> DistinctDifficulties(List<string> listed)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(listed.Count);
        foreach (var d in listed)
        {
            if (seen.Add(d)) result.Add(d);
            else Core.Log.Warning($"[CustomSongs] {Id} info.txt에 중복된 난이도 '{d}'가 있어 하나만 사용합니다.");
        }
        if (result.Count == 0) result.Add("easy");
        return result;
    }

    /// <summary>info.txt에 없는 메타(#TITLE, #ARTIST, #BPM)를 첫 BMS 헤더에서 한 번에 채운다. 읽은 헤더(없으면 null)를 돌려준다.</summary>
    private BmsConverter.BmsChart FillFromHeader(SongInfo info, string bmsPath, string firstDifficulty)
    {
        bool complete = info.HasTitle && info.HasArtist && !string.IsNullOrWhiteSpace(Bpm)
            && (info.Levels.ContainsKey(firstDifficulty) || info.Levels.ContainsKey("level"));
        if (bmsPath == null || complete) return null;

        var header = TryParseHeader(bmsPath);
        if (header == null) return null;
        if (!info.HasTitle && !string.IsNullOrWhiteSpace(header.Title)) Title = header.Title;
        if (!info.HasArtist && !string.IsNullOrWhiteSpace(header.Artist)) Artist = header.Artist;
        if (string.IsNullOrWhiteSpace(Bpm) && header.Bpm > 0)
            Bpm = header.Bpm.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return header;
    }

    /// <summary>info.txt에 레벨이 없을 때 그 난이도 BMS의 #PLAYLEVEL을 쓴다. 없으면 1.</summary>
    private static int LevelFromHeader(string folder, string difficulty, string firstBms, BmsConverter.BmsChart firstHeader)
    {
        var path = BmsConverter.FindFor(folder, difficulty);
        if (path == null) return 1;
        bool alreadyRead = firstHeader != null && string.Equals(path, firstBms, StringComparison.OrdinalIgnoreCase);
        var header = alreadyRead ? firstHeader : TryParseHeader(path);
        return header != null && header.PlayLevel > 0 ? header.PlayLevel : 1;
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
    /// <summary>게임 난이도 카탈로그(DifficultyType)에 실제로 있는 난이도 키 (Inject에서 결정)</summary>
    public string GameDifficulty;
    public int Level;
    public int PatternIndex;
    /// <summary>마지막으로 읽은 차트의 구간 (초). 차트를 읽기 전에는 null. 게임 입출력 스레드가 쓰고 메인 스레드가 읽는다.</summary>
    public volatile List<ChartSection> Sections;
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
    private string _key;
    public string Key => _key ??= $"{Song.Id}_{Difficulty}";
}
