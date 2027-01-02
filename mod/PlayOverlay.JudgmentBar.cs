using System.Text;
using Il2CppInterop.Runtime;
using Il2CppPlatinaLab.Main;
using Il2CppPlatinaLab.Main.InGame.Note;
using Il2CppPlatinaLab.Main.Record;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PLATiNALAB.Mod;

internal static partial class PlayOverlay
{
    // ================= 판정바 =================

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("PlayOverlay.LoadRanges")]
    private static unsafe void LoadRanges()
    {
        try
        {
            var map = Constants.JudgmentTimingMap;
            if (map is null || map.WasCollected) return;
            var text = new StringBuilder();
            var loaded = new float[RangeMs.Length];
            for (int i = 0; i < Judgments.Length; i++)
            {
                var judgment = (JudgmentType)Judgments[i];
                if (!map.ContainsKey(judgment)) continue;
                var tuple = map[judgment];
                if (tuple is null || tuple.WasCollected || tuple.Pointer == IntPtr.Zero) continue;
                var data = (double*)IL2CPP.il2cpp_object_unbox(tuple.Pointer);
                if (data == null) continue;
                double early = data[0], late = data[1];
                text.Append($"{judgment}=({early},{late}) ");
                loaded[i] = (float)Math.Max(Math.Abs(early), Math.Abs(late));
            }
            // 값이 정상적이면 덮어쓰기 (1ms < v < 1000ms, 단조 비감소, NaN/Infinity 차단)
            bool sane = true;
            for (int i = 0; i < loaded.Length; i++)
            {
                if (!(loaded[i] > 1f && loaded[i] < 1000f) || (i > 0 && !(loaded[i - 1] <= loaded[i])))
                {
                    sane = false;
                    break;
                }
            }
            if (sane) Array.Copy(loaded, RangeMs, RangeMs.Length);
            Core.Log.Msg($"[JudgmentBar] 판정 범위: {text}{(sane ? "" : "→ 비정상, 기본값 사용")}");
        }
        catch (Exception e) { Core.Log.Warning($"[JudgmentBar] JudgmentTimingMap 읽기 실패, 기본값 사용: {e.Message}"); }
    }

    private static Color JudgeColor(int j) => j switch
    {
        (int)JudgmentType.PerfectHigh => Rgba(1f, 1f, 1f, 1f),
        (int)JudgmentType.Perfect => Rgba(0.35f, 0.75f, 1f, 1f),
        (int)JudgmentType.Great => Rgba(1f, 0.8f, 0.2f, 1f),
        (int)JudgmentType.Good => Rgba(0.4f, 0.9f, 0.4f, 1f),
        _ => Rgba(1f, 0.3f, 0.4f, 1f),
    };

    private static string JudgeName(int j) => j switch
    {
        (int)JudgmentType.PerfectHigh => "PERFECT HIGH",
        (int)JudgmentType.Perfect => "PERFECT",
        (int)JudgmentType.Great => "GREAT",
        (int)JudgmentType.Good => "GOOD",
        _ => $"JUDGE {j}", // 판정바에는 타이밍 판정만 들어온다 (ProcessJudgeResult에서 Miss·Undefined 제외)
    };

    private static void UpdateJudgmentBar()
    {
        EnsureBarRangesLoaded();
        float screenW = s_screenW, screenH = s_screenH;
        bool vertical = ModConfig.JudgmentBarVertical;
        int trackShape = ModConfig.JudgmentBarShape;
        int rangeShape = ModConfig.JudgmentBarRangeShape == -1 ? trackShape : ModConfig.JudgmentBarRangeShape;
        int sideCode = ModConfig.JudgmentBarSideCode;
        bool right = sideCode == 2;
        float k = ModConfig.OverlayScale; // 4K·HiDPI에서 픽셀 고정 크기가 작아 보이는 문제 대응 (config.txt OverlayScale)
        float maxMs = RangeMs[^1];
        ComputeBarGeometry(screenW, screenH, vertical, sideCode, k, maxMs, out float cx, out float cy, out float barW, out float barH, out float scale);

        var layout = (screenW, screenH, vertical, trackShape, rangeShape, sideCode, k,
            RangeMs[0], RangeMs[1], RangeMs[2], RangeMs[3]);
        bool layoutChanged = !s_barLayoutValid || s_barLayout != layout;
        if (layoutChanged)
            ApplyBarLayout(layout, cx, cy, barW, barH, vertical, trackShape, rangeShape, k, scale);

        // 활성 틱·라벨·미해제 틱 이미지·대기 판정이 모두 없으면 Time.time(IL2CPP 호출)도 건너뛴다 (33·36차)
        if (!layoutChanged && !s_hasPending && s_history.Count == 0 && s_activeTickCount == 0 && !s_labelShown && !s_trendShown && s_glowShown <= 0f) return;

        float now = Time.time;
        if (s_hasPending) DrainPendingHits(now);
        ExpireAndCapHistory(now);
        UpdateTickImages(now, cx, cy, barW, barH, vertical, maxMs, scale, k, layoutChanged);
        UpdateSteadyGlow();
        UpdateOffsetTrend(cx, cy, barW, barH, vertical, right, maxMs, scale, k, layoutChanged);
        UpdateJudgmentLabel(now, cx, cy, barW, barH, vertical, right, k, layoutChanged);
    }

    private static void ComputeBarGeometry(
        float screenW, float screenH, bool vertical, int sideCode, float k, float maxMs,
        out float cx, out float cy, out float barW, out float barH, out float scale)
    {
        barW = (vertical ? 24f : 300f) * k;
        barH = (vertical ? 300f : 24f) * k;
        float edge = 60f * k;
        cx = sideCode == 1 ? (vertical ? edge : edge + barW / 2f)
            : sideCode == 2 ? (vertical ? screenW - edge : screenW - edge - barW / 2f)
            : (vertical ? edge : screenW / 2f);
        cy = screenH / 2f;
        scale = (vertical ? barH / 2f : barW / 2f) / maxMs;
    }

    private static void EnsureBarRangesLoaded()
    {
        if (s_rangeLoaded) return;
        s_rangeLoaded = true;
        if (HookGuard.IsDisabled("PlayOverlay.LoadRanges")) return;
        try { LoadRanges(); }
        catch (Exception e) { HookGuard.Fail("PlayOverlay.LoadRanges", e); }
    }

    private static void ApplyBarLayout(
        (float screenW, float screenH, bool vertical, int trackShape, int rangeShape, int sideCode, float scale, float r0, float r1, float r2, float r3) layout,
        float cx, float cy, float barW, float barH, bool vertical, int trackShape, int rangeShape, float k, float scale)
    {
        ClearShapeSpritesIfFull(4);
        s_barLayout = layout;
        s_barLayoutValid = true;
        s_label.fontSize = 16f * k;
        s_labelShadow.fontSize = 16f * k;
        SetRect(s_track, new Box(cx - barW / 2f, cy - barH / 2f, barW, barH), Rgba(0.08f, 0.08f, 0.08f, 0.65f), trackShape);
        SetRange(s_ranges[0], cx, cy, barW, barH, vertical, RangeMs[2] * 2f * scale, Rgba(0.65f, 0.55f, 0.12f, 0.18f), rangeShape); // GREAT
        SetRange(s_ranges[1], cx, cy, barW, barH, vertical, RangeMs[1] * 2f * scale, Rgba(0.30f, 0.60f, 0.90f, 0.22f), rangeShape); // PERFECT
        SetRange(s_ranges[2], cx, cy, barW, barH, vertical, RangeMs[0] * 2f * scale, Rgba(0.85f, 0.85f, 0.85f, 0.28f), rangeShape); // PERFECT HIGH
        float glowW = SteadyGlow.Width * k;
        Place(s_glowImage, vertical ? new Box(cx - barW / 2f, cy - glowW / 2f, barW, glowW) : new Box(cx - glowW / 2f, cy - barH / 2f, glowW, barH));
        SetRect(s_center, vertical ? new Box(cx - barW / 2f - 2f, cy - 1f, barW + 4f, 2f) : new Box(cx - 1f, cy - barH / 2f - 2f, 2f, barH + 4f), White);
    }

    private static void DrainPendingHits(float now)
    {
        lock (s_lock)
        {
            while (s_pending.TryDequeue(out var p))
            {
                var h = p; h.Time = now;
                s_history.Add(h);
                double hitAt = HudMotion.Now();
                s_trend.Add(h.OffsetMs, hitAt);
                s_glow.Add(h.Judgment == Judgments[0], hitAt);
                s_last = h;
                s_hitVersion++;
                s_historyVersion++;
            }
            s_hasPending = false;
        }
    }

    private static void ExpireAndCapHistory(float now)
    {
        // 기록은 시간순으로 쌓이므로 만료된 것은 앞쪽에 몰려 있다 (예전 RemoveAll 람다는 매 프레임 클로저를 할당했다)
        int expired = 0;
        while (expired < s_history.Count && now - s_history[expired].Time > Duration) expired++;
        if (expired > 0)
        {
            if (expired >= s_history.Count) s_history.Clear();
            else s_history.RemoveRange(0, expired);
            s_historyVersion++;
        }

        const int MaxVisibleTicks = 32;
        if (s_history.Count > MaxVisibleTicks)
        {
            s_history.RemoveRange(0, s_history.Count - MaxVisibleTicks);
            s_historyVersion++;
        }
    }

    private static void UpdateTickImages(float now, float cx, float cy, float barW, float barH, bool vertical, float maxMs, float scale, float k, bool layoutChanged)
    {
        int activeCount = s_history.Count;
        if (s_ticks.Count < activeCount)
        {
            while (s_ticks.Count < activeCount)
            {
                s_ticks.Add(NewImage(s_barGroup, $"Tick{s_ticks.Count}"));
                s_tickEnabled.Add(true); // AddComponent<Image> 기본값
                s_tickPopped.Add(false);
            }
            s_labelShadow.transform.SetAsLastSibling(); // 새 틱이 글자·그림자를 덮지 않게
            s_label.transform.SetAsLastSibling();
            s_ticksPlacedVersion = -1;
        }
        // 틱 위치는 판정이 들어오거나 만료되거나 배치가 바뀔 때만 다시 잡는다. 매 프레임은 투명도(색)만 바꾼다.
        bool placeTicks = layoutChanged || s_ticksPlacedVersion != s_historyVersion;
        s_ticksPlacedVersion = s_historyVersion;
        for (int i = 0; i < s_ticks.Count; i++)
        {
            if (i >= activeCount)
            {
                if (s_tickEnabled[i]) { s_ticks[i].enabled = false; s_tickEnabled[i] = false; }
                continue;
            }
            var tick = s_ticks[i];
            // 최근 틱 우선 표시 (오래된 틱은 자동 가려짐)
            var t = s_history[s_history.Count - activeCount + i];
            // 방금 난 판정은 잠깐 밝고 길게 보인다. 위치(오차)는 그대로이고, 길이가 바뀌는 틱만 다시 놓는다.
            float age = now - t.Time, pop = HudMotion.Pop(age);
            if (placeTicks || pop > 0f || s_tickPopped[i])
            {
                s_tickPopped[i] = pop > 0f;
                float ms = Math.Clamp(t.OffsetMs, -maxMs, maxMs), extend = 1f + HudMotion.PopLength * pop * k;
                Place(tick, vertical
                    ? new Box(cx - barW / 2f - extend, cy - ms * scale - 1f, barW + extend * 2f, 2f)  // 위 = FAST
                    : new Box(cx + ms * scale - 1f, cy - barH / 2f - extend, 2f, barH + extend * 2f)); // 오른쪽 = FAST
            }
            tick.color = Highlight(JudgeColor(t.Judgment), Clamp01(1f - age / Duration) * 0.9f, pop); // 틱은 스프라이트 없는 사각형 (NewImage 기본값)
            if (!s_tickEnabled[i]) { tick.enabled = true; s_tickEnabled[i] = true; }
        }
        s_activeTickCount = activeCount;
    }

    private static void UpdateSteadyGlow()
    {
        // 정확한 판정이 이어지면 기준선 뒤가 은은하게 밝아진다. 눈에 띄게 달라질 때만 다시 칠한다(IL2CPP 호출 절약).
        float glowAlpha = s_glow.Step(HudMotion.Now());
        if (glowAlpha == s_glowShown || (glowAlpha > 0f && s_glowShown > 0f && MathF.Abs(glowAlpha - s_glowShown) <= 0.004f)) return;
        if (glowAlpha > 0f) s_glowImage.color = Highlight(JudgeColor(Judgments[1]), glowAlpha, 0.5f); // 최고 등급은 흰색이라 기준선과 구분되게 그다음 등급의 파랑
        if (glowAlpha > 0f != s_glowShown > 0f) s_glowImage.enabled = glowAlpha > 0f;
        s_glowShown = glowAlpha;
    }

    private static void UpdateOffsetTrend(float cx, float cy, float barW, float barH, bool vertical, bool right, float maxMs, float scale, float k, bool layoutChanged)
    {
        // 최근 판정 평균: 라벨 반대쪽 가장자리에서 부드럽게 따라간다
        float trendAlpha = s_trend.Step(HudMotion.Now(), out float trendMs);
        if (trendAlpha > 0f)
        {
            float tight = s_trend.Tightness;
            if (layoutChanged || !s_trendShown || MathF.Abs(trendMs - s_trendLastMs) > 0.01f)
            {
                ComputeTrendBoxes(cx, cy, barW, barH, vertical, right, trendMs, maxMs, scale, k, out var edgeBox, out var markBox);
                Place(s_trendEdge, edgeBox);
                Place(s_trendMark, markBox);
                s_trendLastMs = trendMs;
            }
            if (!s_trendShown || MathF.Abs(trendAlpha - s_trendLastAlpha) > 0.004f || MathF.Abs(tight - s_trendLastTight) > 0.004f)
            {
                s_trendEdge.color = Rgba(0f, 0f, 0f, trendAlpha * (0.45f + 0.25f * tight));
                s_trendMark.color = Rgba(1f, 1f, 1f, trendAlpha * (0.6f + 0.35f * tight));
                s_trendLastAlpha = trendAlpha;
                s_trendLastTight = tight;
            }
        }
        else if (s_trendShown)
        {
            s_trendLastAlpha = -1f;
        }
        if (trendAlpha > 0f != s_trendShown) { s_trendShown = !s_trendShown; s_trendMark.enabled = s_trendEdge.enabled = s_trendShown; }
    }

    private static void ComputeTrendBoxes(
        float cx, float cy, float barW, float barH, bool vertical, bool right,
        float trendMs, float maxMs, float scale, float k,
        out Box edgeBox, out Box markBox)
    {
        float along = Math.Clamp(trendMs, -maxMs, maxMs) * scale;
        float length = OffsetTrend.MarkLength * k, width = OffsetTrend.MarkWidth * k, away = OffsetTrend.MarkGap * k;
        float markX = vertical ? (right ? cx + barW / 2f + away : cx - barW / 2f - away - length) : cx + along - width / 2f;
        float markY = vertical ? cy - along - width / 2f : cy + barH / 2f + away;
        float w = vertical ? length : width, h = vertical ? width : length, rim = OffsetTrend.MarkEdge * k;
        edgeBox = new Box(markX - rim, markY - rim, w + 2f * rim, h + 2f * rim);
        markBox = new Box(markX, markY, w, h);
    }

    private static void UpdateJudgmentLabel(float now, float cx, float cy, float barW, float barH, bool vertical, bool right, float k, bool layoutChanged)
    {
        if (s_last is HitTick last && now - last.Time < Duration)
        {
            // 글자·위치는 새 판정이 들어오거나 배치가 바뀔 때만 다시 설정한다. 매 프레임은 투명도만 바꾼다.
            if (s_labelVersion != s_hitVersion || layoutChanged)
            {
                s_labelVersion = s_hitVersion;
                // 60차: ±0.05ms 미만(표시 0.0)은 FAST가 아니라 JUST로 (예전에는 "+0.0 ms (FAST)")
                float displayMs = MathF.Abs(last.OffsetMs) < 0.05f ? 0f : last.OffsetMs;
                string text = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{(displayMs > 0 ? "+" : "")}{displayMs:F1} ms · {JudgeName(last.Judgment)} ({(displayMs > 0 ? "FAST" : displayMs < 0 ? "SLOW" : "JUST")})");
                bool labelLeft = vertical && right;
                float labelW = 320f * k, labelH = 24f * k;
                var rect = vertical
                    ? (labelLeft ? new Box(cx - barW / 2f - 10f * k - labelW, cy - labelH / 2f, labelW, labelH) : new Box(cx + barW / 2f + 10f * k, cy - labelH / 2f, labelW, labelH))
                    : new Box(cx - 90f * k, cy - barH / 2f - 28f * k, labelW, labelH);
                var align = labelLeft ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                SetText(s_labelShadow, new Box(rect.X + 1.5f, rect.Y + 1.5f, rect.W, rect.H), text, align);
                SetText(s_label, rect, text, align);
                s_labelShown = true;
            }
            float sinceLast = now - last.Time, alpha = Clamp01(1f - sinceLast / Duration);
            s_labelShadow.color = Rgba(0f, 0f, 0f, alpha * 0.8f);
            s_label.color = Highlight(JudgeColor(last.Judgment), alpha, HudMotion.Pop(sinceLast));
        }
        else if (s_labelShown)
        {
            s_labelShown = false;
            s_label.enabled = false;
            s_labelShadow.enabled = false;
            s_labelVersion = -1; // 다시 나타날 때 글자를 새로 설정
        }
    }

    /// <summary>등급 색에 pop(1 → 0)만큼 흰빛을 섞는다.</summary>
    private static Color Highlight(Color c, float alpha, float pop)
        => Rgba(HudMotion.Whiten(c.r, pop), HudMotion.Whiten(c.g, pop), HudMotion.Whiten(c.b, pop), alpha);

    private static void SetRange(Image img, float cx, float cy, float barW, float barH, bool vertical, float size, Color color, int shape)
    {
        SetRect(img, vertical
            ? new Box(cx - barW / 2f + 1f, cy - size / 2f, barW - 2f, size)
            : new Box(cx - size / 2f, cy - barH / 2f + 1f, size, barH - 2f), color, shape);
    }

    private static void SetText(TextMeshProUGUI t, Box r, string text, TextAlignmentOptions align)
    {
        Place(t, r);
        t.text = text;
        t.alignment = align;
        t.enabled = true;
    }
}
