using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppPlatinaLab.DataModel.SongCategory;
using Il2CppPlatinaLab.Main.Catalog;
using Il2CppPlatinaLab.Main.Select.Category.Scheme;

namespace PLATiNALAB.Mod;

/// <summary>
/// 게임이 카탈로그를 모두 불러온 뒤 곡·패턴 색인을 만들기 직전. 여기서 커스텀 곡을 카탈로그에 넣으면 (CustomSongs.Inject)
/// 색인·정렬·카테고리·기록 조회가 전부 게임 원본 경로로 커스텀 곡을 다룬다.
/// </summary>
[HarmonyPatch(typeof(PatternRepository), nameof(PatternRepository.BuildPatterns))]
internal static class PatternRepository_BuildPatterns_Patch
{
    private static void Prefix(PatternRepository __instance)
    {
        CustomSongs.InjectGuarded(__instance);
        SongOwnership.ApplyOffline(); // 오프라인 모드: 공식 곡 목록을 알게 된 시점에 보유 상태를 (다시) 채운다
    }
}

/// <summary>
/// 카테고리 목록을 만들기 직전에 "custom" 태그 카테고리를 제공 목록에 넣는다. 곡 거르기·정렬·표시는 게임의 Tag 카테고리 경로를 그대로 탄다.
/// </summary>
[HarmonyPatch(typeof(SongListCategoryDataManager), nameof(SongListCategoryDataManager.CreateCaches))]
internal static class SongListCategoryDataManager_CreateCaches_Patch
{
    private const string Hook = "SongListCategoryDataManager.CreateCaches";
    private const int ProviderId = 990000;

    private static void Prefix(SongListCategoryDataManager __instance)
    {
        // 커스텀 곡이 들어가지 않았으면 빈 카테고리도 만들지 않는다
        if (__instance is null || !CustomSongs.Injected || !ModHealth.CustomSongsAllowed || HookGuard.IsDisabled(Hook)) return;
        try { AddCategory(__instance); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e)) Core.Log.Error($"[CustomSongs] 카테고리 추가 실패: {e}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void AddCategory(SongListCategoryDataManager manager)
    {
        var providers = manager.CategoryProviders;
        if (providers is null || providers.WasCollected) return;
        var keys = new List<string>();
        foreach (var p in providers)
        {
            if (p is null || p.WasCollected) continue;
            if (p.Key == CustomSongs.CategoryTag) return; // 제공 목록은 실행 내내 유지된다 → 한 번만
            keys.Add(p.Key);
        }
        providers.Add(new SongListCategoryProviderInfo(ProviderId, CustomSongs.CategoryTag, CategoryType.Tag, CustomSongs.CategoryTag));
        Core.Log.Msg($"[CustomSongs] 카테고리 '{CustomSongs.CategoryTag}' 추가 (기존 {keys.Count}개: {string.Join(", ", keys)})");
    }
}

/// <summary>
/// 카테고리 UI(탭 버튼, 선곡 화면 상단 라벨 등)는 SongCategoryResourceCollection.GetDataSet(key)의 리소스 세트로 그려진다.
/// custom은 세트가 없어 상단 라벨이 흰 판(스프라이트 없는 Image)으로 나왔다(실측).
/// ALL 카테고리 세트에서 배경/색을 빌리고 이름 칸들은 RenderType.Text + DisplayedName "CUSTOM"으로 만든 세트를 돌려줘
/// 게임 자체 경로로 다른 카테고리와 같은 모양으로 그리게 한다.
/// </summary>
[HarmonyPatch(typeof(SongCategoryResourceCollection), nameof(SongCategoryResourceCollection.GetDataSet))]
internal static class SongCategoryResourceCollection_GetDataSet_Patch
{
    private const string Hook = "SongCategoryResourceCollection.GetDataSet";
    private const string DonorKey = "all";
    private const string DisplayedName = "CUSTOM";
    private static SongCategoryResourceDataSet s_dataSet;

    /// <summary>
    /// 기증 세트("all") 없이 만든 세트를 다시 만들어 볼 횟수·간격 (46차). 카테고리 UI가 "all" 리소스보다 먼저 그려지면
    /// 배경·색이 빈 세트가 만들어지는데, 예전에는 그 세트를 실행 내내 캐시해 custom 라벨이 끝까지 빈 판으로 남았다.
    /// </summary>
    private const int MaxDonorRetries = 5;
    private const long DonorRetryIntervalMs = 2_000;
    private static bool s_hasDonor;
    private static int s_donorRetries;
    private static long s_nextDonorRetryAt;
    private static bool s_lastCreateHadDonor;

