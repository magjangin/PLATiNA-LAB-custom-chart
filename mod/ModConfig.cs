using System.Globalization;
using MelonLoader.Utils;
using UnityEngine;

namespace PLATiNALAB.Mod;

/// <summary>
/// SaveCustomKey\config.txt — sxtg2(STARTRAIL 모드)와 같은 형식의 설정 파일.
/// 곡을 시작할 때(PlayDirector.Awake)마다 다시 읽으므로 게임을 재시작하지 않아도 다음 곡부터 반영된다.
/// 값: 1/0, true/false, 켜짐/꺼짐, on/off, 开/关. # 또는 // 로 시작하는 줄은 주석.
/// 다국어 지원: 한국어, 영어, 중국어(간체/번체).
/// </summary>
internal static class ModConfig
{
    public static bool AutoPlay;
    public static bool AllPerfect;
    public static bool DiagnosticLogs;
    /// <summary>무인 실기 점검 (기본 꺼짐). 게임을 시작할 때만 읽는다 — <see cref="PLATiNALAB.Mod.SmokeTest"/> 참고.</summary>
    public static bool SmokeTest;
    /// <summary>시작할 때 SmokeTest=1이었다. 이 실행 동안은 아래 <see cref="ForceSmokeSettings"/> 값을 파일보다 우선한다.</summary>
    private static bool s_smokeRun;

    /// <summary>완전 오프라인 독립 실행 모드 (기본 꺼짐). 시작 시 한 번만 읽는다 — <see cref="Offline"/> 참고.</summary>
    public static bool OfflineMode;
    public const string DefaultOfflineNickname = "PLAYER";
    public const string DefaultOfflineUserId = "76561197960265729";
    private const int MaxNicknameLength = 32;
    private const float MinOverlayScale = 0.5f, MaxOverlayScale = 4f;
    private const int MinJudgmentBarShape = 0, MaxJudgmentBarShape = 2;
    private const int MinJudgmentBarRangeShape = -1, MaxJudgmentBarRangeShape = 2;
    public static string OfflineNickname = DefaultOfflineNickname;
    public static string OfflineUserId = DefaultOfflineUserId;

    public static bool EnableJudgmentBar = true;
    public static bool JudgmentBarVertical = true;
    public static int JudgmentBarShape;
    public static int JudgmentBarRangeShape = -1;
    public static string JudgmentBarSide = "Center";
    /// <summary>매 프레임 문자열 비교 제거용 판정바 위치 코드 (0 = Center, 1 = Left, 2 = Right).</summary>
    public static int JudgmentBarSideCode;

    /// <summary>판정바·키뷰어 크기 배율 (기본 1, 범위 0.5~4). 4K 등 고해상도에서 키울 때 쓴다.</summary>
    public static float OverlayScale = 1f;

    public static bool EnableKeyViewer = true;
    private static readonly Color DefaultPressedColor = new(0.15f, 0.75f, 0.85f, 0.85f);
    private static readonly Color DefaultNormalColor = new(0.08f, 0.08f, 0.08f, 0.65f);
    private static readonly Color DefaultPitchPressedColor = new(1f, 0.25f, 0.5f, 0.9f);
    public static Color KeyViewerPressedColor = DefaultPressedColor;
    public static Color KeyViewerNormalColor = DefaultNormalColor;
    public static Color KeyViewerPitchPressedColor = DefaultPitchPressedColor;

    public static readonly string FilePath = Path.Combine(MelonEnvironment.GameRootDirectory, "SaveCustomKey", "config.txt");

    private static (long Ticks, long Length) s_lastStamp = (long.MinValue, -1);

    private static readonly LogOnceSet s_warned = new(256, StringComparer.OrdinalIgnoreCase);

    private static void WarnOnce(string key, string msg)
    {
        if (s_warned.TryClaim(key)) Core.Log.Warning($"[Config] {msg}");
    }

