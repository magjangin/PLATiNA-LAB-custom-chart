using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.DataModel.Catalog;
using Il2CppPlatinaLab.Main.Catalog;

namespace PLATiNALAB.Mod;

internal static partial class CustomSongs
{
    private const string InjectHook = "CustomSongs.Inject";

    /// <summary>훅에서 주입을 부를 때의 공통 처리. 바인딩 실패면 주입을 끄고, 그 밖의 예외는 전체 스택을 남긴다.</summary>
    internal static void InjectGuarded(PatternRepository repository)
    {
        if (HookGuard.IsDisabled(InjectHook)) return;
        try { Inject(repository); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(InjectHook, e, required: true)) Core.Log.Error($"[CustomSongs] 주입 실패: {e}");
        }
    }

    /// <summary>
    /// 게임이 곡·패턴 색인을 만들기 직전에 원본 카탈로그 배열(Data)에 커스텀 항목을 이어 붙인다.
    /// 카탈로그의 ID 사전(_lazyDict)은 첫 조회 때 Data로 만들어지므로, 그 전에 넣어야 게임의 모든 조회가 커스텀 곡을 안다.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(InjectHook, required: true)]
    private static void Inject(PatternRepository repository)
    {
        if (repository is null || repository.WasCollected) return;
        var songCatalog = repository._songCatalog;
        var patternCatalog = repository._patternCatalog;
        var metaCatalog = repository._metaDataCatalog;
        if (songCatalog is null || patternCatalog is null || metaCatalog is null)
        {
            Core.Log.Warning($"[CustomSongs] 카탈로그 미로드 songs={songCatalog is not null} patterns={patternCatalog is not null} metadata={metaCatalog is not null}");
            return;
        }
        var songs = songCatalog.Data;
        var patterns = patternCatalog.Data;
        var metas = metaCatalog.Data;
        if (songs is null || patterns is null || metas is null)
        {
            Core.Log.Warning($"[CustomSongs] 카탈로그 데이터 없음 songs={songs is not null} patterns={patterns is not null} metadata={metas is not null}");
            return;
        }

        var songById = IndexOfficialSongs(songs, out bool alreadyInjected);
        SongOwnership.SetOfficialSongs(songById.Keys);
        if (alreadyInjected) { Injected = true; return; } // 카탈로그는 실행 내내 공유된다 → 저장소를 다시 불러와도 한 번만 넣는다
        if (!ModHealth.CustomSongsAllowed || All.Count == 0) return;

        var basePattern = FindBasePattern(patterns, songById);
        if (basePattern is null) { Core.Log.Warning($"[CustomSongs] 기반 패턴 {BasePatternKey} 없음"); return; }
        var baseSongId = basePattern._GroupId_k__BackingField;
        if (!songById.TryGetValue(baseSongId, out var baseSong)) { Core.Log.Warning($"[CustomSongs] 기반 곡 '{baseSongId}'이(가) 곡 카탈로그에 없음"); return; }
        Core.Log.Msg($"[CustomSongs] 기반: song={baseSongId} idx={basePattern._Id_k__BackingField} diff={basePattern._Difficulty_k__BackingField} path={basePattern._Filepath_k__BackingField}");

        // 난이도 문자열은 게임 난이도 카탈로그에 있는 키여야 한다. 없는 키를 쓰면 선곡 화면 로딩이 예외로 멈춘다 (실측: "normal").
        var validDifficulties = ReadValidDifficulties(repository);
        Core.Log.Msg($"[CustomSongs] 게임 난이도 키: {string.Join(", ", validDifficulties)}");
        foreach (var custom in All) AssignDifficulties(custom, validDifficulties);

        // 난이도별로 그 난이도의 원본 패턴(같은 기반 곡·같은 라인 수)을 복제한다 → 정렬 순서(Order) 등 난이도에 딸린 값이 맞는다
        var baseByDifficulty = CollectBasePatterns(patterns, basePattern);
        var baseMeta = FindMeta(metas, baseSongId);

        var newSongs = new List<SongCatalog.Entry>();
        var newMetas = new List<SongMetaDataCatalog.Entry>();
        var newPatterns = new List<PatternCatalog.Entry>();
        foreach (var custom in All)
        {
            if (!AddPatterns(custom, baseByDifficulty, basePattern, newPatterns)) continue; // 패턴이 하나도 없는 곡은 게임이 목록에 넣지 않는다
            newSongs.Add(CloneSong(baseSong, custom));
            newMetas.Add(CloneMeta(baseMeta, custom));
        }
        if (newSongs.Count == 0) { Core.Log.Warning("[CustomSongs] 넣을 수 있는 커스텀 곡이 없음"); return; }

        s_baseSongId = baseSongId;
        BasePatternId = basePattern._Id_k__BackingField;
        songCatalog._Data_k__BackingField = Append(songs, newSongs);
        metaCatalog._Data_k__BackingField = Append(metas, newMetas);
        patternCatalog._Data_k__BackingField = Append(patterns, newPatterns);

        // 게임이 이미 ID 사전을 만들어 둔 뒤였다면 배열을 바꿔도 조회되지 않는다 → 되돌리고 끈다 (곡은 보이는데 조회가 실패하는 상태 방지)
        var firstSong = newSongs[0]._Id_k__BackingField;
        int firstPattern = newPatterns[0]._Id_k__BackingField;
        if (!songCatalog.ContainsId(firstSong) || !metaCatalog.ContainsId(firstSong) || !patternCatalog.ContainsId(firstPattern))
        {
            songCatalog._Data_k__BackingField = songs;
            metaCatalog._Data_k__BackingField = metas;
            patternCatalog._Data_k__BackingField = patterns;
            ModHealth.DisableCustomSongs("게임 카탈로그의 ID 사전이 주입 전에 만들어져 커스텀 곡을 조회할 수 없음");
            return;
        }
        Injected = true;
        Core.Log.Msg($"[CustomSongs] 카탈로그에 곡 {newSongs.Count}개·패턴 {newPatterns.Count}개 추가 (공식 곡 {songById.Count}개)");
    }

    /// <summary>공식 곡을 ID로 찾는 표. 커스텀 ID가 이미 들어 있으면 <paramref name="alreadyInjected"/>.</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(InjectHook, required: true)]
    private static Dictionary<string, SongCatalog.Entry> IndexOfficialSongs(Il2CppArrayBase<SongCatalog.Entry> songs, out bool alreadyInjected)
    {
        var songById = new Dictionary<string, SongCatalog.Entry>(StringComparer.Ordinal);
        alreadyInjected = false;
        for (int i = 0; i < songs.Length; i++)
        {
            var entry = songs[i];
            var id = entry is null ? null : entry._Id_k__BackingField;
            if (string.IsNullOrEmpty(id)) continue;
            if (IsCustomId(id)) alreadyInjected = true;
            else songById.TryAdd(id, entry);
        }
        return songById;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(InjectHook, required: true)]
    private static SongMetaDataCatalog.Entry FindMeta(Il2CppArrayBase<SongMetaDataCatalog.Entry> metas, string songId)
    {
        for (int i = 0; i < metas.Length; i++)
        {
            var entry = metas[i];
            if (entry is not null && entry._Id_k__BackingField == songId) return entry;
        }
        return null;
    }

    /// <summary>곡의 채보를 난이도별 원본 패턴에서 복제해 더한다. 하나라도 더했으면 true.</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(InjectHook, required: true)]
    private static bool AddPatterns(CustomSong custom, Dictionary<string, PatternCatalog.Entry> baseByDifficulty, PatternCatalog.Entry basePattern, List<PatternCatalog.Entry> into)
    {
        int before = into.Count;
        foreach (var chart in custom.Charts)
        {
            if (chart.GameDifficulty == null) continue;
            var source = baseByDifficulty.GetValueOrDefault(chart.GameDifficulty, basePattern);
            into.Add(ClonePattern(source, basePattern._Filepath_k__BackingField, chart));
            Core.Log.Msg($"[CustomSongs] 주입: {custom.Id} '{custom.Title}' {chart.GameDifficulty} Lv{chart.Level} (pattern {chart.PatternIndex}, 기반 {source._Id_k__BackingField})");
        }
        return into.Count > before;
    }

    private static Il2CppReferenceArray<T> Append<T>(Il2CppArrayBase<T> original, List<T> added) where T : Il2CppObjectBase
    {
        int count = original.Length;
        var result = new Il2CppReferenceArray<T>(count + added.Count);
        for (int i = 0; i < count; i++) result[i] = original[i];
        for (int i = 0; i < added.Count; i++) result[count + i] = added[i];
        return result;
    }

    /// <summary>
    /// 기반 패턴: 일반 기본곡(lock=none, ESD=default)의 4라인 Easy. 조건에 맞는 곡이 없으면 파일 이름만 맞는 첫 패턴.
    /// 튜토리얼(tutorial_kr, lock=unlisted)을 쓰면 BGA 영상/타임 이벤트에 튜토리얼 안내가 섞여 나온다(실측).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(InjectHook, required: true)]
    private static PatternCatalog.Entry FindBasePattern(Il2CppArrayBase<PatternCatalog.Entry> patterns, Dictionary<string, SongCatalog.Entry> songById)
    {
        PatternCatalog.Entry fallback = null;
        for (int i = 0; i < patterns.Length; i++)
        {
            var p = patterns[i];
            if (p is null) continue;
            var path = p._Filepath_k__BackingField;
            if (path == null || !FileNameStemEquals(path, BasePatternKey)) continue;
            if (!songById.TryGetValue(p._GroupId_k__BackingField ?? "", out var song)) continue;
            if (song._LockType_k__BackingField == "none" && song._ESDProduct_k__BackingField == "default") return p;
            fallback ??= p;
        }
        return fallback;
    }

    private static bool FileNameStemEquals(string path, string expectedStem)
    {
        ReadOnlySpan<char> span = path.AsSpan();
        int sep = span.LastIndexOfAny('/', '\\');
        ReadOnlySpan<char> fileName = sep >= 0 ? span[(sep + 1)..] : span;
        int dot = fileName.LastIndexOf('.');
        ReadOnlySpan<char> stem = dot >= 0 ? fileName[..dot] : fileName;
        return stem.Equals(expectedStem.AsSpan(), StringComparison.Ordinal);
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(InjectHook, required: true)]
    private static Dictionary<string, PatternCatalog.Entry> CollectBasePatterns(Il2CppArrayBase<PatternCatalog.Entry> patterns, PatternCatalog.Entry basePattern)
    {
        var result = new Dictionary<string, PatternCatalog.Entry>(StringComparer.OrdinalIgnoreCase);
        var songId = basePattern._GroupId_k__BackingField;
        for (int i = 0; i < patterns.Length; i++)
        {
            var p = patterns[i];
            if (p is null || p._GroupId_k__BackingField != songId) continue;
            if (p._Line_k__BackingField != basePattern._Line_k__BackingField || p._IsPlusMode_k__BackingField != basePattern._IsPlusMode_k__BackingField) continue;
            var difficulty = p._Difficulty_k__BackingField;
            if (!string.IsNullOrEmpty(difficulty)) result.TryAdd(difficulty, p);
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(InjectHook, required: true)]
    private static SongCatalog.Entry CloneSong(SongCatalog.Entry baseSong, CustomSong custom)
    {
        var song = new SongCatalog.Entry(baseSong);
        song._Id_k__BackingField = custom.Id;
        // 배너 키는 곡의 소속 표시(일시정지·결과·아이캐치의 카테고리 라벨)와 배너 카테고리 분류에 쓰인다 → 기반 곡 묶음에 섞이지 않게 custom
        song._BannerKey_k__BackingField = CategoryTag;
        song._SonglistCategorizationTags_k__BackingField = new Il2CppStringArray(new[] { CategoryTag });
        song._LockType_k__BackingField = "none";
        return song;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(InjectHook, required: true)]
    private static PatternCatalog.Entry ClonePattern(PatternCatalog.Entry source, string filepath, CustomChart chart)
    {
        var pattern = new PatternCatalog.Entry(source);
        pattern._Id_k__BackingField = chart.PatternIndex;
        pattern._GroupId_k__BackingField = chart.Song.Id;
        pattern._Difficulty_k__BackingField = chart.GameDifficulty;
        pattern._Level_k__BackingField = chart.Level;
        pattern._PreciseLevel_k__BackingField = chart.Level;
        pattern._Patterner_k__BackingField = chart.Song.Patterner;
        // 모든 난이도가 기반 패턴의 리소스를 로드한다 (Parse 훅에서 곡 폴더의 차트로 교체)
        pattern._Filepath_k__BackingField = filepath;
        return pattern;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(InjectHook, required: true)]
    private static SongMetaDataCatalog.Entry CloneMeta(SongMetaDataCatalog.Entry baseMeta, CustomSong custom)
    {
        var meta = baseMeta is null ? new SongMetaDataCatalog.Entry() : new SongMetaDataCatalog.Entry(baseMeta);
        meta._Id_k__BackingField = custom.Id;
        meta._Title_k__BackingField = custom.Title;
        meta._Artist_k__BackingField = custom.Artist;
        meta._Composer_k__BackingField = custom.Artist;
        if (custom.Bpm != null) meta._BPM_k__BackingField = custom.Bpm;
        // 기반 곡의 부제·참여자 이름이 커스텀 곡에 딸려 오지 않게 비운다 (원래 비어 있던 칸은 null/"" 그대로)
        meta._TitleSuffixFull_k__BackingField = Blank(meta._TitleSuffixFull_k__BackingField);
        meta._TitleSuffixShort_k__BackingField = Blank(meta._TitleSuffixShort_k__BackingField);
        meta._OverridedSortingTitle_k__BackingField = Blank(meta._OverridedSortingTitle_k__BackingField);
        meta._Arranger_k__BackingField = Blank(meta._Arranger_k__BackingField);
        meta._Lyricist_k__BackingField = Blank(meta._Lyricist_k__BackingField);
        meta._Vocalist_k__BackingField = Blank(meta._Vocalist_k__BackingField);
        meta._Featuring_k__BackingField = Blank(meta._Featuring_k__BackingField);
        meta._Visualizer_k__BackingField = Blank(meta._Visualizer_k__BackingField);
        return meta;
    }

    private static string Blank(string value) => string.IsNullOrEmpty(value) ? value : "";

    /// <summary>차트마다 게임 난이도 키를 정한다. 같은 이름이 게임에 있으면 그것, 없거나 겹치면 레벨 순으로 남은 키.</summary>
    private static void AssignDifficulties(CustomSong custom, List<string> validDifficulties)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unmatched = new List<CustomChart>();
        // 1차: 게임에 존재하는 정확한 난이도 키 먼저 배정
        for (int ci = 0; ci < custom.Charts.Count; ci++)
        {
            var chart = custom.Charts[ci];
            string match = FindExactDifficulty(validDifficulties, chart.Difficulty);
            if (match != null && used.Add(match))
                chart.GameDifficulty = match;
            else
                unmatched.Add(chart);
        }
        // 2차: 없는/중복 난이도는 레벨 오름차순으로 남은 유효 키(easy → hard → over → plus → ...)에 순서대로 배정
        unmatched.Sort(static (a, b) => a.Level.CompareTo(b.Level));
        for (int ui = 0; ui < unmatched.Count; ui++)
        {
            var chart = unmatched[ui];
            string replacement = FindFirstUnusedDifficulty(validDifficulties, used);
            Core.Log.Warning($"[CustomSongs] {custom.Id} 난이도 '{chart.Difficulty}'(Lv{chart.Level})는 게임에 없거나 중복 → '{replacement ?? "없음"}'");
            if (replacement != null) { chart.GameDifficulty = replacement; used.Add(replacement); }
        }
    }

    private static string FindExactDifficulty(List<string> validDifficulties, string target)
    {
        for (int i = 0; i < validDifficulties.Count; i++)
        {
            if (string.Equals(validDifficulties[i], target, StringComparison.OrdinalIgnoreCase))
                return validDifficulties[i];
        }
        return null;
    }

    private static string FindFirstUnusedDifficulty(List<string> validDifficulties, HashSet<string> used)
    {
        for (int i = 0; i < validDifficulties.Count; i++)
        {
            if (!used.Contains(validDifficulties[i])) return validDifficulties[i];
        }
        return null;
    }

    private const string DifficultyKeysHook = "CustomSongs.ReadDifficultyKeys";

    /// <summary>실측 키(2026-10-30). 난이도 카탈로그를 못 읽을 때 쓴다.</summary>
    private static readonly string[] DefaultDifficulties = { "easy", "hard", "over", "plus", "testpattern" };

    private static List<string> ReadValidDifficulties(PatternRepository repository)
    {
        var valid = new List<string>();
        if (!HookGuard.IsDisabled(DifficultyKeysHook))
        {
            try { ReadDifficultyKeysDirect(repository, valid); }
            catch (Exception e)
            {
                HookGuard.Fail(DifficultyKeysHook, e);
                valid.Clear();
                Core.Log.Warning($"[CustomSongs] 난이도 카탈로그 읽기 실패, 기본 난이도 목록 사용: {e.Message}");
            }
        }
        if (valid.Count == 0) valid.AddRange(DefaultDifficulties);
        return valid;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DifficultyKeysHook)]
    private static void ReadDifficultyKeysDirect(PatternRepository repository, List<string> into)
    {
        var data = repository._difficultyCatalog?.Data;
        if (data is null) return;
        for (int i = 0; i < data.Length; i++)
        {
            var key = data[i]?._DifficultyType_k__BackingField;
            if (!string.IsNullOrEmpty(key)) into.Add(key);
        }
    }
}
