using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppPlatinaLab.Main;
using Il2CppPlatinaLab.Main.InGame;
using Il2CppPlatinaLab.Main.InGame.Note;
using Il2CppPlatinaLab.Main.Record;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PLATiNALAB.Mod;

/// <summary>
/// 판정바 + 키뷰어 (sxtg2 JudgmentBarFeature / KeyViewerFeature 포팅).
/// sxtg2는 IMGUI(OnGUI)로 그렸지만 이 게임 빌드는 IMGUI가 스트리핑돼 있어(GUI.* 호출마다 "Method unstripping failed")
/// 화면 오버레이 Canvas + Image + TextMeshProUGUI로 그린다. 좌표는 픽셀(CanvasScaler 없음, 왼쪽 아래 기준).
///
/// 판정바: PlayAssist가 ProcessJudgeResult에서 JudgeResult.Error를 넘긴다. 게임은 error &lt; 0이면 FAST
///   (UpdateFastSlow → ScoreRecorderUtility.AddRecord(isFast: 0 &gt; error), 디스어셈블 확인) → 화면에는 +가 FAST가 되게 부호를 뒤집는다.
///   범위 박스는 Constants.JudgmentTimingMap(판정 → (앞, 뒤)). ValueTuple의 Item1/Item2 인터롭 게터는 쓰레기값을
///   돌려줘서(1E-311 등) 박스를 직접 언박싱해 double 두 개를 읽는다.
/// 키뷰어: PatternPlayer.ProcessInputEvent(InputEvent{KeyCode, IsPressed})에서 원시 키코드를 받고,
///   InputStateMachine.GetKeyBindingArray(LineMode)/GetPitchKey로 레인에 대응시킨다
///   (InputStateMachine.Interpret는 인라인돼서 후킹 불가). 키코드는 RawKeycode(상위 바이트 0xE0 = 확장키, 하위 = 스캔코드).
/// 게임 루프는 별도 스레드(HFTask)라 공유 상태는 lock으로 넘기고, UI는 메인 스레드(Core.OnUpdate)에서만 만진다.
/// </summary>
internal static partial class PlayOverlay
{
    public static volatile bool InPlay;

    // ---------------- 판정바 상태 ----------------
    // 게임 enum(JudgmentType·LineModeType)은 int로 저장한다. 게임 값 타입을 필드로 두면 그 타입이 바뀌거나 사라질 때 PlayOverlay 클래스 자체가
    // 로드되지 않아(TypeLoadException, 순수 .NET 6 실측) InPlay를 읽는 판정 훅(모든 곡)까지 예외가 난다. enum 상수 비교는 컴파일 시 숫자라 타입 로드가 없다.
    // 하네스 [Layout] 검사가 이 규칙을 확인한다.
    private struct HitTick { public float OffsetMs; public float Time; public int Judgment; }
    private static readonly object s_lock = new();
    private static readonly Queue<HitTick> s_pending = new(MaxPending);
    private static volatile bool s_hasPending;
    private static readonly List<HitTick> s_history = new();
    private static HitTick? s_last;
    private const float Duration = 1.5f;

    private static readonly int[] Judgments = { (int)JudgmentType.PerfectHigh, (int)JudgmentType.Perfect, (int)JudgmentType.Great, (int)JudgmentType.Good };
    // 범위 (ms, 앞/뒤 중 큰 값). JudgmentTimingMap을 못 읽었을 때의 폴백 (실측 PerfectHigh ±25 / Perfect ±50 / Great ±80 / Good ±120)
    private static readonly float[] RangeMs = { 25f, 50f, 80f, 120f };
    private static bool s_rangeLoaded;

    // ---------------- 키뷰어 상태 ----------------
    private static readonly object s_keyLock = new();
    private static Dictionary<ushort, int> s_laneOfKey;  // 키코드 → 표시 칸 인덱스
    private static string[] s_labels = Array.Empty<string>();
    private static bool[] s_pressed = Array.Empty<bool>();
    private static bool[] s_pressedBuffer = Array.Empty<bool>(); // GC allocation 방지용 재사용 버퍼
    private static int s_pitchIndex = -1;
    private static int s_mode = (int)LineModeType.None;
    /// <summary>
    /// 키 배열을 묶은 PatternPlayer 포인터 (49차). 예전에는 키 입력마다 입력 스레드에서 player.LineMode 게터(il2cpp_runtime_invoke)를
    /// 불러 라인 모드가 바뀌었는지 확인했다. 곡 도중에는 라인 모드가 바뀌지 않으므로 같은 플레이어면 건너뛴다. Reset(곡 시작)에서 비운다.
    /// </summary>
    private static IntPtr s_boundPlayer;
    private static bool s_focusLost;