    private const string DefaultText = @"# PLATiNA LAB 모드 설정 파일 (SaveCustomKey/config.txt)
# 저장하면 다음 곡(곡을 시작할 때)부터 적용됩니다. 게임을 다시 켤 필요는 없습니다.
# 켜기/끄기 값: 1/0, true/false, 켜짐/꺼짐, on/off, 开/关 모두 됩니다. # 또는 // 로 시작하는 줄은 주석입니다.

# ===== [플레이] =====

# 오토 플레이 (1 = 켜짐, 0 = 꺼짐)
# 노트에 맞춰 키 입력을 대신 넣습니다. 공식 곡은 결과가 서버 기록으로 가므로 동작하지 않고,
# hwa 폴더 커스텀 곡(서버에 기록을 보내지 않음)과 오프라인 모드(OfflineMode=1)에서만 동작합니다.
AutoPlay=0

# 올 퍼펙트 판정 조작 - PERFECT HIGH (1 = 켜짐, 0 = 꺼짐)
# 서버 랭킹이 있는 게임이라 hwa 폴더 커스텀 곡에서만 동작합니다(커스텀 곡은 서버에 기록을 보내지 않음).
AllPerfect=0

# ===== [화면] =====

# 판정바·키뷰어 크기 배율 (기본 1, 범위 0.5~4). 4K 등 고해상도에서 작아 보이면 2 정도로 올리세요.
OverlayScale=1

# ===== [판정바] =====

# 실시간 판정바 표시 (1 = 켜짐, 0 = 꺼짐)
EnableJudgmentBar=1

# 판정바 방향 (1 = 세로, 0 = 가로)
JudgmentBarVertical=1

# 판정바 모양 (0 = 사각 바, 1 = 알약 캡슐, 2 = 삼각/다이아몬드)
JudgmentBarShape=0

# 판정바 안쪽 범위 박스 모양 (-1 = 판정바 모양 따라감, 0 = 사각, 1 = 알약, 2 = 삼각)
JudgmentBarRangeShape=-1

# 판정바 위치 (Left = 화면 왼쪽, Right = 화면 오른쪽, Center = 기본 위치)
# 기본 위치는 세로 판정바는 왼쪽, 가로 판정바는 화면 정중앙입니다.
JudgmentBarSide=Center

# ===== [키뷰어] =====

# 실시간 키뷰어 표시 (1 = 켜짐, 0 = 꺼짐)
EnableKeyViewer=1

# 키를 눌렀을 때 색 (일반 노트 키)
# 형식: #RGB, #RGBA, #RRGGBB, #RRGGBBAA, R,G,B,A, 색 이름 (시안, 마젠타, 노랑, 빨강, 파랑, 초록, 흰색, 검정, 주황, 보라, 분홍, 하늘, 민트 / 红, 蓝, 绿, 黄, 白, 黑, 橙, 紫, 粉 등)
KeyViewerPressedColor=#26BFD9D9

# 누르지 않았을 때 색
KeyViewerNormalColor=#141414A6

# 피치 키를 눌렀을 때 색
KeyViewerPitchPressedColor=#FF4081E6

# ===== [오프라인] =====

# 완전 오프라인 독립 실행 모드 (1 = 켜짐, 0 = 꺼짐). 게임을 시작할 때만 읽습니다 (바꾸면 게임 재시작).
# 켜면 스팀 클라이언트·로그인·게임 서버 없이 실행합니다. 모든 곡의 기록이 서버로 가지 않습니다.
# 공식 곡의 보유·해금 상태는 이 모드를 끈 채(0) 스팀으로 온라인 실행했을 때 기록된 값을 그대로 씁니다
# (UserData\PLATiNALAB\song_ownership.json). 기록이 없는 곡은 잠긴 상태로 보입니다.
OfflineMode=0

# 오프라인 모드에서 쓸 닉네임과 사용자 ID(스팀 ID 64비트 숫자 또는 GUID)
OfflineNickname=PLAYER
OfflineUserId=76561197960265729

# ===== [디버그] =====

# 진단용 상세 로그 패치 활성화 (1 = 켜짐, 0 = 꺼짐)
DiagnosticLogs=0

# 무인 실기 점검 (1 = 켜짐, 0 = 꺼짐). 게임을 시작할 때만 읽습니다. 보통은 tools\smoke.ps1이 켰다가 되돌립니다.
# 켜면 소리 없이 오프라인·오토 플레이로 커스텀 곡과 공식 곡을 스스로 플레이해 보고 로그에 [SmokeTest] PASS/FAIL을 남깁니다.
SmokeTest=0
";

