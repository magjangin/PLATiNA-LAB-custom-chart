using Il2CppHighendGames.HEAudio;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main;
using Il2CppPlatinaLab.Main.Catalog;
using Il2CppPlatinaLab.Main.Director;
using Il2CppPlatinaLab.Main.PatternData;
using Il2CppPlatinaLab.Main.Preference;
using Il2CppPlatinaLab.Main.Select.Mode;
using Il2CppPlatinaLab.Main.UI;
using UnityEngine;

namespace PLATiNALAB.Mod;

/// <summary>
/// 무인 실기 점검 (config.txt SmokeTest=1, 기본 꺼짐. 실행과 설정 복원은 tools/smoke.ps1이 한다).
///
/// 게임이 업데이트되면 빌드와 하네스는 통과하는데 게임 안에서만 멈추는 일이 반복됐다(빌드 27621406 이식 때 세 곳).
/// 그래서 사람 손 없이 한 바퀴를 돌려 본다:
///   타이틀 → 메인 메뉴 → 선곡(custom 카테고리) → 커스텀 곡 → 결과 → 다시 하기 → 결과 → 선곡 복귀 → 공식 곡 → 결과 → 선곡 복귀.
/// 화면을 넘길 때는 버튼이 부르는 게임 메서드를 그대로 부르므로 사람이 하는 것과 같은 길을 지난다.
/// 끝나면 [SmokeTest] PASS 또는 [SmokeTest] FAIL 한 줄을 남긴다.
///
/// 켜져 있는 동안에는 이번 실행에만 OfflineMode=1·AutoPlay=1·AllPerfect=0을 강제한다(ModConfig.Load).
/// 오프라인 모드라 서버로는 아무것도 보내지 않는다. 게임 소리를 끄고, 창이 뒤에 있어도 돌게 하고, 그동안 키보드·마우스 입력은 받지 않는다.
/// </summary>
internal static class SmokeTest
{
    private const string Hook = "SmokeTest";
    private const string DescribeHook = "SmokeTest.DescribeScreen";

    private enum Step { Boot, Title, MainMenu, SongSelect, SongHold, PlayStart, Playing, Result, Done }

    // 게임 값 타입은 필드로 두지 않는다(HookGuard 규칙) → 게임 enum 값은 쓰는 곳에서 비교한다
    private const int RoundCustom = 0, RoundRetry = 1, RoundOfficial = 2;

    private const long TickMs = 250;
    private const long BootTimeoutMs = 300_000;   // 오랜만에 켜면 HDD에서 읽는 양이 많다
    private const long ScreenTimeoutMs = 120_000;
    private const long SettleMs = 1_500;
    private const long SongHoldMs = 4_000;        // 사람이 곡을 고르고 시작을 누르기까지
    private const long PreviewWaitMs = 30_000;    // 그 곡의 미리듣기를 처음 읽을 때는 HDD에서 5초 넘게 걸린다
    private const long JudgeWaitMs = 45_000;      // 첫 노트가 늦게 나오는 차트를 기다리는 한도
    private const long ResultHoldMs = 4_000, PressIntervalMs = 1_500;

    public static bool Enabled { get; private set; }

    private static Step s_step = Step.Done;
    private static int s_round, s_phase;
    private static long s_nextTick, s_stepStart, s_deadline, s_startedAt;
    private static long s_readySince, s_nextPress, s_playingSince, s_probeAt;
    private static CustomChart s_chart;
    private static bool s_officialSkipped, s_inputLocked;
    private static string s_lastError;
    private static SmokeSample s_sample;
    private static float[] s_savedVolumes;
    private static readonly List<string> s_notes = new();