    // ---------------- UI ----------------
    private static GameObject s_root;
    private static Transform s_barGroup, s_keyGroup;
    private static bool s_rootActive, s_barActive, s_keyActive;
    private static Image s_track, s_glowImage, s_center, s_trendMark, s_trendEdge;
    private static SteadyGlow s_glow;
    private static float s_glowShown; // 마지막에 칠한 진하기 (0 = 꺼짐)
    private static OffsetTrend s_trend;
    private static bool s_trendShown;
    private static float s_trendLastMs, s_trendLastAlpha = -1f, s_trendLastTight;
    private static readonly Image[] s_ranges = new Image[3];
    private static readonly List<Image> s_ticks = new();
    private static TextMeshProUGUI s_label, s_labelShadow;
    private static readonly List<(Image bg, Outline border, TextMeshProUGUI text)> s_keys = new();
    private static TMP_FontAsset s_font;
    private static bool s_fontApplied;
    private static long s_nextFontSearchTick = long.MinValue;
    private const long FirstFontSearchIntervalMs = 3_000, MaxFontSearchIntervalMs = 60_000;
    private static long s_fontSearchIntervalMs = FirstFontSearchIntervalMs;
    private static readonly Dictionary<(int, int, int), Sprite> s_shapeSprites = new();
    private static readonly LogOnceSet s_warned = new(256);

    // ---------------- 그리기 캐시 ----------------
    // 매 프레임 바뀌지 않는 부분(판정바 틀·범위·중앙선, 키 칸 위치·글자)은 화면 크기나 설정이 바뀔 때만 다시 설정한다.
    // UI 속성 설정은 하나하나가 IL2CPP 호출이고 문자열 설정은 IL2CPP 문자열 할당까지 일으킨다.
    // (record struct는 Nullable 특성을 요구해 CS0656 → 값 튜플 + 유효 플래그)
    private static (float screenW, float screenH, bool vertical, int trackShape, int rangeShape, int sideCode, float scale, float r0, float r1, float r2, float r3) s_barLayout;
    private static bool s_barLayoutValid;
    private static int s_hitVersion, s_labelVersion = -1;
    private static int s_historyVersion, s_ticksPlacedVersion = -1; // 기록이 늘거나 만료될 때만 틱 위치를 다시 잡는다
    private static float s_screenW, s_screenH; // 프레임마다 한 번만 읽는다 (Screen.width/height는 IL2CPP 호출)
    private static (float screenW, float screenH, string[] labels, int pitchIndex, float scale) s_keyLayout; // labels는 참조 비교 (BindKeys마다 새 배열)
    private static bool s_keyLayoutValid;
    private static int[] s_keyDrawn = Array.Empty<int>(); // 칸별로 마지막에 그린 밝기 단계 (-1 = 미정, 0 = 뗌, HudMotion.KeySteps 이상 = 누름)
    private static KeyGlow[] s_keyGlow = Array.Empty<KeyGlow>();
    private const int MaxPending = 256;

    // ---------------- IL2CPP 호출 줄이기 (17차 감사) ----------------
    // 인터롭의 Unity 값 형식 헬퍼(new Color/Rect/Vector2 생성자, Rect.x 같은 프로퍼티, Mathf.*, Color.white)와
    // UnityEngine.Object의 == null은 관리 코드가 아니라 il2cpp_runtime_invoke다. 판정바는 틱(최대 32개)마다 매 프레임 이것들을 불렀다.
    // → 색·좌표는 필드를 직접 채우고(Rgba/Vec2/Box), 수학은 MathF, 생존·화면 크기 확인은 RecheckFrames마다 한 번만 한다.
    private struct Box
    {
        public float X, Y, W, H;
        public Box(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
    }
    private static Color Rgba(float r, float g, float b, float a) => new() { r = r, g = g, b = b, a = a };
    private static Vector2 Vec2(float x, float y) => new() { x = x, y = y };
    private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    private static readonly Color White = Rgba(1f, 1f, 1f, 1f);
    private const int RecheckFrames = 30;
    private static int s_frame;
    private static bool s_built;                          // s_root를 만들었는지 (관리 플래그, 매 프레임 Unity == null 대신)
    private static readonly List<bool> s_tickEnabled = new(); // 틱 Image.enabled를 관리 쪽에서 기억 (게터도 IL2CPP 호출)
    private static readonly List<bool> s_tickPopped = new(); // 마지막에 길게 그린 틱 (강조가 끝나면 한 번 더 놓아 원래 길이로)
    private static int s_activeTickCount;
    private static bool s_labelShown;

