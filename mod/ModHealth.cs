using System.Text.RegularExpressions;
using MelonLoader.Utils;

namespace PLATiNALAB.Mod;

/// <summary>
/// 게임 업데이트 후 문제를 조기에 드러내는 점검. 패치 대상은 문자열로만 비교해서, 대상이 사라져도 이 클래스는 JIT 단계에서 실패하지 않는다.
/// - 시작 시 Steam Build ID를 검증 기준과 비교해 로그로 남긴다.
/// - 필수 패치가 빠졌으면 커스텀 곡 주입을 막는다 (커스텀 곡이 서버로 요청되거나 로딩에서 멈추는 것을 방지).
/// - 커스텀 곡 플레이마다 핵심 훅이 실제로 호출됐는지 확인한다 (패치는 성공해도 IL2CPP 인라인으로 호출이 안 될 수 있음).
/// </summary>
internal static class ModHealth
{
    private const string TestedBuildId = "27621406";
    private const string AppManifest = "appmanifest_3430470.acf";
    /// <summary>검증 빌드에서 패치된 IResourceLocator.Locate 구현체 수 (DynamicResourceLocator, ResourceLocationMap, ContentCatalogData+ResourceLocator).</summary>
    private const int TestedLocateCount = 3;

    /// <summary>하나라도 없으면 커스텀 곡을 안전하게 플레이할 수 없는 패치 (선언 타입.메서드 이름).</summary>
    private static readonly string[] s_requiredPatches =
    {
        "InGameSurface.RequestGameStart",
        "InGameSurface.RenewGameSession",
        "InGameSurface.SendGameEnd",
        "PatternParser.Parse(PatternPlayer,Stream)",
        "PatternParser.Parse(Stream)",
        "PatternRepository.BuildPatterns",
        "SongService.ApplyUserSongs",
        "SectionCache.Init",
    };

    /// <summary>
    /// OfflineMode=1일 때 하나라도 빠지면 스팀 없이 기동할 수 없는 패치 (20차). 온라인 모드에서는 점검하지 않는다.
    /// 커스텀 곡과 무관하므로 주입을 끄지 않고, 무엇이 빠졌는지와 대처(OfflineMode=0)를 로그로 알린다.
    /// 하네스 [Required]가 이 이름들도 실제 [HarmonyPatch] 타깃과 대조한다.
    /// </summary>
    private static readonly string[] s_offlineRequiredPatches =
    {
        "SteamAPI.Init",
        "SteamAPI.InitEx",
        "SteamAPI.RestartAppIfNecessary",
        "LoginProcedure.LoginAndLoadProfile",
        "Platform.GetAuthToken",
        "ErrorDialogCollection.ShowNotLoggedInDialogAndRestart",
        "Application.Quit()",
        "Application.Quit(Int32)",
    };

    private static readonly object s_lock = new();
    private static readonly HashSet<string> s_fired = new();
    private static CustomSong s_playing;
    private static int s_checked;

    private static int s_customSongsAllowed = 1;
    public static bool CustomSongsAllowed => Volatile.Read(ref s_customSongsAllowed) != 0;

    /// <summary>
    /// 실행 중 필수 경로가 망가졌을 때(HookGuard가 바인딩 실패 감지) 커스텀 곡 주입을 끈다.
    /// 이미 주입된 곡은 선곡 화면에 남지만, 서버 우회가 안 되는 상태로 플레이하지 않도록 RequestGameStart가 원본으로 넘긴다.
    /// </summary>
    public static void DisableCustomSongs(string reason)
    {
        if (Interlocked.Exchange(ref s_customSongsAllowed, 0) == 0) return;
        Core.Log.Error($"[Health] 커스텀 곡 주입을 끕니다: {(string.IsNullOrEmpty(reason) ? "(원인 미상)" : reason)}");
    }

    /// <summary>
    /// 검증 빌드의 GameAssembly.dll 크기(바이트). Steam .acf 업데이트 차단·DepotDownloader 복사본처럼 매니페스트의 buildid가
    /// 실제 파일과 어긋날 수 있어서, 실제 파일 크기를 두 번째 기준으로 쓴다 (업데이트가 있었다면 코드가 다시 컴파일돼 거의 항상 달라진다).
    /// </summary>
    private const long TestedGameAssemblySize = 110165504;

    public static void CheckOnStart()
    {
        LogBuildId();
        LogGameAssemblyFingerprint();
        HookGuard.Precheck(typeof(ModHealth).Assembly);
        CheckRequiredPatches();
    }

