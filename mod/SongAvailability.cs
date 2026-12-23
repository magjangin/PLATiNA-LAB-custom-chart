using HarmonyLib;
using Il2CppPlatinaLab.Main.Catalog;
using Il2CppPlatinaLab.Main.Endpoint.Model;

namespace PLATiNALAB.Mod;

/// <summary>
/// 곡 보유·해금 상태가 게임에 들어오는 유일한 지점 (빌드 27621406부터). 서버의 보유 곡 사전(GetUserSongsV3)을 받아 SongService가
/// 곡마다 상태를 만들고, 선곡 화면은 여기 없는 곡을 아예 목록에 올리지 않는다(Song.IsListed).
/// - 커스텀 곡: 사전에 "사용 가능·보유" 항목을 더한다.
/// - 공식 곡(온라인): 게임이 받은 값을 그대로 두고 <see cref="SongOwnership"/>에 기록만 한다.
/// - 공식 곡(오프라인): <see cref="SongOwnership.ApplyOffline"/>이 기록으로 만든 사전으로 이 메서드를 직접 부른다.
/// 예전 빌드는 SongInfo의 판정 게터 5개를 곡마다 후킹해야 했다.
/// </summary>
[HarmonyPatch(typeof(SongService), nameof(SongService.ApplyUserSongs))]
internal static class SongService_ApplyUserSongs_Patch
{
    private const string Hook = "SongService.ApplyUserSongs";

    private static void Prefix(Il2CppSystem.Collections.Generic.IReadOnlyDictionary<string, UserSongCatalogItem> userSongs)
    {
        if (userSongs is null || HookGuard.IsDisabled(Hook)) return;
        try { Process(userSongs); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e, required: true)) Core.Log.Error($"[Ownership] 보유 곡 처리 실패: {e}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook, required: true)]
    private static void Process(Il2CppSystem.Collections.Generic.IReadOnlyDictionary<string, UserSongCatalogItem> userSongs)
    {
        var map = userSongs.TryCast<Il2CppSystem.Collections.Generic.Dictionary<string, UserSongCatalogItem>>();
        if (map is null)
        {
            Core.Log.Error("[Ownership] 보유 곡 사전의 형식이 바뀌어 커스텀 곡을 넣지 못했습니다 (커스텀 곡이 목록에 나오지 않음)");
            return;
        }
        if (!Offline.Enabled)
        {
            foreach (var pair in map)
            {
                var item = pair.Value;
                if (item is not null) SongOwnership.Record(pair.Key, item._IsESDAvailable_k__BackingField, item._IsUserOwned_k__BackingField);
            }
        }
        if (!ModHealth.CustomSongsAllowed) return;
        int added = 0;
        foreach (var song in CustomSongs.All)
        {
            if (map.ContainsKey(song.Id)) continue;
            map.Add(song.Id, SongOwnership.CreateItem(esdAvailable: true, userOwned: true));
            added++;
        }
        if (added > 0) Core.Log.Msg($"[Ownership] 보유 곡 사전에 커스텀 곡 {added}개 추가 (전체 {map.Count}개)");
    }
}