    /// <summary>
    /// 연속 오류 프레임 수와 영구 중지 플래그 (21차). 게임 업데이트로 uGUI/TMP 멤버가 바뀌면 Build()가 도중에 실패하거나
    /// 갱신이 매 프레임 예외를 던진다. 예전에는 Build 실패 시 만들다 만 루트 GameObject가 프레임마다 새로 쌓였고(누수),
    /// 갱신 예외는 WarnOnce로 로그만 줄일 뿐 프레임마다 예외 비용을 냈다 → 120프레임 연속이면 이번 실행 동안 오버레이를 끈다.
    /// </summary>
    private const int MaxErrorFrames = 120;
    private static int s_errorFrames;
    private static bool s_broken;

    public static void Reset()
    {
        lock (s_lock) { s_pending.Clear(); s_hasPending = false; s_history.Clear(); s_last = null; }
        s_trend.Reset(); // 표시는 다음 UpdateJudgmentBar가 끈다(s_trendShown 유지)
        s_trendLastAlpha = -1f;
        s_glow.Reset(); // 위와 같다(s_glowShown 유지)
        for (int i = 0; i < s_keyGlow.Length; i++) s_keyGlow[i].Reset();
        lock (s_keyLock) { s_laneOfKey = null; s_boundPlayer = IntPtr.Zero; s_mode = (int)LineModeType.None; s_pressed = Array.Empty<bool>(); s_labels = Array.Empty<string>(); }
        // 곡 시작마다 설정 파일을 다시 읽으므로(색·모양·위치) 그리기 캐시도 비운다
        s_barLayoutValid = false;
        s_keyLayoutValid = false;
        s_labelVersion = -1;
        s_ticksPlacedVersion = -1;
        // s_labelShown만 false로 내리면 UpdateJudgmentBar의 else if (s_labelShown) 분기를 못 타서
        // 이전 곡의 마지막 판정 텍스트가 새 곡 첫 노트 전까지 화면에 남는다 → 실제 enabled도 함께 끈다 (26차)
        if (s_built && s_labelShown)
        {
            try
            {
                if (s_label is not null && !s_label.WasCollected) s_label.enabled = false;
                if (s_labelShadow is not null && !s_labelShadow.WasCollected) s_labelShadow.enabled = false;
            }
            catch { }
        }
        s_labelShown = false;
        if (s_built && s_activeTickCount > 0)
        {
            for (int i = 0; i < s_ticks.Count && i < s_tickEnabled.Count; i++)
            {
                if (!s_tickEnabled[i]) continue;
                try
                {
                    var tick = s_ticks[i];
                    if (tick is not null && !tick.WasCollected) tick.enabled = false;
                }
                catch { }
                s_tickEnabled[i] = false;
            }
        }
        s_activeTickCount = 0;
    }

    /// <summary>게임 루프 스레드에서 호출. error = 게임 단위(ms), 음수 = FAST.</summary>
    public static void RegisterHit(double error, JudgmentType judgment)
    {
        if (!double.IsFinite(error)) return;
        float offsetMs = (float)-error;
        if (!float.IsFinite(offsetMs)) return;
        lock (s_lock)
        {
            // 메인 스레드가 비우지 못하는 상황(창 비활성 등)에서도 무한히 쌓이지 않게 오래된 것부터 버린다
            if (s_pending.Count >= MaxPending) s_pending.Dequeue();
            s_pending.Enqueue(new HitTick { OffsetMs = offsetMs, Judgment = (int)judgment, Time = -1f });
            s_hasPending = true;
        }
    }