    private static readonly Regex s_buildIdRegex = new("\"buildid\"\\s+\"(\\d+)\"", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    private static void LogBuildId()
    {
        try
        {
            var gameRoot = MelonEnvironment.GameRootDirectory;
            if (string.IsNullOrEmpty(gameRoot)) { Core.Log.Msg("[Health] 게임 경로 없음, 빌드 확인 생략"); return; }
            var manifest = Path.GetFullPath(Path.Combine(gameRoot, "..", "..", AppManifest));
            if (!File.Exists(manifest))
            {
                Core.Log.Msg($"[Health] Steam 매니페스트 없음, 게임 빌드 확인 생략 ({manifest})");
                return;
            }
            string build = null;
            using (var fs = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs))
            {
                while (reader.ReadLine() is { } line)
                {
                    var match = s_buildIdRegex.Match(line);
                    if (match.Success) { build = match.Groups[1].Value; break; }
                }
            }
            if (build == null) { Core.Log.Warning("[Health] 매니페스트에서 buildid를 찾지 못함"); return; }
            if (build == TestedBuildId) Core.Log.Msg($"[Health] 게임 빌드 {build} (검증된 빌드)");
            else Core.Log.Warning($"[Health] 게임 빌드 {build}: 모드 검증 기준 {TestedBuildId}와 다릅니다. 문제가 있으면 모드를 다시 빌드하세요.");
        }
        catch (Exception e) { Core.Log.Warning($"[Health] 게임 빌드 확인 실패: {e.Message}"); }
    }

    private static void LogGameAssemblyFingerprint()
    {
        try
        {
            var file = new FileInfo(Path.Combine(MelonEnvironment.GameRootDirectory, "GameAssembly.dll"));
            if (!file.Exists) { Core.Log.Warning("[Health] GameAssembly.dll을 찾지 못해 파일 지문 확인을 생략"); return; }
            if (file.Length == TestedGameAssemblySize)
                Core.Log.Msg($"[Health] GameAssembly.dll {file.Length:N0}바이트 (검증된 파일)");
            else
                Core.Log.Warning($"[Health] GameAssembly.dll {file.Length:N0}바이트: 검증 기준 {TestedGameAssemblySize:N0}바이트와 다릅니다 " +
                                 $"(수정 {file.LastWriteTime:yyyy-MM-dd HH:mm}). 매니페스트 buildid가 같아도 게임 파일이 바뀐 것입니다 — 모드를 다시 빌드하세요.");
        }
        catch (Exception e) { Core.Log.Warning($"[Health] GameAssembly.dll 지문 확인 실패: {e.Message}"); }
    }

    private static void CheckRequiredPatches()
    {
        if (Core.Patcher == null || Interlocked.Exchange(ref s_checked, 1) != 0) return;
        try
        {
            var patched = CollectPatchedMethods(out int locate, out int total);

            var missing = new List<string>();
            foreach (var name in s_requiredPatches)
                if (!patched.Contains(name)) missing.Add(name);
            if (locate == 0) missing.Add("IResourceLocator.Locate");

            // 일부 구현체만 빠진 경우: 그 경로로 찾는 리소스만 기반 곡으로 치환되지 않는다 → 주입은 유지하고 경고
            if (locate > 0 && locate < TestedLocateCount)
                Core.Log.Warning($"[Health] Locate 패치 {locate}건 (검증 빌드 {TestedLocateCount}건). 커스텀 곡 로딩이 멈추면 [KeyRedirect] 로그를 확인하세요.");

            CheckOfflinePatches(patched);

            if (missing.Count == 0)
            {
                var preDisabled = HookGuard.Disabled.Count;
                if (preDisabled > 0)
                    Core.Log.Warning($"[Health] 필수 패치 정상 ({s_requiredPatches.Length}종 + Locate {locate}건, 전체 {total}개 메서드, 단 바인딩 실패로 꺼진 선택 훅 {preDisabled}개)");
                else
                    Core.Log.Msg($"[Health] 필수 패치 정상 ({s_requiredPatches.Length}종 + Locate {locate}건, 전체 {total}개 메서드)");
                return;
            }
            DisableCustomSongs($"필수 패치 누락 {string.Join(", ", missing)}");
        }
        catch (Exception e)
        {
            // 점검 자체의 실패로 정상 기능을 막지 않는다
            Core.Log.Warning($"[Health] 필수 패치 점검 실패(주입은 유지): {e.Message}");
        }
    }