    public static void Load(string reason)
    {
        try
        {
            var path = FilePath;
            if (!File.Exists(path))
            {
                CustomCharts.WriteAllBytesAtomic(path, EncodeUtf8Bom(DefaultText));
                Core.Log.Msg($"[Config] 기본 설정 파일 생성: {path}");
            }
            var fi = new FileInfo(path);
            var stamp = (fi.LastWriteTimeUtc.Ticks, fi.Length);
            if (stamp == s_lastStamp) return;

            // 먼저 끝까지 읽고 나서 초기화한다. 편집기가 저장하는 중이라 읽기가 실패하면(공유 위반 등) 이전 값을 그대로 둔다.
            if (!EncodingHelper.TryReadAllLines(path, out var lines, out var readErr))
            {
                Core.Log.Warning($"[Config] config.txt 읽기 실패, 이전 값 유지: {readErr}");
                return;
            }
            // 파일에서 지운 줄은 기본값으로 돌아가야 한다 (예전에는 이전에 읽은 값이 게임을 끌 때까지 남았다)
            ResetToDefaults();
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length > 0 && line[0] == '\uFEFF') line = line.TrimStart('\uFEFF').TrimStart();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) || line.StartsWith("//", StringComparison.Ordinal)) continue;
                // 52차: 중국어·일본어 IME의 전각 '＝'도 구분자로 받는다 (info.txt와 같은 기준)
                int eq = line.IndexOfAny(Separators);
                if (eq <= 0) continue;
                Apply(line[..eq].Trim(), TextSanitizer.StripInlineComment(line[(eq + 1)..]).Trim());
            }
            s_lastStamp = stamp;
            if (!Offline.Initialized) s_smokeRun = SmokeTest;
            if (s_smokeRun) ForceSmokeSettings();
            if (DiagnosticLogs && Core.Patcher != null) DiagnosticPatches.Apply(Core.Patcher);
            if (Offline.Initialized && OfflineMode != Offline.Enabled)
                WarnOnce("offline-restart", $"OfflineMode={(OfflineMode ? 1 : 0)}은(는) 게임을 다시 시작해야 적용됩니다 (지금은 {(Offline.Enabled ? 1 : 0)}).");
            Core.Log.Msg($"[Config] {reason}: AutoPlay={AutoPlay} AllPerfect={AllPerfect} JudgmentBar={EnableJudgmentBar} KeyViewer={EnableKeyViewer}");
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[Config] config.txt 읽기 실패, 이전 값 유지: {e.Message}");
        }
    }

    private static byte[] EncodeUtf8Bom(string text)
    {
        var utf8Bom = new System.Text.UTF8Encoding(true);
        var preamble = utf8Bom.GetPreamble();
        var body = utf8Bom.GetBytes(text);
        var bytes = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, bytes, preamble.Length, body.Length);
        return bytes;
    }

    private static bool IsValidOfflineUserId(string value) =>
        (ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id64) && id64 > 0) ||
        (Guid.TryParse(value, out var g) && g != Guid.Empty);

    private static readonly char[] Separators = { '=', ':', '＝', '：' };

    /// <summary>
    /// 무인 점검은 서버로 아무것도 보내지 않고 사람 손 없이 돌아야 한다. 올 퍼펙트는 오토 플레이가 놓친 노트를 가리므로 끈다.
    /// 메모리의 값만 바꾸고 config.txt는 건드리지 않는다.
    /// </summary>
    private static void ForceSmokeSettings()
    {
        OfflineMode = true;
        AutoPlay = true;
        AllPerfect = false;
    }

    private static void ResetToDefaults()
    {
        AutoPlay = false;
        AllPerfect = false;
        DiagnosticLogs = false;
        SmokeTest = false;
        OfflineMode = false;
        OfflineNickname = DefaultOfflineNickname;
        OfflineUserId = DefaultOfflineUserId;
        OverlayScale = 1f;
        EnableJudgmentBar = true;
        JudgmentBarVertical = true;
        JudgmentBarShape = 0;
        JudgmentBarRangeShape = -1;
        JudgmentBarSide = "Center";
        JudgmentBarSideCode = 0;
        EnableKeyViewer = true;
        KeyViewerPressedColor = DefaultPressedColor;
        KeyViewerNormalColor = DefaultNormalColor;
        KeyViewerPitchPressedColor = DefaultPitchPressedColor;
    }

    private static void Apply(string key, string value)
    {
        value = value.Trim('"').Trim();
        // 57차: "Auto Play"·"OfflineMode　"(전각 공백)처럼 키 안에 공백이 있어도 같은 키로 본다 (info.txt와 같은 TextSanitizer.NormalizeKey)
        switch (TextSanitizer.NormalizeKey(key))
        {
            case "autoplay": AutoPlay = Bool(key, value, AutoPlay); break;
            case "allperfect": AllPerfect = Bool(key, value, AllPerfect); break;
            case "diagnosticlogs": DiagnosticLogs = Bool(key, value, DiagnosticLogs); break;
            case "smoketest": SmokeTest = Bool(key, value, SmokeTest); break;
            case "offlinemode": OfflineMode = Bool(key, value, OfflineMode); break;
            case "offlinenickname": OfflineNickname = Text(key, TextSanitizer.Sanitize(value), DefaultOfflineNickname, MaxNicknameLength); break;
            case "offlineuserid":
                if (IsValidOfflineUserId(value))
                    OfflineUserId = value;
                else WarnOnce($"val:{key}={value}", $"'{key}'의 값 '{value}'은(는) 0이 아닌 64비트 스팀 ID 또는 비어 있지 않은 GUID여야 합니다. 기본값을 사용합니다.");
                break;
            case "overlayscale": OverlayScale = Float(key, value, OverlayScale, MinOverlayScale, MaxOverlayScale); break;
            case "enablejudgmentbar": EnableJudgmentBar = Bool(key, value, EnableJudgmentBar); break;
            case "judgmentbarvertical": JudgmentBarVertical = Bool(key, value, JudgmentBarVertical); break;
            case "judgmentbarshape": JudgmentBarShape = Int(key, value, JudgmentBarShape, MinJudgmentBarShape, MaxJudgmentBarShape); break;
            case "judgmentbarrangeshape": JudgmentBarRangeShape = Int(key, value, JudgmentBarRangeShape, MinJudgmentBarRangeShape, MaxJudgmentBarRangeShape); break;
            case "judgmentbarside":
                JudgmentBarSide = Side(key, value, JudgmentBarSide);
                JudgmentBarSideCode = SideCodeOf(JudgmentBarSide);
                break;
            case "enablekeyviewer": EnableKeyViewer = Bool(key, value, EnableKeyViewer); break;
            case "keyviewerpressedcolor": KeyViewerPressedColor = ColorOf(key, value, KeyViewerPressedColor); break;
            case "keyviewernormalcolor": KeyViewerNormalColor = ColorOf(key, value, KeyViewerNormalColor); break;
            case "keyviewerpitchpressedcolor": case "keyviewergatepressedcolor":
                KeyViewerPitchPressedColor = ColorOf(key, value, KeyViewerPitchPressedColor); break;
            default:
                WarnOnce($"key:{key}", $"알 수 없는 설정 키 '{key}' (무시됨)");
                break;
        }
    }

    private static int SideCodeOf(string v) =>
        string.Equals(v, "Left", StringComparison.OrdinalIgnoreCase) ? 1
        : string.Equals(v, "Right", StringComparison.OrdinalIgnoreCase) ? 2 : 0;

    private static string Side(string key, string v, string fallback)
    {
        if (string.Equals(v, "Left", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(v, "Right", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(v, "Center", StringComparison.OrdinalIgnoreCase))
            return v;
        WarnOnce($"val:{key}={v}", $"'{key}'의 값 '{v}'이(가) 잘못되었습니다 (Left/Right/Center 중 하나). 기본값 '{fallback}'을 사용합니다.");
        return fallback;
    }

    private static string Text(string key, string v, string fallback, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(v)) return fallback;
        if (v.Length > maxLength)
        {
            WarnOnce($"range:{key}", $"'{key}'의 값이 {maxLength}자를 넘어 앞 {maxLength}자만 사용합니다.");
            // 121차: 자르는 자리가 서로게이트 쌍(이모지 등) 한가운데면 앞 글자까지만 남긴다 (반쪽 서로게이트가 닉네임에 남지 않게)
            int cut = char.IsHighSurrogate(v[maxLength - 1]) ? maxLength - 1 : maxLength;
            return v[..cut];
        }
        return v;
    }

    private static bool Bool(string key, string v, bool fallback)
    {
        if (TextSanitizer.TryParseSwitch(v, out bool on)) return on;
        WarnOnce($"val:{key}={v}", $"'{key}'의 값 '{v}'을(를) 켜기/끄기로 해석할 수 없어 기본값({fallback})을 사용합니다.");
        return fallback;
    }

    private static int Int(string key, string v, int fallback, int min, int max)
    {
        if (int.TryParse(TextNormalizer.ToHalfWidth(v).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
        {
            if (n < min || n > max)
                WarnOnce($"range:{key}={v}", $"'{key}'의 값 {n}이(가) 범위({min}~{max})를 벗어나 {Math.Clamp(n, min, max)}(으)로 조정합니다.");
            return Math.Clamp(n, min, max);
        }
        WarnOnce($"val:{key}={v}", $"'{key}'의 값 '{v}'이(가) 정수가 아니어서 기본값({fallback})을 사용합니다.");
        return fallback;
    }

    private static float Float(string key, string v, float fallback, float min, float max)
    {
        if (float.TryParse(TextNormalizer.ToNumberText(v), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && !float.IsNaN(n) && !float.IsInfinity(n))
        {
            if (n < min || n > max)
                WarnOnce($"range:{key}={v}", $"'{key}'의 값 {n}이(가) 범위({min}~{max})를 벗어나 {Math.Clamp(n, min, max)}(으)로 조정합니다.");
            return Math.Clamp(n, min, max);
        }
        WarnOnce($"val:{key}={v}", $"'{key}'의 값 '{v}'을(를) 숫자로 읽을 수 없어 기본값({fallback})을 사용합니다.");
        return fallback;
    }

    private static Color ColorOf(string key, string v, Color fallback)
    {
        v = TextNormalizer.ToHalfWidth(v).Trim();
        if (TryParseNamedColor(v, out var named)) return named;
        if (TryParseHexColor(v, out var hexColor)) return hexColor;
        if (TryParseRgbColor(v, out var rgbColor)) return rgbColor;
        WarnOnce($"val:{key}={v}", $"'{key}'의 색상 값 '{v}'을(를) 해석할 수 없어 기본값을 사용합니다.");
        return fallback;
    }

    private static bool TryParseNamedColor(string v, out Color color)
    {
        switch (v.ToLowerInvariant())
        {
            case "시안" or "cyan" or "青" or "青色": color = new Color(0f, 1f, 1f); return true;
            case "마젠타" or "magenta" or "品红" or "洋红": color = new Color(1f, 0f, 1f); return true;
            case "노랑" or "yellow" or "黄" or "黄色": color = new Color(1f, 0.92f, 0.016f); return true;
            case "빨강" or "red" or "红" or "红色": color = new Color(1f, 0f, 0f); return true;
            case "파랑" or "blue" or "蓝" or "蓝色": color = new Color(0f, 0f, 1f); return true;
            case "초록" or "green" or "绿" or "绿色": color = new Color(0f, 1f, 0f); return true;
            case "흰색" or "white" or "白" or "白色": color = new Color(1f, 1f, 1f); return true;
            case "검정" or "black" or "黑" or "黑色": color = new Color(0f, 0f, 0f); return true;
            case "주황" or "orange" or "橙" or "橙色": color = new Color(1f, 0.5f, 0f); return true;
            case "보라" or "purple" or "紫" or "紫色": color = new Color(0.5f, 0f, 1f); return true;
            case "분홍" or "pink" or "粉" or "粉色": color = new Color(1f, 0.6f, 0.8f); return true;
            case "하늘" or "sky" or "skyblue" or "天蓝" or "天蓝色": color = new Color(0.53f, 0.81f, 0.98f); return true;
            case "민트" or "mint" or "薄荷" or "薄荷绿": color = new Color(0.6f, 1f, 0.8f); return true;
            default: color = default; return false;
        }
    }

    private static bool TryParseHexColor(string v, out Color color)
    {
        color = default;
        if (!v.StartsWith('#') || !uint.TryParse(v.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex))
            return false;
        if (v.Length == 4)
        {
            color = new Color(((hex >> 8) & 0xF) / 15f, ((hex >> 4) & 0xF) / 15f, (hex & 0xF) / 15f, 1f);
            return true;
        }
        if (v.Length == 5)
        {
            color = new Color(((hex >> 12) & 0xF) / 15f, ((hex >> 8) & 0xF) / 15f, ((hex >> 4) & 0xF) / 15f, (hex & 0xF) / 15f);
            return true;
        }
        if (v.Length == 7 || v.Length == 9)
        {
            if (v.Length == 7) hex = (hex << 8) | 0xFF;
            color = new Color(((hex >> 24) & 0xFF) / 255f, ((hex >> 16) & 0xFF) / 255f, ((hex >> 8) & 0xFF) / 255f, (hex & 0xFF) / 255f);
            return true;
        }
        return false;
    }

    private static bool TryParseRgbColor(string v, out Color color)
    {
        color = default;
        var parts = v.Split(',');
        if (parts.Length is not (3 or 4)) return false;
        Span<float> f = stackalloc float[4] { 0, 0, 0, 1 };
        for (int i = 0; i < parts.Length; i++)
            if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f[i]) || float.IsNaN(f[i]) || float.IsInfinity(f[i]))
                return false;
        // 0~255로 적었으면 0~1로 맞춘다. "255,64,0,0.9"처럼 불투명도만 0~1로 적어도 된다.
        if (f[0] > 1f || f[1] > 1f || f[2] > 1f || f[3] > 1f)
        {
            for (int i = 0; i < 3; i++) f[i] /= 255f;
            if (f[3] > 1f) f[3] /= 255f;
        }
        for (int i = 0; i < parts.Length; i++) f[i] = Math.Clamp(f[i], 0f, 1f);
        color = new Color(f[0], f[1], f[2], f[3]);
        return true;
    }
}