    /// <summary>같은 경고는 한 번만 남긴다 (메인·입력 스레드 공용, 로그 스팸 및 집합 무한 증가 방지).</summary>
    private static void WarnOnce(string message)
    {
        if (s_warned.TryClaim(message)) Core.Log.Warning(message);
    }

    /// <summary>Core.OnUpdate (메인 스레드).</summary>
    public static void Update()
    {
        try
        {
            bool showBar = InPlay && ModConfig.EnableJudgmentBar;
            bool showKeys = InPlay && ModConfig.EnableKeyViewer;
            bool showAny = showBar || showKeys;
            if (s_broken) return;
            // 비플레이 화면에서는 Unity Object == null 판정(IL2CPP 호출)조차 생략한다
            if (!showAny && !s_rootActive) return;
            RecheckScreen(showKeys);
            bool drawable = showAny && s_screenW >= 1f && s_screenH >= 1f;
            if (!s_built)
            {
                if (!drawable) { s_rootActive = s_barActive = s_keyActive = false; return; }
                BuildOrCleanUp();
            }
            ApplyVisibility(showAny, showBar, showKeys);
            if (!drawable) return;
            EnsureFontApplied();
            if (showBar) UpdateJudgmentBar();
            if (showKeys) UpdateKeyViewer();
            s_errorFrames = 0;
        }
        catch (Exception e)
        {
            s_frame = RecheckFrames;
            WarnOnce($"[PlayOverlay] 갱신 오류: {e.Message}");
            if (++s_errorFrames >= MaxErrorFrames)
            {
                s_broken = true;
                Core.Log.Error($"[PlayOverlay] {MaxErrorFrames}프레임 연속 오류로 이번 실행 동안 판정바·키뷰어를 끕니다 (게임 업데이트 후라면 모드를 다시 빌드하세요): {e.GetType().Name}: {e.Message}");
                try { DestroyRoot(); } catch { }
            }
        }
    }

    /// <summary>화면 크기와 오버레이 생존 여부는 처음과 RecheckFrames마다만 다시 읽는다 (둘 다 IL2CPP 호출).</summary>
    private static void RecheckScreen(bool showKeys)
    {
        if (s_built && ++s_frame < RecheckFrames) return;
        s_frame = 0;
        s_screenW = Screen.width;
        s_screenH = Screen.height;
        if (s_built && (s_root == null || s_barGroup == null || s_keyGroup == null)) DestroyRoot(); // 누가 파괴했으면 정리 후 다시 만든다
        if (showKeys) CheckFocus();
    }

    private static void BuildOrCleanUp()
    {
        try { Build(); }
        catch
        {
            DestroyRoot(); // 만들다 만 루트를 남기지 않는다 (다음 프레임에 또 만들면 누수)
            throw;
        }
    }

    private static void ApplyVisibility(bool showAny, bool showBar, bool showKeys)
    {
        if (s_rootActive != showAny) { s_root.SetActive(showAny); s_rootActive = showAny; }
        if (s_barActive != showBar) { s_barGroup.gameObject.SetActive(showBar); s_barActive = showBar; }
        if (s_keyActive != showKeys) { s_keyGroup.gameObject.SetActive(showKeys); s_keyActive = showKeys; }
    }

    /// <summary>
    /// 창이 포커스를 잃으면(Alt+Tab 등) 누르고 있던 키의 뗌 이벤트가 게임에 들어오지 않아 키뷰어 칸이 다음 입력까지 눌린 채 남았다 (49차).
    /// 포커스를 잃는 순간 누름 상태를 모두 지운다. RecheckFrames마다 한 번만 읽는다 (Application.isFocused도 IL2CPP 호출).
    /// </summary>
    private static void CheckFocus()
    {
        bool focused;
        try { focused = Application.isFocused; }
        catch { return; }
        if (focused) { s_focusLost = false; return; }
        if (s_focusLost) return;
        s_focusLost = true;
        lock (s_keyLock) Array.Clear(s_pressed);
    }

