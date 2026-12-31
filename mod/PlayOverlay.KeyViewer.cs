using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using Il2CppPlatinaLab.Main;
using Il2CppPlatinaLab.Main.InGame;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PLATiNALAB.Mod;

internal static partial class PlayOverlay
{
    // ================= 키뷰어 =================

    [HarmonyPatch(typeof(PatternPlayer), "ProcessInputEvent")]
    private static class PatternPlayer_ProcessInputEvent_Patch
    {
        private const string Hook = "PatternPlayer.ProcessInputEvent";

        /// <summary>키 입력마다 게임 루프 스레드에서 불린다. 게임 멤버 접근은 HandleInput으로 격리 (HookGuard 설명 참고).</summary>
        private static void Prefix(PatternPlayer __instance, PatternPlayer.InputEvent input)
        {
            if (!InPlay || !ModConfig.EnableKeyViewer || __instance is null || HookGuard.IsDisabled(Hook)) return;
            try { HandleInput(__instance, input); }
            catch (Exception e)
            {
                if (!HookGuard.Fail(Hook, e)) WarnOnce($"[KeyViewer] 입력 처리 오류: {e.Message}");
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining), Guarded("PatternPlayer.ProcessInputEvent")]
        private static void HandleInput(PatternPlayer player, PatternPlayer.InputEvent input)
        {
            if (player.WasCollected) return;
            var ptr = player.Pointer;
            lock (s_keyLock)
            {
                if (s_laneOfKey == null || s_boundPlayer != ptr)
                {
                    var mode = player.LineMode;
                    if (s_laneOfKey == null || s_mode != (int)mode)
                    {
                        if (HookGuard.IsDisabled("PlayOverlay.BindKeys")) return;
                        try { BindKeys(mode); }
                        catch (Exception e)
                        {
                            HookGuard.Fail("PlayOverlay.BindKeys", e);
                            return;
                        }
                    }
                    s_boundPlayer = ptr;
                }
                if (s_laneOfKey != null && s_laneOfKey.TryGetValue(input.KeyCode, out var index) && index < s_pressed.Length)
                    s_pressed[index] = input.IsPressed;
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("PlayOverlay.BindKeys")]
    private static void BindKeys(LineModeType mode)
    {
        var laneOfKey = new Dictionary<ushort, int>();
        var keys = InputStateMachine.GetKeyBindingArray(mode);
        int count = keys is null || keys.WasCollected ? 0 : keys.Length;
        ushort pitch = InputStateMachine.GetPitchKey(mode);
        bool hasPitch = pitch != 0;
        var labels = new string[count + (hasPitch ? 1 : 0)];
        var pressed = new bool[labels.Length];
        for (int i = 0; i < count; i++)
        {
            laneOfKey[keys[i]] = i;
            labels[i] = KeyLabel(keys[i]);
        }
        int pitchIndex = -1;
        if (hasPitch)
        {
            pitchIndex = count;
            laneOfKey[pitch] = count;
            labels[count] = KeyLabel(pitch);
        }
        s_mode = (int)mode;
        s_laneOfKey = laneOfKey;
        s_labels = labels;
        s_pressed = pressed;
        s_pitchIndex = pitchIndex;
        var codes = new StringBuilder();
        for (int i = 0; i < count; i++) codes.Append($"0x{keys[i]:X4} ");
        Core.Log.Msg($"[KeyViewer] {mode} 키: {string.Join(" ", labels)} (코드 {codes}피치 0x{pitch:X4})");
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetKeyNameTextW(int lParam, StringBuilder lpString, int cchSize);

    private static readonly Dictionary<ushort, string> s_keyLabelCache = new();

    /// <summary>RawKeycode → 키 이름. 상위 바이트 0xE0이면 확장키(방향키, 오른쪽 Ctrl 등), 하위 바이트 = 스캔코드. P/Invoke 결과를 캐시한다.</summary>
    private static string KeyLabel(ushort code)
    {
        if (s_keyLabelCache.TryGetValue(code, out var cached)) return cached;
        int scan = code & 0xFF;
        bool extended = (code >> 8) == 0xE0;
        var sb = new StringBuilder(32);
        int len = GetKeyNameTextW((scan << 16) | (extended ? 1 << 24 : 0), sb, sb.Capacity);
        var name = len > 0 ? sb.ToString() : $"{code:X}";
        var label = name switch
        {
            "Space" or "스페이스" => "SPC",
            "Left Shift" or "Shift" => "SFT",
            "Right Shift" => "RSFT",
            "Ctrl" or "Left Ctrl" => "CTL",
            "Right Ctrl" => "RCTL",
            "Alt" => "ALT",
            "Enter" => "ENT",
            "Backspace" => "BS",
            _ => name.Length <= 4 ? name.ToUpperInvariant() : name[..4].ToUpperInvariant(),
        };
        if (s_keyLabelCache.Count >= 256) s_keyLabelCache.Clear();
        s_keyLabelCache[code] = label;
        return label;
    }

    private static void UpdateKeyViewer()
    {
        SnapshotKeyState(out var labels, out int pitchIndex, out int len);
        if (labels.Length == 0 && s_keys.Count == 0) return;

        EnsureKeyWidgets(labels.Length);
        float ks = ModConfig.OverlayScale;
        var layout = (s_screenW, s_screenH, labels, pitchIndex, ks);
        if (!s_keyLayoutValid || s_keyLayout != layout)
            LayoutKeyWidgets(layout, labels, pitchIndex, ks);

        DrawKeyStates(labels.Length, pitchIndex, len);
    }

    private static void SnapshotKeyState(out string[] labels, out int pitchIndex, out int len)
    {
        lock (s_keyLock)
        {
            labels = s_labels;
            pitchIndex = s_pitchIndex;
            len = s_pressed.Length;
            if (len > 0)
            {
                if (s_pressedBuffer.Length != len) s_pressedBuffer = new bool[len];
                Array.Copy(s_pressed, s_pressedBuffer, len);
            }
        }
    }

    private static void EnsureKeyWidgets(int count)
    {
        while (s_keys.Count < count)
        {
            var bg = NewImage(s_keyGroup, $"Key{s_keys.Count}");
            var border = bg.gameObject.AddComponent<Outline>();
            border.effectDistance = Vec2(1f, -1f);
            var label = NewText(bg.transform, "Label", 15);
            var rt = label.rectTransform; // 글자는 칸 전체를 채운다 (한 번만 설정)
            rt.anchorMin = Vec2(0f, 0f); rt.anchorMax = Vec2(1f, 1f); rt.offsetMin = Vec2(0f, 0f); rt.offsetMax = Vec2(0f, 0f);
            label.alignment = TextAlignmentOptions.Center;
            s_keys.Add((bg, border, label));
            s_keyLayoutValid = false;
        }
    }

    // 칸 배치·글자는 화면 크기·배율이나 키 배열(라인 모드)이 바뀔 때만 다시 설정한다
    private static void LayoutKeyWidgets((float screenW, float screenH, string[] labels, int pitchIndex, float scale) layout, string[] labels, int pitchIndex, float ks)
    {
        float boxW = 44f * ks, boxH = 44f * ks, gap = 6f * ks, bottom = 56f * ks;
        float pitchW = boxW * 2f + gap;
        s_keyLayout = layout;
        s_keyLayoutValid = true;
        if (s_keyDrawn.Length != s_keys.Count) s_keyDrawn = new int[s_keys.Count];
        if (s_keyGlow.Length != s_keys.Count) s_keyGlow = new KeyGlow[s_keys.Count];
        else for (int i = 0; i < s_keyGlow.Length; i++) s_keyGlow[i].Reset();
        Array.Fill(s_keyDrawn, -1);
        float totalW = 0;
        for (int i = 0; i < labels.Length; i++) totalW += (i == pitchIndex ? pitchW : boxW) + (i > 0 ? gap : 0);
        float x = (layout.screenW - totalW) / 2f;
        float y = layout.screenH - bottom - boxH;
        for (int i = 0; i < s_keys.Count; i++)
        {
            var (bg, _, text) = s_keys[i];
            if (i >= labels.Length) { bg.gameObject.SetActive(false); continue; }
            bg.gameObject.SetActive(true);
            float w = i == pitchIndex ? pitchW : boxW;
            Place(bg, new Box(x, y, w, boxH));
            bg.sprite = null;
            bg.enabled = true;
            text.text = labels[i];
            text.fontSize = 15f * ks;
            x += w + gap;
        }
    }

    // 밝기 단계가 바뀐 칸만 색을 다시 칠한다 (누르면 바로 켜지고, 떼면 잠깐 남은 빛이 빠진다)
    private static void DrawKeyStates(int labelCount, int pitchIndex, int pressedLen)
    {
        double now = HudMotion.Now();
        for (int i = 0; i < labelCount && i < s_keys.Count; i++)
        {
            int state = s_keyGlow[i].Step(i < pressedLen && s_pressedBuffer[i], now);
            int before = s_keyDrawn[i];
            if (before == state) continue;
            s_keyDrawn[i] = state;
            var (bg, border, text) = s_keys[i];
            bool down = state >= HudMotion.KeySteps;
            Color normal = ModConfig.KeyViewerNormalColor, pressed = i == pitchIndex ? ModConfig.KeyViewerPitchPressedColor : ModConfig.KeyViewerPressedColor;
            bg.color = Rgba(HudMotion.KeyMix(normal.r, pressed.r, state), HudMotion.KeyMix(normal.g, pressed.g, state),
                HudMotion.KeyMix(normal.b, pressed.b, state), HudMotion.KeyMix(normal.a, pressed.a, state));
            if (before >= 0 && down == (before >= HudMotion.KeySteps)) continue; // 테두리·글자는 누름/뗌이 바뀔 때만
            border.effectColor = down ? Rgba(1f, 1f, 1f, 0.95f) : Rgba(1f, 1f, 1f, 0.35f);
            text.color = down ? Rgba(0.05f, 0.05f, 0.05f, 1f) : Rgba(1f, 1f, 1f, 0.9f);
        }
    }

    // ================= 모양 스프라이트 =================

    private static void ClearShapeSpritesIfFull(int reserve = 0)
    {
        if (s_shapeSprites.Count + reserve <= 128) return;
        s_barLayoutValid = false;
        DestroyShapeSprites();
    }

    private static void DestroyShapeSprites()
    {
        if (s_shapeSprites.Count == 0) return;
        foreach (var kvp in s_shapeSprites)
        {
            if (kvp.Value is not null && !kvp.Value.WasCollected)
            {
                try
                {
                    if (kvp.Value.texture is not null && !kvp.Value.texture.WasCollected)
                        UnityEngine.Object.Destroy(kvp.Value.texture);
                    UnityEngine.Object.Destroy(kvp.Value);
                }
                catch { }
            }
        }
        s_shapeSprites.Clear();
    }

    /// <summary>shape: 1 = 알약 캡슐, 2 = 삼각/다이아몬드. 크기별로 캐시.</summary>
    private static Sprite ShapeSprite(int shape, int w, int h)
    {
        if (w < 2 || h < 2 || w > 2048 || h > 2048) return null;
        var key = (shape, w, h);
        if (s_shapeSprites.TryGetValue(key, out var cached))
        {
            if (cached is not null && !cached.WasCollected && cached.texture is not null && !cached.texture.WasCollected)
                return cached;
            if (cached is not null && !cached.WasCollected)
            {
                try { UnityEngine.Object.Destroy(cached); } catch { }
            }
            s_shapeSprites.Remove(key);
        }
        ClearShapeSpritesIfFull();
        Texture2D tex = null;
        try
        {
            tex = new Texture2D(w, h, TextureFormat.ARGB32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                int rowOffset = y * w;
                for (int x = 0; x < w; x++)
                {
                    float d = shape == 1 ? Capsule(x + 0.5f, y + 0.5f, w, h) : Diamond(x + 0.5f, y + 0.5f, w, h);
                    pixels[rowOffset + x] = Rgba(1f, 1f, 1f, Clamp01(0.5f - d)); // 픽셀마다 도는 루프 → Mathf·Color 생성자(IL2CPP) 금지
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            if (sprite is null || sprite.WasCollected)
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            sprite.hideFlags = HideFlags.HideAndDontSave;
            s_shapeSprites[(shape, w, h)] = sprite;
            return sprite;
        }
        catch (Exception e)
        {
            if (tex is not null && !tex.WasCollected)
            {
                try { UnityEngine.Object.Destroy(tex); } catch { }
            }
            WarnOnce($"[JudgmentBar] 모양 텍스처 생성 실패, 사각으로 그림: {e.Message}");
            return null;
        }
    }

    /// <summary>양끝이 반원인 알약 모양까지의 부호 있는 거리.</summary>
    private static float Capsule(float px, float py, int w, int h)
    {
        float r = Math.Min(w, h) / 2f;
        float ax = w >= h ? r : w / 2f, ay = w >= h ? h / 2f : r;
        float bx = w >= h ? w - r : w / 2f, by = w >= h ? h / 2f : h - r;
        float dx = bx - ax, dy = by - ay, lenSq = dx * dx + dy * dy;
        float t = lenSq > 0.0001f ? Clamp01(((px - ax) * dx + (py - ay) * dy) / lenSq) : 0f;
        float ex = px - (ax + t * dx), ey = py - (ay + t * dy);
        return MathF.Sqrt(ex * ex + ey * ey) - r;
    }

    /// <summary>가운데가 가장 넓고 양끝이 뾰족한 다이아몬드까지의 부호 있는 거리.</summary>
    private static float Diamond(float px, float py, int w, int h)
    {
        float hw = w / 2f, hh = h / 2f;
        return (hh * MathF.Abs(px - hw) + hw * MathF.Abs(py - hh) - hw * hh) / MathF.Sqrt(hw * hw + hh * hh);
    }
}
