using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main.InGame.Section;
using Il2CppPlatinaLab.Main.PatternData;

namespace PLATiNALAB.Mod;

/// <summary>
/// 커스텀 패턴의 구간 정보를 게임의 구간 표(SectionCache, 패턴 번호 → 구간 배열)에 넣는다.
/// 선곡 화면의 구간 막대, 구간 상세 창, 결과 화면이 모두 이 표를 읽는다. 결과 화면(ResultRecordViewPropagator)은 표에 없는 패턴이면
/// null 배열을 그대로 읽다가 예외로 멈춰 검은 화면이 된다 (2026-12-23 빌드 27621406 실측).
/// </summary>
internal static class CustomSections
{
    private const string Hook = "SectionCache.Init";

    /// <summary>공식 곡의 구간 수 (기반 패턴에서 읽음). 커스텀 차트도 이 수에 맞춘다.</summary>
    public static int RequiredCount => Volatile.Read(ref s_requiredCount);
    private static int s_requiredCount = SectionLayout.DefaultCount;

    /// <summary>게임이 구간 표를 처음 읽어 들인 직후 (실행 중 한 번). 이때 커스텀 패턴 자리를 모두 만든다.</summary>
    [HarmonyPatch(typeof(SectionCache), nameof(SectionCache.Init))]
    private static class SectionCache_Init_Patch
    {
        private static void Postfix()
        {
            if (!CustomSongs.Injected || HookGuard.IsDisabled(Hook)) return;
            try { RegisterAll(); }
            catch (Exception e)
            {
                if (!HookGuard.Fail(Hook, e, required: true)) Core.Log.Error($"[CustomSongs] 구간 정보 등록 실패 (결과 화면이 멈출 수 있음): {e}");
            }
        }
    }

    /// <summary>결과 화면으로 넘어가기 직전: 방금 플레이한 차트의 실제 구간으로 바꾼다. 표가 아직 없으면 만들어질 때 RegisterAll이 넣는다.</summary>
    public static void RegisterPlayed(CustomChart chart)
    {
        if (chart == null || HookGuard.IsDisabled(Hook)) return;
        try { Register(chart); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e, required: true)) Core.Log.Warning($"[CustomSongs] 구간 정보 갱신 실패: {e.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook, required: true)]
    private static void RegisterAll()
    {
        var table = SectionCache.s_sectionCacheDict;
        if (table is null || table.WasCollected) return;
        if (table.TryGetValue(CustomSongs.BasePatternId, out var official) && official is not null && official.Length > 0)
            Volatile.Write(ref s_requiredCount, official.Length);
        int count = 0;
        foreach (var song in CustomSongs.All)
            foreach (var chart in song.Charts)
            {
                if (chart.GameDifficulty == null) continue;
                Register(chart);
                count++;
            }
        Core.Log.Msg($"[CustomSongs] 구간 정보 {count}개 패턴 등록 (공식 곡 구간 수 {RequiredCount}개)");
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook, required: true)]
    private static void Register(CustomChart chart)
    {
        var table = SectionCache.s_sectionCacheDict;
        if (table is null || table.WasCollected) return;
        var sections = chart.Sections;
        if (sections == null || sections.Count < RequiredCount) sections = SectionLayout.Equal(RequiredCount);
        var array = new Il2CppStructArray<SectionCache.SectionStruct>(sections.Count);
        for (int i = 0; i < sections.Count; i++)
        {
            // enum 숫자가 바뀌어도 맞도록 이름으로 찾는다. 게임에 없는 이름이면 기본 이름(NOTES)
            if (!Enum.TryParse(sections[i].Name, true, out SectionType type) && !Enum.TryParse(SectionLayout.DefaultName, true, out type)) type = default;
            // 게임 표의 시간은 밀리초 (실측: 기반 패턴 마지막 구간 끝 133076.797)
            array[i] = new SectionCache.SectionStruct { SectionType = type, StartTime = sections[i].Start * 1000, EndTime = sections[i].End * 1000, Index = i };
        }
        table[chart.PatternIndex] = array;
    }
}