    private static void DestroyRoot()
    {
        var root = s_root;
        s_root = null;
        s_barGroup = null;
        s_keyGroup = null;
        s_track = null;
        s_glowImage = null;
        s_glowShown = 0f;
        s_center = null;
        s_trendMark = null;
        s_trendEdge = null;
        s_trend.Reset();
        s_trendShown = false;
        s_trendLastAlpha = -1f;
        s_glow.Reset();
        for (int i = 0; i < s_keyGlow.Length; i++) s_keyGlow[i].Reset();
        s_label = null;
        s_labelShadow = null;
        Array.Clear(s_ranges);
        s_built = false;
        s_fontApplied = false;
        s_nextFontSearchTick = long.MinValue;
        s_fontSearchIntervalMs = FirstFontSearchIntervalMs;
        s_rootActive = s_barActive = s_keyActive = false;
        s_ticks.Clear();
        s_tickEnabled.Clear();
        s_tickPopped.Clear();
        s_keys.Clear();
        s_activeTickCount = 0;
        s_labelShown = false;
        s_labelVersion = -1;
        s_ticksPlacedVersion = -1;
        s_barLayoutValid = false;
        s_keyLayoutValid = false;
        DestroyShapeSprites();
        UnityObjects.Destroy(root);
    }

    // ================= UI 생성 =================

    private static void Build()
    {
        s_root = new GameObject("PLATiNALAB.Overlay");
        UnityEngine.Object.DontDestroyOnLoad(s_root);
        s_root.hideFlags = HideFlags.HideAndDontSave;
        var canvas = s_root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        s_barGroup = Group("JudgmentBar");
        s_keyGroup = Group("KeyViewer");
        s_rootActive = true;
        s_barActive = true;
        s_keyActive = true;
        s_built = true;
        s_ticks.Clear();
        s_tickEnabled.Clear();
        s_tickPopped.Clear();
        s_activeTickCount = 0;
        s_keys.Clear();
        s_keyLayoutValid = false;
        s_barLayoutValid = false;
        s_labelShown = false;

        s_track = NewImage(s_barGroup, "Track");
        for (int i = 0; i < s_ranges.Length; i++) s_ranges[i] = NewImage(s_barGroup, $"Range{i}");
        s_glowImage = NewImage(s_barGroup, "Glow"); // 기준선보다 먼저 만들어 그 뒤에 깔린다
        s_glowImage.enabled = false;
        s_glowShown = 0f;
        s_center = NewImage(s_barGroup, "Center");
        s_trendEdge = NewImage(s_barGroup, "TrendEdge");
        s_trendEdge.enabled = false;
        s_trendMark = NewImage(s_barGroup, "Trend");
        s_trendMark.enabled = false;
        s_trendShown = false;
        s_labelShadow = NewText(s_barGroup, "LabelShadow", 16);
        s_label = NewText(s_barGroup, "Label", 16);
        // AddComponent<TextMeshProUGUI>는 기본 enabled=true → 관리 플래그(s_labelShown=false)와 일치시킨다
        s_labelShadow.enabled = false;
        s_label.enabled = false;
        s_fontApplied = s_font is not null && !s_font.WasCollected;
        Core.Log.Msg("[PlayOverlay] 오버레이 생성 (uGUI)");
    }

    private static void EnsureFontApplied()
    {
        if (s_fontApplied && s_font is not null && !s_font.WasCollected) return;
        s_fontApplied = false;
        var font = FindFont();
        if (font is null || font.WasCollected) return;
        if (s_label is not null && !s_label.WasCollected) s_label.font = font;
        if (s_labelShadow is not null && !s_labelShadow.WasCollected) s_labelShadow.font = font;
        for (int i = 0; i < s_keys.Count; i++)
        {
            var t = s_keys[i].text;
            if (t is not null && !t.WasCollected) t.font = font;
        }
        s_fontApplied = true;
    }