    private static HashSet<string> CollectPatchedMethods(out int locate, out int total)
    {
        var patched = new HashSet<string>();
        var sigSb = new System.Text.StringBuilder(64);
        locate = 0;
        total = 0;
        foreach (var m in Core.Patcher.GetPatchedMethods())
        {
            if (m == null) continue;
            total++;
            if (AddPatchedSignature(m, patched, sigSb)) locate++;
        }
        return patched;
    }

    private static bool AddPatchedSignature(System.Reflection.MethodBase method, HashSet<string> patched, System.Text.StringBuilder sigSb)
    {
        string name;
        string declName;
        try
        {
            name = method.Name;
            declName = method.DeclaringType?.Name;
        }
        catch
        {
            return false;
        }
        var baseName = $"{declName}.{name}";
        patched.Add(baseName);
        try
        {
            var parms = method.GetParameters();
            sigSb.Clear().Append(baseName).Append('(');
            for (int i = 0; i < parms.Length; i++)
            {
                if (i > 0) sigSb.Append(',');
                sigSb.Append(parms[i].ParameterType.Name);
            }
            sigSb.Append(')');
            patched.Add(sigSb.ToString());
        }
        catch
        {
            // 인자 메타데이터 조회 실패 시 기본 이름(baseName)만 유지하고 나머지 메서드 점검을 이어간다
        }
        return name == "Locate";
    }

    private static void CheckOfflinePatches(HashSet<string> patched)
    {
        if (!Offline.Enabled) return;
        var missing = new List<string>();
        foreach (var name in s_offlineRequiredPatches)
            if (!patched.Contains(name)) missing.Add(name);
        if (missing.Count == 0)
            Core.Log.Msg($"[Health] 오프라인 모드 필수 패치 정상 ({s_offlineRequiredPatches.Length}종)");
        else
            Core.Log.Error($"[Health] 오프라인 모드 필수 패치 누락: {string.Join(", ", missing)} — 스팀 없이 기동하지 못하거나 로그인에서 멈출 수 있습니다. " +
                           "게임 업데이트 후라면 모드를 다시 빌드하고, 그 전까지는 config.txt OfflineMode=0으로 스팀에서 실행하세요.");
    }

    /// <summary>마지막 커스텀 곡 플레이에서 호출되지 않은 핵심 훅. 다 불렸으면 빈 문자열, 플레이가 아직 안 끝났으면 null (무인 점검이 읽는다).</summary>
    public static volatile string LastPlayMissing;

    public static void BeginPlay(CustomSong song)
    {
        LastPlayMissing = null;
        lock (s_lock)
        {
            s_playing = song;
            s_fired.Clear();
        }
    }

    public static void Mark(string hook)
    {
        if (string.IsNullOrEmpty(hook)) return;
        lock (s_lock)
        {
            if (s_playing != null) s_fired.Add(hook);
        }
    }

    /// <summary>플레이 씬 종료 시 호출. 이번 커스텀 곡에서 호출되지 않은 핵심 훅을 경고한다.</summary>
    public static void ReportPlay()
    {
        CustomSong song;
        bool locate, parse, music, video;
        lock (s_lock)
        {
            song = s_playing;
            s_playing = null;
            if (song == null) return;
            locate = s_fired.Contains("Locate");
            parse = s_fired.Contains("Parse");
            music = s_fired.Contains("Music");
            video = s_fired.Contains("Video");
        }
        var missing = new List<string>();
        // 63차: MusicPath/VideoPath는 캐시가 만료되면 파일 존재 확인(최대 12회 File.Exists)을 한다 → 다른 스레드의 Mark가 기다리지 않게 락 밖에서
        if (!locate) missing.Add("리소스 주소 치환(Locate)");
        if (!parse) missing.Add("차트 교체(PatternParser.Parse)");
        if (!music && song.MusicPath != null) missing.Add("음원 교체(SoundData.FromHEAudioClip)");
        if (!video && song.VideoPath != null) missing.Add("BGA 교체(BGAPlayer.SetClip)");
        LastPlayMissing = string.Join(", ", missing);
        var disabled = HookGuard.Disabled;
        if (disabled.Count > 0) Core.Log.Warning($"[Health] 바인딩 실패로 꺼진 훅: {string.Join(", ", disabled)}");
        if (missing.Count == 0) Core.Log.Msg($"[Health] {song.Id} 핵심 훅 호출 정상");
        else Core.Log.Warning($"[Health] {song.Id}에서 호출되지 않은 훅(도중에 나간 경우 무시): {string.Join(", ", missing)}");
    }
}