    /// <summary>설정을 읽고 오프라인 모드가 정해진 뒤 한 번 부른다.</summary>
    public static void Init()
    {
        if (!ModConfig.SmokeTest) return;
        if (!Offline.Enabled)
        {
            Core.Log.Warning("[SmokeTest] FAIL — 오프라인 모드로 켜지지 않아 점검을 하지 않습니다 (서버로 기록을 보내지 않기 위함)");
            return;
        }
        Enabled = true;
        s_startedAt = Environment.TickCount64;
        // 첫 프레임 전에 창이 뒤로 가도 멈추지 않게 미리 켠다 (tools/smoke.ps1이 창을 뒤로 보낸다)
        try { Application.runInBackground = true; }
        catch (Exception e) { Core.Log.Warning($"[SmokeTest] 뒤에서 돌기 설정 실패: {e.Message}"); }
        Core.Log.Msg("[SmokeTest] 무인 점검을 시작합니다. 오프라인·오토 플레이·소리 끔으로 커스텀 곡을 두 번, 공식 곡을 한 번 플레이합니다 (config.txt SmokeTest=1).");
        Go(Step.Boot, BootTimeoutMs);
    }

    /// <summary>메인 스레드 매 프레임 (Core.OnUpdate). 점검 중이 아니면 불리언 하나만 읽는다.</summary>
    public static void Update()
    {
        if (!Enabled || s_step == Step.Done) return;
        long now = Environment.TickCount64;
        if (now < s_nextTick) return;
        s_nextTick = now + TickMs;
        if (HookGuard.IsDisabled(Hook))
        {
            Fail("게임 멤버가 바뀌어 점검 코드를 실행할 수 없습니다 ([HookGuard] SmokeTest 줄 확인)");
            return;
        }
        try
        {
            KeepRunningQuietly();
            Tick(now);
            s_lastError = null;
        }
        catch (Exception e)
        {
            // 화면이 바뀌는 순간의 일시적 예외일 수 있어 시간 초과까지 다시 시도하고, 계속되면 마지막 예외를 이유로 남긴다
            HookGuard.Fail(Hook, e);
            s_lastError = $"{e.GetType().Name}: {e.Message}";
        }
        if (s_step != Step.Done && now > s_deadline)
            Fail($"'{StepName(s_step)}' 단계에서 {(s_deadline - s_stepStart) / 1000}초를 넘겼습니다 ({DescribeScreen()})" +
                 (s_lastError != null ? $" — 마지막 예외 {s_lastError}" : ""));
    }