    private static Transform Group(string name)
    {
        var go = new GameObject(name);
        go.AddComponent<RectTransform>();
        go.transform.SetParent(s_root.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vec2(0f, 0f); rt.anchorMax = Vec2(1f, 1f); rt.offsetMin = Vec2(0f, 0f); rt.offsetMax = Vec2(0f, 0f);
        return go.transform;
    }

    private static Image NewImage(Transform parent, string name)
    {
        var go = new GameObject(name);
        var img = go.AddComponent<Image>();
        img.raycastTarget = false;
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vec2(0f, 0f); rt.anchorMax = Vec2(0f, 0f); rt.pivot = Vec2(0f, 0f);
        return img;
    }

    private static TextMeshProUGUI NewText(Transform parent, string name, float size)
    {
        var go = new GameObject(name);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.raycastTarget = false;
        t.enableWordWrapping = false;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        var font = FindFont();
        if (font is not null && !font.WasCollected) t.font = font;
        else s_fontApplied = false;
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vec2(0f, 0f); rt.anchorMax = Vec2(0f, 0f); rt.pivot = Vec2(0f, 0f);
        return t;
    }

    /// <summary>TMP 기본 폰트가 없으면 씬에 있는 게임 텍스트의 폰트를 빌린다 (3초 쿨다운으로 프레임 드랍 방지).</summary>
    private static TMP_FontAsset FindFont()
    {
        if (s_font is not null && !s_font.WasCollected) return s_font;
        long nowTick = Environment.TickCount64;
        if (s_nextFontSearchTick != long.MinValue && nowTick < s_nextFontSearchTick) return null;
        s_font = TryGetDefaultFont();
        if (s_font is null || s_font.WasCollected)
        {
            // 60차: FindObjectOfType는 씬 전체를 훑는 무거운 호출이다. 폰트를 끝내 못 찾는 환경(업데이트로 TMP 구성이 바뀐 경우 등)에서
            // 예전에는 플레이 내내 3초마다 두 번씩 불려 주기적인 프레임 끊김을 만들었다 → 실패할 때마다 간격을 두 배로(최대 60초)
            s_nextFontSearchTick = nowTick + s_fontSearchIntervalMs;
            s_fontSearchIntervalMs = Math.Min(s_fontSearchIntervalMs * 2, MaxFontSearchIntervalMs);
            // 1. 언어 설정(LocalizeTMPFont) 컴포넌트의 폰트 우선 탐색 (CJK/중국어 글리프 보장)
            if (!HookGuard.IsDisabled("PlayOverlay.LocalizeTMPFont"))
            {
                try { s_font = TryFindLocalizedFont(); }
                catch (Exception e) { HookGuard.Fail("PlayOverlay.LocalizeTMPFont", e); }
            }

            // 2. 일반 텍스트 폰트 폴백 (LocalizeTMPFont가 바뀌어 JIT 실패해도 이 폴백에 도달한다)
            if ((s_font is null || s_font.WasCollected) && !HookGuard.IsDisabled("PlayOverlay.AnyTMPFont"))
            {
                try { s_font = TryFindAnyTmpFont(); }
                catch (Exception e) { HookGuard.Fail("PlayOverlay.AnyTMPFont", e); }
            }
            if (s_font is null) WarnOnce("[PlayOverlay] TMP 폰트를 찾지 못함 — 글자가 안 보일 수 있음");
            else s_fontSearchIntervalMs = FirstFontSearchIntervalMs; // 찾았으면 다음 유실 때 다시 짧은 간격부터
        }
        return s_font;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TMP_FontAsset TryGetDefaultFont()
    {
        try { return TMP_Settings.defaultFontAsset; }
        catch { return null; }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("PlayOverlay.LocalizeTMPFont")]
    private static TMP_FontAsset TryFindLocalizedFont()
    {
        var loc = UnityEngine.Object.FindObjectOfType<Il2CppPlatinaLab.Main.Common.Font.LocalizeTMPFont>();
        if (loc is null || loc.WasCollected) return null;
        var text = loc._text;
        if (text is null || text.WasCollected) return null;
        var font = text.font;
        return font is not null && !font.WasCollected ? font : null;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("PlayOverlay.AnyTMPFont")]
    private static TMP_FontAsset TryFindAnyTmpFont()
    {
        var any = UnityEngine.Object.FindObjectOfType<TextMeshProUGUI>();
        if (any is null || any.WasCollected) return null;
        var font = any.font;
        return font is not null && !font.WasCollected ? font : null;
    }

    /// <summary>왼쪽 위 기준 픽셀 사각형(sxtg2 좌표계)을 캔버스(왼쪽 아래 기준)에 놓는다.</summary>
    private static void Place(Graphic g, Box r)
    {
        var rt = g.rectTransform;
        rt.anchoredPosition = Vec2(r.X, s_screenH - r.Y - r.H);
        rt.sizeDelta = Vec2(r.W, r.H);
    }

    private static void SetRect(Image img, Box r, Color c, int shape = 0)
    {
        Place(img, r);
        img.color = c;
        img.sprite = shape == 0 ? null : ShapeSprite(shape, (int)MathF.Round(r.W), (int)MathF.Round(r.H));
        img.enabled = true;
    }
}
