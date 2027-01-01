using UnityEngine;

namespace PLATiNALAB.Mod;

/// <summary>유니티 객체 정리. 이미 수거됐거나 파괴 중이어도 예외가 밖으로 나가지 않는다.</summary>
internal static class UnityObjects
{
    public static void Destroy(UnityEngine.Object obj)
    {
        if (obj is null || obj.WasCollected) return;
        try { UnityEngine.Object.Destroy(obj); }
        catch { /* 정리 실패로 부르는 쪽(곡 전환·화면 정리)을 멈추지 않는다 */ }
    }

    /// <summary>직접 만든 스프라이트는 텍스처도 우리 것이라 함께 지운다.</summary>
    public static void DestroyWithTexture(Sprite sprite)
    {
        if (sprite is null || sprite.WasCollected) return;
        try { Destroy(sprite.texture); }
        catch { /* 텍스처를 못 읽어도 스프라이트는 지운다 */ }
        Destroy(sprite);
    }
}