    private static void Tick(long now)
    {
        switch (s_step)
        {
            case Step.Boot: TickBoot(); break;
            case Step.Title: TickTitle(now); break;
            case Step.MainMenu: TickMainMenu(now); break;
            case Step.SongSelect: TickSongSelect(now); break;
            case Step.SongHold: TickSongHold(now); break;
            case Step.PlayStart: TickPlayStart(now); break;
            case Step.Playing: TickPlaying(now); break;
            case Step.Result: TickResult(now); break;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void TickBoot()
    {
        if (UnityEngine.Object.FindObjectOfType<TitleDirector>() is not null) { Go(Step.Title, ScreenTimeoutMs); return; }
        // 로고는 그대로 두고, 오프닝 영상은 게임이 넘기기를 허용할 때 사람이 키를 누른 것과 같은 길로 넘긴다
        var start = UnityEngine.Object.FindObjectOfType<StartDirector>();
        if (start is not null && start._isOpeningSkippable) start.SkipOpening();
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void TickTitle(long now)
    {
        var title = UnityEngine.Object.FindObjectOfType<TitleDirector>();
        // 누가 먼저 키를 눌러 넘겼으면 그 화면에서 이어 간다
        if (title is null && UnityEngine.Object.FindObjectOfType<MainMenuDirector>() is not null) { Go(Step.MainMenu, ScreenTimeoutMs); return; }
        if (!Settled(title is not null && title._isKeyInputReady && !title._isLoadNextScene, now, SettleMs)) return;
        if (TimingProbe.Compare(GameNoteTimes()) is { } mismatch) { Fail($"게임의 박자 계산이 모드와 다릅니다: {mismatch}"); return; }
        s_notes.Add("변속·변박·정지 시각 일치");
        title.ProceedAsync();
        Go(Step.MainMenu, ScreenTimeoutMs);
    }

    /// <summary>시험 차트(TimingProbe)를 게임의 해석기에 넣어 게임이 계산한 노트 시각(ms)을 읽는다.</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static List<double> GameNoteTimes()
    {
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(TimingProbe.Chart());
        var times = new List<double>();
        CustomCharts.Handling = true; // 해석 훅이 시험 차트에 손대지 않게
        try
        {
            // 실제 형식은 Entity[]다. 배열을 IEnumerable로 열거하면 구조체 열거자가 인터롭을 거치며 바로 끝나 버리므로 배열로 읽는다
            var entities = PatternParser.Parse(CustomCharts.ToStream(bytes)).Entities.Cast<Il2CppReferenceArray<Entity>>();
            foreach (var entity in entities)
                if (entity.TryCast<NoteEntity>() is { } note) times.Add(note.TimingMicroSec / 1000.0);
        }
        finally { CustomCharts.Handling = false; }
        return times;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void TickMainMenu(long now)
    {
        if (SongSelectDirector.Instance is { WasCollected: false }) { BeginRound(RoundCustom); return; } // 누가 먼저 눌러 들어갔다
        var menu = UnityEngine.Object.FindObjectOfType<MainMenuDirector>();
        // 버튼 목록은 화면 아래 버튼 줄이 들고 있다 (MainMenuDirector._buttons는 게임이 쓰지 않는 빈 필드)
        var buttons = menu is not null && menu._isReady ? menu._orchestrator?._modeButtonContainer?.Buttons : null;
        if (!Settled(buttons is not null && buttons.Length > 0, now, SettleMs)) return;
        foreach (var button in buttons)
        {
            if (button is null || button._menuModeType != MenuModeType.SongSelect) continue;
            if (!button.HasUnlocked) { Fail("메인 메뉴의 선곡 버튼이 잠겨 있습니다"); return; }
            menu._orchestrator.LoadNextScene(button);
            BeginRound(RoundCustom);
            return;
        }
        Fail($"메인 메뉴의 버튼 {buttons.Length}개 중에 선곡 버튼이 없습니다");
    }

    /// <summary>선곡 화면: 도착 확인 → 4라인 모드 → 카테고리 → 곡. 한 가지를 바꿀 때마다 화면이 가라앉기를 기다린다.</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void TickSongSelect(long now)
    {
        var select = SongSelectDirector.Instance;
        if (!Settled(select is not null && !select.WasCollected && select.IsActiveLayer && !select.IsGameStart && !select.IsSelectionPending, now, SettleMs)) return;
        switch (s_phase)
        {
            case 0: // 결과 화면에서 돌아온 것이면 방금 친 곡에 그대로 있어야 한다
                var selector = select.PlayTargetSelector;
                if (selector is null || selector.WasCollected) return;
                var focused = selector.FocusedSong?.SongId;
                if (s_round == RoundOfficial)
                {
                    if (s_chart != null && focused != s_chart.Song.Id) { Fail($"선곡으로 돌아왔지만 커서가 방금 친 커스텀 곡이 아닙니다 ({focused})"); return; }
                }
                else if (s_round > RoundOfficial) { Pass(); return; }
                if (!PickTarget()) return;
                Next(now);
                return;
            case 1:
                var modeManager = select.ModeManager;
                if (modeManager is null || modeManager.WasCollected) return;
                Next(now);
                if (modeManager.GameMode != GameModeType.FourLines) select.ChangeGameMode(GameModeType.FourLines);
                return;
            case 2:
                if (s_round == RoundOfficial)
                {
                    Next(now);
                    select.MoveToAllCategory();
                }
                else
                {
                    var carousel = select._categoryCarouselController;
                    if (carousel is null || carousel.WasCollected) return;
                    Next(now);
                    carousel.SnapToCenterByKey(CustomSongs.CategoryTag);
                }
                return;
            case 3:
                if (now < s_nextPress) return;
                s_nextPress = now + PressIntervalMs;
                if (!select.TryChangeSelectedPattern(new Pattern(TargetPatternId))) return; // 목록이 아직 그 카테고리로 안 바뀌었으면 다시
                Next(now);
                return;
            default:
                if (focusedIsTarget(select)) { Go(Step.SongHold, ScreenTimeoutMs); return; }
                s_phase = 3;
                return;
        }

        static bool focusedIsTarget(SongSelectDirector d) =>
            d.PlayTargetSelector is { WasCollected: false } sel && sel.FocusedSong?.SongId == TargetSongId;
    }

    private static string TargetSongId => s_round == RoundOfficial ? CustomSongs.s_baseSongId : s_chart?.Song.Id;
    private static int TargetPatternId => s_round == RoundOfficial ? CustomSongs.BasePatternId : s_chart?.PatternIndex ?? 0;

    /// <summary>이번 판에 칠 곡을 정한다. 공식 곡은 이 PC에서 보유가 확인된 경우에만 친다(아니면 상점이 열린다).</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static bool PickTarget()
    {
        if (s_round != RoundOfficial)
        {
            foreach (var song in CustomSongs.All)
                foreach (var chart in song.Charts)
                    if (chart.GameDifficulty != null) { s_chart = chart; return true; }
            Fail(CustomSongs.All.Count == 0 ? "hwa 폴더에 커스텀 곡이 없습니다" : "게임에 들어간 커스텀 차트가 없습니다");
            return false;
        }
        if (!string.IsNullOrEmpty(CustomSongs.s_baseSongId) &&
            SongService.Instance?.GetAvailableState(new Song(CustomSongs.s_baseSongId))?.IsAvailable == true) return true;
        s_officialSkipped = true;
        s_notes.Add($"공식 곡은 건너뜀 (보유 기록 없음: {CustomSongs.s_baseSongId ?? "기반 곡 없음"})");
        Pass();
        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void TickSongHold(long now)
    {
        if (now - s_stepStart < SongHoldMs) return;
        var select = SongSelectDirector.Instance;
        if (select is null || !select.IsActiveLayer || select.IsSelectionPending) return;
        var selector = select.PlayTargetSelector;
        if (selector is null || selector.WasCollected) return;
        var focused = selector.FocusedSong?.SongId;
        if (focused != TargetSongId) { Fail($"고른 곡이 {TargetSongId} → {focused}(으)로 바뀌었습니다"); return; }
        var preview = select.PreviewManager?._previewSoundController;
        long waited = now - s_stepStart;
        if (preview?._currentPlayback is not { } playback || !playback.IsPlaying)
        {
            if (waited > PreviewWaitMs) Fail($"{focused}의 미리듣기가 {PreviewWaitMs / 1000}초 안에 재생되지 않았습니다");
            return;
        }
        string note = $"선곡 {focused}: 미리듣기 재생 중(고른 지 {waited / 1000.0:0.0}초)";
        Core.Log.Msg($"[SmokeTest] {note}");
        s_notes.Add(note);
        Go(Step.PlayStart, ScreenTimeoutMs);
        select.TryGameStart();
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void TickPlayStart(long now)
    {
        var play = PlayDirector.Instance;
        if (play is null || play.WasCollected || !play.IsGameStarted || play._patternPlayer is not { } player || !player.IsRunning) return;
        var current = CustomSongs.Current;
        if (s_round == RoundOfficial ? current != null : current != s_chart)
        {
            Fail($"시작한 곡이 고른 곡이 아닙니다 (모드가 보는 곡: {current?.Key ?? "공식 곡"})");
            return;
        }
        s_playingSince = now;
        s_probeAt = 0;
        Go(Step.Playing, JudgeWaitMs + ScreenTimeoutMs);
    }

    /// <summary>곡이 시작되고 얼마 뒤 노트·시계·음악·영상·판정을 재고, 이상이 없으면 곡 끝으로 넘긴다.</summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void TickPlaying(long now)
    {
        var play = PlayDirector.Instance;
        if (play is null || play.WasCollected || play._patternPlayer is not { } player) { Fail("플레이 화면이 도중에 사라졌습니다"); return; }
        var stats = play.PlayStatCollection;
        if (stats is null || stats.WasCollected) return;
        var total = stats.GetTotal();
        int judged = total.PerfectHigh + total.Perfect + total.Great + total.Good + total.Miss;
        long played = now - s_playingSince;
        if (s_probeAt == 0)
        {
            if (played < (s_round == RoundRetry ? 6_000 : 12_000)) return;
            if (judged == 0 && played < JudgeWaitMs) return; // 첫 노트가 아직 안 나왔을 수 있다
            s_probeAt = now;
            s_sample = new SmokeSample { Name = RoundName(s_round), ClockBeforeMs = player.CurrentTimeMilliseconds };
            return;
        }
        if (now - s_probeAt < 1_000) return;

        var s = s_sample;
        s.ClockAfterMs = player.CurrentTimeMilliseconds;
        s.NoteCount = player.TotalNotes;
        s.MusicPlaying = player._playback is { } playback && playback.IsPlaying;
        s.PerfectHigh = total.PerfectHigh; s.Perfect = total.Perfect; s.Great = total.Great; s.Good = total.Good; s.Miss = total.Miss;
        var video = play._bgaPlayer?._videoPlayer;
        bool bgaOn = SystemPreferenceManager.Instance?.GamePlay?.PlayBGA != false;
        var path = s_round == RoundOfficial ? null : s_chart.Song.VideoPath;
        if (path != null)
        {
            s.VideoExpected = bgaOn;
            s.VideoUrlOk = video is not null && string.Equals(video.url, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            // 공식 곡: 영상이 있는 곡이면 돌고 있어야 한다
            s.VideoExpected = bgaOn && video is not null && video.clip is not null;
            s.VideoUrlOk = true;
        }
        s.VideoPlaying = video is not null && video.isPlaying;

        var problems = SmokeVerdict.Problems(s);
        string line = SmokeVerdict.Describe(s);
        if (problems.Count > 0) { Fail($"{string.Join(", ", problems)} | {line}"); return; }
        Core.Log.Msg($"[SmokeTest] 인게임 확인 — {line}");
        s_notes.Add(line);

        // 남은 곡을 다 기다리지 않고 결과 화면으로 간다. 게임의 종료 감시(GameEndWatcher)가 보는 표시를 세우면
        // 곡이 끝났을 때와 똑같이 기록 정리 → SendGameEnd(모드가 로컬 결과로 대답) → 결과 화면으로 이어진다.
        player.IsEnded = true;
        Go(Step.Result, ScreenTimeoutMs);
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void TickResult(long now)
    {
        var result = ResultDirector.Instance;
        bool gone = result is null || result.WasCollected || result == null;
        // 누른 뒤 화면이 사라졌으면 넘어간 것이다 (장면이 바뀌는 순간이 점검 간격보다 짧아 LoadingNextScene을 못 볼 수 있다)
        if (s_phase == 2 && (gone || result._state == ResultDirector.ResultDirectorState.LoadingNextScene)) { LeaveResult(); return; }
        if (!Settled(!gone && result.IsScoreDataReady, now, ResultHoldMs)) return;
        if (s_phase == 0)
        {
            int shown = result.Pattern._PatternId_k__BackingField;
            if (shown != TargetPatternId) { Fail($"결과 화면의 패턴 번호가 {shown}입니다 (친 곡은 {TargetPatternId})"); return; }
            if (s_round != RoundOfficial)
            {
                var missing = ModHealth.LastPlayMissing;
                if (missing == null) return; // 플레이 화면이 아직 정리되지 않았다
                if (missing.Length > 0) { Fail($"커스텀 곡에서 호출되지 않은 훅: {missing}"); return; }
            }
            s_phase = 1;
        }
        if (now < s_nextPress) return;
        // 연출 중에 누르면 연출만 넘어가므로 다음 화면으로 갈 때까지 사람처럼 되풀이해 누른다
        s_nextPress = now + PressIntervalMs;
        s_phase = 2;
        if (s_round == RoundCustom) result.HandleRetryAsync();
        else result.HandleExitOrSubmitAsync();
    }

    private static void LeaveResult()
    {
        if (s_round != RoundCustom) { BeginRound(s_round + 1); return; }
        s_round = RoundRetry;
        Go(Step.PlayStart, ScreenTimeoutMs);
    }

    private static void BeginRound(int round)
    {
        s_round = round;
        Go(Step.SongSelect, ScreenTimeoutMs);
    }

    /// <summary>같은 화면 안의 다음 동작으로. 화면이 다시 가라앉을 때까지 기다린다.</summary>
    private static void Next(long now)
    {
        s_phase++;
        s_readySince = now;
        s_nextPress = 0;
    }

    /// <summary>조건이 끊기지 않고 <paramref name="ms"/> 동안 참이었는가.</summary>
    private static bool Settled(bool ready, long now, long ms)
    {
        if (!ready) { s_readySince = 0; return false; }
        if (s_readySince == 0) s_readySince = now;
        return now - s_readySince >= ms;
    }

    private static void KeepRunningQuietly()
    {
        if (!Application.runInBackground) Application.runInBackground = true;
        LockInput();
        Mute();
    }

    // 이 게임의 메뉴는 창이 뒤에 있어도 키를 받는다 → 사용자가 다른 창에서 친 글자에 화면이 넘어가 버린다.
    // 게임이 Steam 오버레이를 열 때 쓰는 잠금(횟수를 세므로 게임이 풀어도 우리 몫은 남는다)을 점검이 끝날 때까지 걸어 둔다.
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void LockInput()
    {
        if (s_inputLocked) return;
        InputSystemLocker.Lock();
        s_inputLocked = true;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void UnlockInput()
    {
        if (!s_inputLocked) return;
        s_inputLocked = false;
        InputSystemLocker.Unlock();
    }

    /// <summary>점검이 끝나면 소리와 입력을 돌려준다 (창을 열어 두고 이어서 만질 수 있게).</summary>
    private static void Release()
    {
        RestoreVolume();
        if (HookGuard.IsDisabled(Hook)) return;
        try { UnlockInput(); }
        catch (Exception e) { HookGuard.Fail(Hook, e); }
    }

    // 게임 enum 배열을 정적 필드에 두면 [Layout] 규칙 위반이므로 int[]로 저장한다.
    private static readonly int[] s_channelGroupIds =
    {
        (int)ChannelGroupType.OutGameBGM,
        (int)ChannelGroupType.OutGameSFX,
        (int)ChannelGroupType.InGameMusic,
        (int)ChannelGroupType.InGameSFX,
        (int)ChannelGroupType.CharacterVoice,
    };

    // 게임이 설정을 적용하며 음량을 되돌리므로 매번 다시 0으로 맞춘다. 재생 위치는 그대로 흐른다. 설정 파일은 바꾸지 않는다.
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void Mute()
    {
        if (!HEAudio.IsInitialized) return;
        s_savedVolumes ??= new float[s_channelGroupIds.Length];
        for (int i = 0; i < s_channelGroupIds.Length; i++)
        {
            var channel = HEAudio.GetChannel((ChannelGroupType)s_channelGroupIds[i]);
            if (channel is null) continue;
            float volume = channel.Volume;
            if (volume <= 0f) continue;
            s_savedVolumes[i] = volume;
            channel.Volume = 0f;
        }
    }

    private static void RestoreVolume()
    {
        if (s_savedVolumes == null || HookGuard.IsDisabled(Hook)) return;
        try { RestoreVolumeDirect(); }
        catch (Exception e) { HookGuard.Fail(Hook, e); }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(Hook)]
    private static void RestoreVolumeDirect()
    {
        for (int i = 0; i < s_channelGroupIds.Length && i < s_savedVolumes.Length; i++)
            if (s_savedVolumes[i] > 0f && HEAudio.GetChannel((ChannelGroupType)s_channelGroupIds[i]) is { } channel)
                channel.Volume = s_savedVolumes[i];
    }

    private static void Go(Step next, long timeoutMs)
    {
        s_step = next;
        s_phase = 0;
        s_readySince = s_nextPress = 0;
        s_stepStart = Environment.TickCount64;
        s_deadline = s_stepStart + timeoutMs;
        if (next != Step.Boot && next != Step.Done)
            Core.Log.Msg($"[SmokeTest] → {StepName(next)}{(next == Step.PlayStart ? $" ({RoundName(s_round)})" : "")}");
    }

    private static string RoundName(int round) => round switch
    {
        RoundCustom => "커스텀 곡",
        RoundRetry => "다시 하기",
        _ => "공식 곡"
    };

    private static string StepName(Step step) => step switch
    {
        Step.Boot => "시작·오프닝",
        Step.Title => "타이틀",
        Step.MainMenu => "메인 메뉴",
        Step.SongSelect => "선곡 화면",
        Step.SongHold => "곡 고르기",
        Step.PlayStart => "플레이 시작",
        Step.Playing => "플레이 중",
        Step.Result => "결과 화면",
        _ => "끝"
    };

    private static string DescribeScreen()
    {
        string scene = "?";
        try { scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name; } catch { }
        if (HookGuard.IsDisabled(DescribeHook)) return $"장면 {scene}, 하위 단계 {s_phase}";
        try { return $"장면 {scene}, 하위 단계 {s_phase}{DescribeDirectors()}"; }
        catch (Exception e)
        {
            HookGuard.Fail(DescribeHook, e);
            return $"장면 {scene}, 하위 단계 {s_phase}";
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(DescribeHook)]
    private static string DescribeDirectors()
    {
        var sb = new System.Text.StringBuilder();
        if (UnityEngine.Object.FindObjectOfType<TitleDirector>() is { } title)
            sb.Append($", 타이틀 입력={title._isKeyInputReady} 이동={title._isLoadNextScene}");
        if (UnityEngine.Object.FindObjectOfType<MainMenuDirector>() is { } menu)
            sb.Append($", 메뉴 준비={menu._isReady}");
        if (SongSelectDirector.Instance is { WasCollected: false } select)
        {
            var modeText = select.ModeManager is { WasCollected: false } mm ? ((int)mm.GameMode).ToString() : "?";
            var songText = select.PlayTargetSelector is { WasCollected: false } sel ? sel.FocusedSong?.SongId : null;
            sb.Append($", 선곡 입력층={select.IsActiveLayer} 고르는 중={select.IsSelectionPending} 시작됨={select.IsGameStart} 모드={modeText} 곡={songText}");
        }
        if (PlayDirector.Instance is { WasCollected: false } play)
            sb.Append($", 플레이 준비={play.IsGameReady} 시작={play.IsGameStarted} 끝={play._patternPlayer?.IsEnded}");
        if (ResultDirector.Instance is { WasCollected: false } result)
            sb.Append($", 결과 자료={result.IsScoreDataReady} 상태={(int)result._state}");
        return sb.ToString();
    }

    private static string DescribeHooks()
    {
        var bad = new List<string>(SafePatcher.Failed);
        foreach (var hook in HookGuard.Disabled) bad.Add(hook);
        if (!ModHealth.CustomSongsAllowed) bad.Add("커스텀 곡 주입 꺼짐");
        return bad.Count == 0 ? $"훅 묶음 {SafePatcher.Applied}개 정상" : $"훅 이상 {bad.Count}개: {string.Join(", ", bad)}";
    }

    private static bool HooksHealthy => SafePatcher.Failed.Count == 0 && HookGuard.Disabled.Count == 0 && ModHealth.CustomSongsAllowed;

    private static void Pass()
    {
        Go(Step.Done, 0);
        Release();
        // 훅이 빠진 채 한 바퀴를 돈 것은 합격이 아니다 (서버 우회·오프라인처럼 화면에 안 보이는 기능이 빠졌을 수 있다)
        string line = $"{string.Join(" | ", s_notes)} | 결과·다시 하기·선곡 복귀 정상{(s_officialSkipped ? " (공식 곡 제외)" : "")} | {DescribeHooks()} | {(Environment.TickCount64 - s_startedAt) / 1000}초";
        if (HooksHealthy) Core.Log.Msg($"[SmokeTest] PASS — {line}");
        else Core.Log.Warning($"[SmokeTest] FAIL — {line}");
    }

    private static void Fail(string reason)
    {
        s_step = Step.Done;
        Release();
        string done = s_notes.Count > 0 ? $" | 여기까지 정상: {string.Join(" | ", s_notes)}" : "";
        Core.Log.Warning($"[SmokeTest] FAIL — {reason}{done} | {DescribeHooks()}");
    }
}
