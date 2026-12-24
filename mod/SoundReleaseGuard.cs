using HarmonyLib;
using Il2CppHighendGames.HEAudio;

namespace PLATiNALAB.Mod;

/// <summary>
/// 게임이 같은 음원을 두 번 해제해 다른 소리가 꺼지는 것을 막는다 (게임 원본 결함, 빌드 27621406에서 2026-12-24 실측).
///
/// 결과 화면에서 「다시 하기」를 누르면 <c>ResultDirector.CallRetry</c>가 결과 화면 음악을 <c>BGMPlayer.Dispose</c>로 해제하고,
/// 약 1초 뒤 장면이 내려가면서 <c>BGMPlayer.OnDestroy</c>가 같은 <c>SoundData</c>를 또 해제한다. FMOD의 음원 핸들은 곧바로
/// 다시 쓰이는 주소라, 두 번째 해제가 그 사이 같은 자리에 잡힌 로딩 효과음을 놓아 버린다. 그 자리를 다시 곡 음원이 받으면
/// 로딩 화면이 뒷정리로 자기 효과음을 해제할 때 곡 음원이 꺼진다 → 다시 하기 뒤 가끔 영상·노트는 멀쩡한데 음악만 안 나온다.
/// 공식 곡에서도 생기므로 곡을 가리지 않는다. 한 번 해제한 음원의 핸들을 비워 두고, 빈 음원의 해제는 건너뛴다.
/// </summary>
[HarmonyPatch(typeof(SoundData), nameof(SoundData.Dispose))]
internal static class SoundData_Dispose_Patch
{
    private const string Hook = "SoundData.Dispose";
    private static bool s_reported;

    private static bool Prefix(SoundData __instance)
    {
        if (HookGuard.IsDisabled(Hook) || __instance is null) return true;
        try
        {
            if (!IsReleased(__instance)) return true;
            if (!s_reported)
            {
                s_reported = true;
                Core.Log.Msg("[Sound] 게임이 이미 해제한 음원을 또 해제하려 해 막았습니다 (다른 소리가 꺼지는 것 방지, 이후 같은 안내는 생략)");
            }
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e);
            return true;
        }
    }

    private static void Postfix(SoundData __instance)
    {
        if (HookGuard.IsDisabled(Hook) || __instance is null) return;
        try { ForgetHandle(__instance); }
        catch (Exception e) { HookGuard.Fail(Hook, e); }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static bool IsReleased(SoundData sound) => !sound.WasCollected && sound._sound.handle == IntPtr.Zero;

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void ForgetHandle(SoundData sound)
    {
        if (!sound.WasCollected) sound._sound = default;
    }
}