    private static void Postfix(SongCategoryResourceCollection __instance, string categoryKey, ref SongCategoryResourceDataSet __result)
    {
        // 카테고리 UI를 그릴 때마다 모든 카테고리 키로 불린다. 문자열 비교(관리 코드)를 먼저 해서
        // custom이 아닌 대부분의 호출은 Unity Object의 == null(IL2CPP 호출) 없이 끝낸다.
        if (categoryKey != CustomSongs.CategoryTag || __instance is null || __instance.WasCollected || HookGuard.IsDisabled(Hook)) return;
        try
        {
            bool retryDonor = !s_hasDonor && s_dataSet is not null && s_donorRetries < MaxDonorRetries
                              && Environment.TickCount64 >= s_nextDonorRetryAt;
            if (s_dataSet is null || s_dataSet.WasCollected || retryDonor)
            {
                s_lastCreateHadDonor = false;
                var created = CreateOrFallback(__instance);
                if (created is not null)
                {
                    if (s_dataSet is not null && !s_dataSet.WasCollected && !ReferenceEquals(s_dataSet, created))
                        UnityObjects.Destroy(s_dataSet);
                    s_dataSet = created;
                    s_hasDonor = s_lastCreateHadDonor;
                    if (!s_hasDonor)
                    {
                        s_donorRetries++;
                        s_nextDonorRetryAt = Environment.TickCount64 + DonorRetryIntervalMs;
                    }
                }
            }
            if (s_dataSet is not null && !s_dataSet.WasCollected) __result = s_dataSet;
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e)) Core.Log.Error($"[CustomSongs] custom 카테고리 리소스 생성 실패: {e}");
        }
    }

    private const string CreateDirectHook = "SongCategoryResourceCollection.CreateDirect";
    private const string CreateFallbackHook = "SongCategoryResourceCollection.CreateFallback";

    private static SongCategoryResourceDataSet CreateOrFallback(SongCategoryResourceCollection collection)
    {
        if (!HookGuard.IsDisabled(CreateDirectHook))
        {
            try
            {
                return Create(collection);
            }
            catch (Exception e)
            {
                HookGuard.Fail(CreateDirectHook, e);
            }
        }
        if (HookGuard.IsDisabled(CreateFallbackHook)) return null;
        try
        {
            return CreateFallback(collection);
        }
        catch (Exception e)
        {
            HookGuard.Fail(CreateFallbackHook, e);
            return null;
        }
    }

    // Create 실패 시 GetDataSet 훅 전체가 아니라 CreateDirect만 꺼서 리플렉션 폴백(CreateFallback)에 도달하게 한다.
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CreateDirectHook)]
    private static SongCategoryResourceDataSet Create(SongCategoryResourceCollection collection)
    {
        var donor = collection.GetDataSet(DonorKey);
        if ((donor is null || donor.WasCollected) && collection._categoryResourceDataSet is not null && !collection._categoryResourceDataSet.WasCollected && collection._categoryResourceDataSet.Length > 0)
            donor = collection._categoryResourceDataSet[0];

        var rawDs = UnityEngine.ScriptableObject.CreateInstance(Il2CppType.Of<SongCategoryResourceDataSet>());
        if (rawDs is null || rawDs.WasCollected) return null;
        var ds = rawDs.Cast<SongCategoryResourceDataSet>();
        if (ds is null || ds.WasCollected) return null;
        ds.hideFlags = UnityEngine.HideFlags.DontUnloadUnusedAsset;
        ds._categoryKey = CustomSongs.CategoryTag;
        ds._displayedName = DisplayedName;
        bool hasDonor = donor is not null && !donor.WasCollected;
        if (hasDonor)
        {
            s_lastCreateHadDonor = true;
            ds._carouselBackground = donor._carouselBackground;
            ds._detailFocusBackground = donor._detailFocusBackground;
            ds._categoryColor = donor._categoryColor;
        }
        ds._songBanner = TextResource();
        ds._smallLabel = TextResource();
        ds._booth = TextResource();
        ds._eyeCatchV1 = TextResource();
        ds._detailBanner = TextResource();
        Core.Log.Msg($"[CustomSongs] custom 카테고리 리소스 세트 생성 (배경/색 차용: {(hasDonor ? donor._categoryKey : "없음")})");
        return ds;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CreateFallbackHook)]
    private static SongCategoryResourceDataSet CreateFallback(SongCategoryResourceCollection collection)
    {
        var donor = collection.GetDataSet(DonorKey);
        if ((donor is null || donor.WasCollected) && collection._categoryResourceDataSet is not null && !collection._categoryResourceDataSet.WasCollected && collection._categoryResourceDataSet.Length > 0)
            donor = collection._categoryResourceDataSet[0];
        var rawDs = UnityEngine.ScriptableObject.CreateInstance(Il2CppType.Of<SongCategoryResourceDataSet>());
        if (rawDs is null || rawDs.WasCollected) return null;
        var ds = rawDs.Cast<SongCategoryResourceDataSet>();
        if (ds is null || ds.WasCollected) return null;
        ds.hideFlags = UnityEngine.HideFlags.DontUnloadUnusedAsset;
        UpdateResilience.SafeSetFieldOrProperty(ds, "categoryKey", CustomSongs.CategoryTag);
        UpdateResilience.SafeSetFieldOrProperty(ds, "displayedName", DisplayedName);
        if (donor is not null && !donor.WasCollected)
        {
            s_lastCreateHadDonor = true;
            // 이름을 호출부에 문자열 상수로 두어야 하네스 [Reflect]가 정적 타입과 함께 검증한다 (배열 순회는 검증 불가)
            CopyMember(donor, ds, "carouselBackground");
            CopyMember(donor, ds, "detailFocusBackground");
            CopyMember(donor, ds, "categoryColor");
        }
        AssignTextResources(ds);
        Core.Log.Msg("[CustomSongs] custom 카테고리 리소스 세트 리플렉션 폴백 생성");
        return ds;
    }

    /// <summary>멤버 하나를 못 넣어도 나머지는 계속 넣는다. 그 칸의 글자만 비므로 이유를 로그에 남긴다.</summary>
    private static void TryAssign(Action assign, string member)
    {
        try { assign(); }
        catch (Exception e) { Core.Log.Warning($"[CustomSongs] custom 카테고리 글자 '{member}' 지정 실패: {(e.InnerException ?? e).Message}"); }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CreateFallbackHook)]
    private static void AssignTextResources(SongCategoryResourceDataSet ds)
    {
        const System.Reflection.BindingFlags flags =
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var resType = typeof(CategoryResource);
        foreach (var p in typeof(SongCategoryResourceDataSet).GetProperties(flags))
        {
            if (p.CanWrite && p.PropertyType == resType)
            {
                var tr = TextResource();
                if (tr is not null) TryAssign(() => p.SetValue(ds, tr), p.Name);
            }
        }
        foreach (var f in typeof(SongCategoryResourceDataSet).GetFields(flags))
        {
            if (f.FieldType == resType)
            {
                var tr = TextResource();
                if (tr is not null) TryAssign(() => f.SetValue(ds, tr), f.Name);
            }
        }
    }

    /// <summary>기증 세트의 멤버를 이름으로 복사 (하네스 [Reflect]는 이 메서드를 이름 전달 래퍼로 인식해 호출부 문자열을 검증한다).</summary>
    private static void CopyMember(object donor, object target, string memberName)
    {
        var v = UpdateResilience.SafeGetFieldOrProperty<object>(donor, memberName);
        if (v != null) UpdateResilience.SafeSetFieldOrProperty(target, memberName, v);
    }

    private const string TextResourceHook = "SongCategoryResourceCollection.TextResource";
    private const string SetTextRenderTypeDirectHook = "SongCategoryResourceCollection.SetTextRenderTypeDirect";

    private static CategoryResource TextResource()
    {
        if (HookGuard.IsDisabled(TextResourceHook)) return null;
        try { return CreateTextResourceDirect(); }
        catch (Exception e)
        {
            HookGuard.Fail(TextResourceHook, e);
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(TextResourceHook)]
    private static CategoryResource CreateTextResourceDirect()
    {
        var r = new CategoryResource();
        if (!HookGuard.IsDisabled(SetTextRenderTypeDirectHook))
        {
            try { SetTextRenderTypeDirect(r); return r; }
            catch (Exception e) { HookGuard.Fail(SetTextRenderTypeDirectHook, e); }
        }
        UpdateResilience.SafeSetFieldOrProperty(r, "resourceRenderType", CategoryResource.RenderType.Text);
        return r;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(SetTextRenderTypeDirectHook)]
    private static void SetTextRenderTypeDirect(CategoryResource r) =>
        r._resourceRenderType = CategoryResource.RenderType.Text;
}
