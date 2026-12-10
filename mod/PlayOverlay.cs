using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppPlatinaLab.Main;
using Il2CppPlatinaLab.Main.InGame;
using Il2CppPlatinaLab.Main.InGame.Pattern.Note;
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
internal static class PlayOverlay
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
    private static Image s_track, s_center;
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
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> s_warned = new();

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
    private static int[] s_keyDrawn = Array.Empty<int>(); // 칸별로 마지막에 그린 상태 (-1 = 미정, 0 = 뗌, 1 = 누름)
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
        if (double.IsNaN(error) || double.IsInfinity(error)) return;
        lock (s_lock)
        {
            // 메인 스레드가 비우지 못하는 상황(창 비활성 등)에서도 무한히 쌓이지 않게 오래된 것부터 버린다
            if (s_pending.Count >= MaxPending) s_pending.Dequeue();
            s_pending.Enqueue(new HitTick { OffsetMs = (float)-error, Judgment = (int)judgment, Time = -1f });
            s_hasPending = true;
        }
    }

    /// <summary>같은 경고는 한 번만 남긴다 (메인·입력 스레드 공용, 로그 스팸 및 집합 무한 증가 방지).</summary>
    private static void WarnOnce(string message)
    {
        if (!s_warned.ContainsKey(message) && s_warned.Count < 256 && s_warned.TryAdd(message, 0)) Core.Log.Warning(message);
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
            // 화면 크기와 오버레이 생존 여부는 처음과 RecheckFrames마다만 다시 읽는다 (둘 다 IL2CPP 호출)
            bool recheck = !s_built || ++s_frame >= RecheckFrames;
            if (recheck)
            {
                s_frame = 0;
                s_screenW = Screen.width;
                s_screenH = Screen.height;
                if (s_built && s_root == null) DestroyRoot(); // 누가 파괴했으면 정리 후 다시 만든다
                if (showKeys) CheckFocus();
            }
            if (!s_built)
            {
                if (!showAny || s_screenW < 1f || s_screenH < 1f) { s_rootActive = s_barActive = s_keyActive = false; return; }
                try { Build(); }
                catch
                {
                    DestroyRoot(); // 만들다 만 루트를 남기지 않는다 (다음 프레임에 또 만들면 누수)
                    throw;
                }
            }
            if (s_rootActive != showAny) { s_root.SetActive(showAny); s_rootActive = showAny; }
            if (s_barActive != showBar) { s_barGroup.gameObject.SetActive(showBar); s_barActive = showBar; }
            if (s_keyActive != showKeys) { s_keyGroup.gameObject.SetActive(showKeys); s_keyActive = showKeys; }
            if (!showAny || s_screenW < 1f || s_screenH < 1f) return;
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
        s_center = null;
        s_label = null;
        s_labelShadow = null;
        Array.Clear(s_ranges);
        s_built = false;
        s_fontApplied = false;
        s_nextFontSearchTick = long.MinValue;
        s_rootActive = s_barActive = s_keyActive = false;
        s_ticks.Clear();
        s_tickEnabled.Clear();
        s_keys.Clear();
        s_activeTickCount = 0;
        s_labelShown = false;
        s_barLayoutValid = false;
        s_keyLayoutValid = false;
        if (root is not null)
        {
            try { UnityEngine.Object.Destroy(root); } catch { }
        }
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
        s_activeTickCount = 0;
        s_keys.Clear();
        s_keyLayoutValid = false;
        s_barLayoutValid = false;
        s_labelShown = false;

        s_track = NewImage(s_barGroup, "Track");
        for (int i = 0; i < s_ranges.Length; i++) s_ranges[i] = NewImage(s_barGroup, $"Range{i}");
        s_center = NewImage(s_barGroup, "Center");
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
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        return go.transform;
    }

    private static Image NewImage(Transform parent, string name)
    {
        var go = new GameObject(name);
        var img = go.AddComponent<Image>();
        img.raycastTarget = false;
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.zero; rt.pivot = Vector2.zero;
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
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.zero; rt.pivot = Vector2.zero;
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
        if (loc == null || loc._text == null) return null;
        var font = loc._text.font;
        return font != null ? font : null;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("PlayOverlay.AnyTMPFont")]
    private static TMP_FontAsset TryFindAnyTmpFont()
    {
        var any = UnityEngine.Object.FindObjectOfType<TextMeshProUGUI>();
        if (any == null) return null;
        var font = any.font;
        return font != null ? font : null;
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

    // ================= 판정바 =================

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("PlayOverlay.LoadRanges")]
    private static unsafe void LoadRanges()
    {
        try
        {
            var map = Constants.JudgmentTimingMap;
            var text = new StringBuilder();
            var loaded = new float[RangeMs.Length];
            if (map == null) return;
            for (int i = 0; i < Judgments.Length; i++)
            {
                var judgment = (JudgmentType)Judgments[i];
                if (!map.ContainsKey(judgment)) continue;
                var tuple = map[judgment];
                if (tuple == null || tuple.Pointer == IntPtr.Zero) continue;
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
        if (!s_rangeLoaded)
        {
            s_rangeLoaded = true;
            if (!HookGuard.IsDisabled("PlayOverlay.LoadRanges"))
            {
                try { LoadRanges(); }
                catch (Exception e) { HookGuard.Fail("PlayOverlay.LoadRanges", e); }
            }
        }
        float screenW = s_screenW, screenH = s_screenH;
        bool vertical = ModConfig.JudgmentBarVertical;
        int trackShape = ModConfig.JudgmentBarShape;
        int rangeShape = ModConfig.JudgmentBarRangeShape == -1 ? trackShape : ModConfig.JudgmentBarRangeShape;
        int sideCode = ModConfig.JudgmentBarSideCode;
        bool left = sideCode == 1;
        bool right = sideCode == 2;
        float k = ModConfig.OverlayScale; // 4K·HiDPI에서 픽셀 고정 크기가 작아 보이는 문제 대응 (config.txt OverlayScale)
        float barW = (vertical ? 24f : 300f) * k;
        float barH = (vertical ? 300f : 24f) * k;

        float edge = 60f * k;
        float cx = left ? (vertical ? edge : edge + barW / 2f)
            : right ? (vertical ? screenW - edge : screenW - edge - barW / 2f)
            : (vertical ? edge : screenW / 2f);
        float cy = screenH / 2f;

        float maxMs = RangeMs[^1];
        float scale = (vertical ? barH / 2f : barW / 2f) / maxMs;

        var layout = (screenW, screenH, vertical, trackShape, rangeShape, sideCode, k,
            RangeMs[0], RangeMs[1], RangeMs[2], RangeMs[3]);
        bool layoutChanged = !s_barLayoutValid || s_barLayout != layout;
        if (layoutChanged)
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
            SetRect(s_center, vertical ? new Box(cx - barW / 2f - 2f, cy - 1f, barW + 4f, 2f) : new Box(cx - 1f, cy - barH / 2f - 2f, 2f, barH + 4f), White);
        }

        // 활성 틱·라벨·미해제 틱 이미지·대기 판정이 모두 없으면 Time.time(IL2CPP 호출)도 건너뛴다 (33·36차)
        if (!layoutChanged && !s_hasPending && s_history.Count == 0 && s_activeTickCount == 0 && !s_labelShown) return;

        float now = Time.time;
        if (s_hasPending)
        {
            lock (s_lock)
            {
                while (s_pending.TryDequeue(out var p))
                {
                    var h = p; h.Time = now;
                    s_history.Add(h);
                    s_last = h;
                    s_hitVersion++;
                    s_historyVersion++;
                }
                s_hasPending = false;
            }
        }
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
        int activeCount = Math.Min(s_history.Count, MaxVisibleTicks);
        if (s_ticks.Count < activeCount)
        {
            while (s_ticks.Count < activeCount)
            {
                s_ticks.Add(NewImage(s_barGroup, $"Tick{s_ticks.Count}"));
                s_tickEnabled.Add(true); // AddComponent<Image> 기본값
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
            if (placeTicks)
            {
                float ms = Math.Clamp(t.OffsetMs, -maxMs, maxMs);
                Place(tick, vertical
                    ? new Box(cx - barW / 2f - 1f, cy - ms * scale - 1f, barW + 2f, 2f)  // 위 = FAST
                    : new Box(cx + ms * scale - 1f, cy - barH / 2f - 1f, 2f, barH + 2f)); // 오른쪽 = FAST
            }
            var c = JudgeColor(t.Judgment); c.a = Clamp01(1f - (now - t.Time) / Duration) * 0.9f;
            tick.color = c; // 틱은 스프라이트 없는 사각형 (NewImage 기본값)
            if (!s_tickEnabled[i]) { tick.enabled = true; s_tickEnabled[i] = true; }
        }
        s_activeTickCount = activeCount;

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
            float alpha = Clamp01(1f - (now - last.Time) / Duration);
            s_labelShadow.color = Rgba(0f, 0f, 0f, alpha * 0.8f);
            var c = JudgeColor(last.Judgment); c.a = alpha;
            s_label.color = c;
        }
        else if (s_labelShown)
        {
            s_labelShown = false;
            s_label.enabled = false;
            s_labelShadow.enabled = false;
            s_labelVersion = -1; // 다시 나타날 때 글자를 새로 설정
        }
    }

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
        string[] labels; int pitchIndex; int len;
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
        if (labels.Length == 0 && s_keys.Count == 0) return;

        while (s_keys.Count < labels.Length)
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

        float ks = ModConfig.OverlayScale;
        float boxW = 44f * ks, boxH = 44f * ks, gap = 6f * ks, bottom = 56f * ks;
        float pitchW = boxW * 2f + gap;

        // 칸 배치·글자는 화면 크기·배율이나 키 배열(라인 모드)이 바뀔 때만 다시 설정한다
        var layout = (s_screenW, s_screenH, labels, pitchIndex, ks);
        if (!s_keyLayoutValid || s_keyLayout != layout)
        {
            s_keyLayout = layout;
            s_keyLayoutValid = true;
            if (s_keyDrawn.Length != s_keys.Count) s_keyDrawn = new int[s_keys.Count];
            Array.Fill(s_keyDrawn, -1);
            float totalW = 0;
            for (int i = 0; i < labels.Length; i++) totalW += (i == pitchIndex ? pitchW : boxW) + (i > 0 ? gap : 0);
            float x = (layout.Item1 - totalW) / 2f;
            float y = layout.Item2 - bottom - boxH;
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

        // 누름 상태는 바뀐 칸만 색을 다시 칠한다
        for (int i = 0; i < labels.Length && i < s_keys.Count; i++)
        {
            int state = i < len && s_pressedBuffer[i] ? 1 : 0;
            if (s_keyDrawn[i] == state) continue;
            s_keyDrawn[i] = state;
            var (bg, border, text) = s_keys[i];
            bool down = state == 1;
            bg.color = down ? (i == pitchIndex ? ModConfig.KeyViewerPitchPressedColor : ModConfig.KeyViewerPressedColor) : ModConfig.KeyViewerNormalColor;
            border.effectColor = down ? Rgba(1f, 1f, 1f, 0.95f) : Rgba(1f, 1f, 1f, 0.35f);
            text.color = down ? Rgba(0.05f, 0.05f, 0.05f, 1f) : Rgba(1f, 1f, 1f, 0.9f);
        }
    }

    // ================= 모양 스프라이트 =================

    private static void ClearShapeSpritesIfFull(int reserve = 0)
    {
        if (s_shapeSprites.Count + reserve <= 128) return;
        s_barLayoutValid = false;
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
