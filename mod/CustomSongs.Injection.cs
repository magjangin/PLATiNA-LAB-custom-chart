using System.Text.Json.Nodes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main.Catalog;
using Il2CppPlatinaLab.Main.Catalog.Scheme.Song;
using MelonLoader.Utils;

namespace PLATiNALAB.Mod;

internal static partial class CustomSongs
{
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
        // 123차: 예전에는 첫 곡 첫 차트의 패턴 번호 하나만 찾았다. 그 차트가 남는 난이도 키가 없어(곡당 난이도가 게임 키보다 많음)
        // 주입되지 않았으면, 게임이 커스텀 패턴을 담은 채 목록을 새로 만들 때 "미주입"으로 오판해 나머지 패턴을 한 번 더 넣었다
        // → 등록된 커스텀 패턴 번호 중 하나라도 있으면 주입된 것으로 본다.
        var customIndices = s_byPatternIndex;
        foreach (var p in patterns)
            if (p is not null && !p.WasCollected && customIndices.ContainsKey(p.PatternIndex)) { MarkInjected(patterns.Pointer, patterns.Count); return; } // 이미 주입됨

        // 기반 패턴: 일반 기본곡(lock=none, ESD=default)의 4라인 Easy.
        // 튜토리얼(tutorial_kr, lock=unlisted)을 쓰면 BGA 영상/타임 이벤트에 튜토리얼 안내가 섞여 나온다(실측).
        PatternInfo basePattern = null, fallback = null;
        foreach (var p in patterns)
        {
            if (p is null || p.WasCollected) continue;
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
            if (s is null || s.WasCollected) continue;
            var id = s.Id;
            if (id != null && id.StartsWith(IdPrefix, StringComparison.Ordinal)) into.Add(id);
        }
    }

    private static IntPtr s_injectedList;
    private static int s_injectedCount;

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
            if (p is null || p.WasCollected) continue;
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
        if (p is null || p.WasCollected) return false;
        var s = p.FindSongInfo();
        return s is not null && !s.WasCollected && s.LockTypeString == "none" && s.ESDProduct == "default";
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
        if (infos is null || infos.WasCollected) return;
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
        if (metas is null || metas.WasCollected || metas.ContainsKey(custom.Id)) return;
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
        bool hasBase = baseMeta is not null && !baseMeta.WasCollected;
        if (hasBase) { meta.Genre = baseMeta.Genre; meta.LicensedBy = baseMeta.LicensedBy; }
        meta.Id = custom.Id;
        meta.Title = custom.Title;
        meta.Artist = custom.Artist;
        meta.Composer = custom.Artist;
        meta.BPM = custom.Bpm ?? (hasBase ? baseMeta.BPM : null);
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
}
