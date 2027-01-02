using HarmonyLib;
using Il2CppPlatinaLab.Main.Director;
using Il2CppPlatinaLab.Main.InGame;
using Il2CppPlatinaLab.Main.InGame.Note;
using Il2CppPlatinaLab.Main.Record;

namespace PLATiNALAB.Mod;

/// <summary>
/// 오토 플레이 / 올 퍼펙트 (sxtg2 AutoPlayHook / AllPerfectJudgeHook 포팅).
///
/// 오토 플레이: 예전 빌드에는 게임 자체의 오토 플레이 설정(Extra = AutoPlay)이 있어 그것을 켰지만, 빌드 27621406에서 설정이 통째로 사라졌다.
///   → 노트 목록으로 누름·뗌 시각표를 만들고 제때 PatternPlayer.EnqueueInput(키, 누름, 시각)에 넣는다. 판정은 프레임이 아니라 함께 넘긴
///   시각으로 계산되므로(ShortNote.JudgeForInput 실측) 노트 시각을 그대로 넘기면 프레임 속도와 무관하게 오차가 0이다.
///   게임이 "기록 안 남김"으로 막아 주던 장치도 함께 사라졌으므로, 결과를 서버로 보내지 않는 곡(커스텀 곡, 오프라인 모드)에서만 동작한다.
///
/// 올 퍼펙트: PatternPlayer.ProcessJudgeResult(JudgeResult)에서 Judgment를 PerfectHigh로, ProcessTickResult(롱노트 틱)도 PerfectHigh로.
///   서버 랭킹이 있는 게임이라 커스텀 곡(서버에 기록을 보내지 않음, OfflineSession)에서만 동작한다.
/// </summary>
internal static class PlayAssist
{
    private const string AutoPlayHook = "PlayAssist.AutoPlay";

    public static bool AllPerfectActive => ModConfig.AllPerfect && CustomSongs.Current != null;

    private struct KeyEvent
    {
        public double TimeMs;
        public ushort Key;
        public bool Pressed;
    }

    /// <summary>같은 프레임에 넣는 입력 수 상한 (게임의 입력 버퍼를 넘치게 하지 않는다. 남은 것은 다음 프레임에 같은 시각으로 들어간다).</summary>
    private const int MaxEventsPerFrame = 24;
    /// <summary>다음 프레임이 오기 전에 지나갈 노트를 미리 넣는 여유.</summary>
    private const double LookAheadMs = 8;
    /// <summary>짧은 노트를 누르고 있는 시간 (같은 키의 다음 노트가 더 가까우면 그 중간에서 뗀다).</summary>
    private const double TapMs = 60;

    private static bool s_autoPlaying;
    private static KeyEvent[] s_events;
    private static IntPtr s_eventsPlayer;
    private static int s_nextEvent;
    private static double s_lastTimeMs;

    public static void ApplyAutoPlay()
    {
        StopAutoPlay();
        if (!ModConfig.AutoPlay || HookGuard.IsDisabled(AutoPlayHook)) return;
        if (CustomSongs.Current == null && !Offline.Enabled)
        {
            Core.Log.Warning("[AutoPlay] 공식 곡은 결과가 서버 기록으로 전송되므로 오토 플레이를 켜지 않습니다 (커스텀 곡·오프라인 모드 전용)");
            return;
        }
        s_autoPlaying = true;
        Core.Log.Msg("[AutoPlay] 켬");
    }

    public static void StopAutoPlay()
    {
        s_autoPlaying = false;
        s_events = null;
        s_eventsPlayer = IntPtr.Zero;
        s_nextEvent = 0;
        s_lastTimeMs = 0;
    }

    /// <summary>메인 스레드 매 프레임 (Core.OnUpdate). 오토 플레이가 아니면 불리언 하나만 읽는다.</summary>
    public static void Update()
    {
        if (!s_autoPlaying || HookGuard.IsDisabled(AutoPlayHook)) return;
        try { FeedInputs(); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(AutoPlayHook, e)) Core.Log.Error($"[AutoPlay] 입력 처리 실패로 끕니다: {e}");
            StopAutoPlay();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(AutoPlayHook)]
    private static void FeedInputs()
    {
        var director = PlayDirector.Instance;
        if (director is null || director.WasCollected) return;
        var player = director._patternPlayer;
        if (player is null || player.WasCollected || !player.IsRunning) return;
        double now = player.CurrentTimeMilliseconds;
        if (s_events == null || s_eventsPlayer != player.Pointer)
        {
            s_events = BuildEvents(player);
            s_eventsPlayer = player.Pointer;
            s_nextEvent = 0;
            s_lastTimeMs = now;
        }
        // 재도전으로 같은 플레이어의 시각이 처음으로 돌아가면 시각표도 되감는다
        if (now < s_lastTimeMs - 500) s_nextEvent = 0;
        s_lastTimeMs = now;
        for (int sent = 0; sent < MaxEventsPerFrame && s_nextEvent < s_events.Length; sent++)
        {
            var e = s_events[s_nextEvent];
            if (e.TimeMs > now + LookAheadMs) break;
            player.EnqueueInput(e.Key, e.Pressed, e.TimeMs);
            s_nextEvent++;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(AutoPlayHook)]
    private static KeyEvent[] BuildEvents(PatternPlayer player)
    {
        var mode = player.LineMode;
        var keys = InputStateMachine.GetKeyBindingArray(mode);
        int keyCount = keys is null || keys.WasCollected ? 0 : keys.Length;
        ushort pitchKey = InputStateMachine.GetPitchKey(mode);

        // 키마다 (시작, 끝) 목록. 끝 < 0 = 짧은 노트. 라인 번호는 랜덤·미러 적용 뒤의 HorizontalIndex(1부터)를 쓴다
        var noteList = player.NoteList;
        if (noteList is null || noteList.WasCollected) return Array.Empty<KeyEvent>();
        var byKey = new Dictionary<ushort, List<(double Start, double End)>>();
        int skipped = 0, total = 0;
        foreach (var pair in noteList)
        {
            var note = pair.Value;
            if (note is null || note.WasCollected) continue;
            total++;
            int line = note.HorizontalIndex;
            ushort key = line == PitchNote.PitchKey ? pitchKey : line >= 1 && line <= keyCount ? keys[line - 1] : (ushort)0;
            if (key == 0) { skipped++; continue; }
            if (!byKey.TryGetValue(key, out var list)) byKey[key] = list = new List<(double, double)>();
            bool isLong = note.TryCast<LongNote>() is not null;
            double startMs = note.TimeMicrosecond / 1000.0;
            if (!double.IsFinite(startMs)) { skipped++; continue; }
            double endMs = isLong ? note.EndTimeMicrosecond / 1000.0 : -1;
            list.Add((startMs, isLong && double.IsFinite(endMs) && endMs >= startMs ? endMs : -1));
        }

        var events = BuildSortedKeyEvents(byKey, total);
        Core.Log.Msg($"[AutoPlay] {mode} 노트 {total}개 → 입력 {events.Length}개{(skipped > 0 ? $" (키를 찾지 못한 노트 {skipped}개)" : "")}");
        return events;
    }

    private static KeyEvent[] BuildSortedKeyEvents(Dictionary<ushort, List<(double Start, double End)>> byKey, int totalNotes)
    {
        var events = new List<KeyEvent>(totalNotes * 2);
        foreach (var (key, notes) in byKey)
        {
            notes.Sort(static (a, b) => a.Start.CompareTo(b.Start));
            for (int i = 0; i < notes.Count; i++)
            {
                var (start, end) = notes[i];
                double release = end >= 0 ? end : start + TapMs;
                if (i + 1 < notes.Count && release >= notes[i + 1].Start) release = (start + notes[i + 1].Start) / 2;
                events.Add(new KeyEvent { TimeMs = start, Key = key, Pressed = true });
                events.Add(new KeyEvent { TimeMs = release, Key = key, Pressed = false });
            }
        }
        // 같은 시각이면 뗌을 먼저 (바로 이어지는 노트의 누름이 "이미 눌린 키"로 무시되지 않게)
        events.Sort(static (a, b) => a.TimeMs != b.TimeMs ? a.TimeMs.CompareTo(b.TimeMs) : a.Pressed.CompareTo(b.Pressed));
        return events.ToArray();
    }

    [HarmonyPatch(typeof(PlayDirector), "Awake")]
    private static class PlayDirector_Awake_Patch
    {
        private static void Prefix()
        {
            ModConfig.Load("곡 시작");
            PlayOverlay.Reset();
            PlayOverlay.InPlay = true;
            ApplyAutoPlay();
        }
    }

    [HarmonyPatch(typeof(PlayDirector), "OnDestroy")]
    private static class PlayDirector_OnDestroy_Patch
    {
        private static void Postfix()
        {
            PlayOverlay.InPlay = false;
            StopAutoPlay();
            ModHealth.ReportPlay();
        }
    }

    [HarmonyPatch(typeof(PatternPlayer), nameof(PatternPlayer.ProcessJudgeResult))]
    private static class PatternPlayer_ProcessJudgeResult_Patch
    {
        private const string Hook = "PatternPlayer.ProcessJudgeResult";
        private static int s_logged;
        private static int s_setFailureLogged;

        /// <summary>
        /// 노트마다 게임 루프 스레드에서 불린다. 판정바도 올 퍼펙트도 꺼져 있으면 아무것도 읽지 않는다
        /// (예전에는 판정바를 꺼도 판정을 모아 두기만 하고 비우지 않았다).
        /// </summary>
        private static void Prefix(JudgeResult judgeResult)
        {
            bool bar = PlayOverlay.InPlay && ModConfig.EnableJudgmentBar;
            bool allPerfect = AllPerfectActive;
            if ((!bar && !allPerfect) || judgeResult is null || HookGuard.IsDisabled(Hook)) return;
            try { Handle(judgeResult, bar, allPerfect); }
            catch (Exception e) { HookGuard.Fail(Hook, e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining), Guarded("PatternPlayer.ProcessJudgeResult")]
        private static void Handle(JudgeResult judgeResult, bool bar, bool allPerfect)
        {
            if (judgeResult.WasCollected) return;
            var judgment = judgeResult.Judgment;
            if (bar)
            {
                var id = judgeResult.Id;
                // 타이밍이 있는 판정만 판정바에 (미스·롱노트 끝 처리는 오차 의미 없음)
                if ((id == JudgeResult.IdType.ProcessShortNote || id == JudgeResult.IdType.StartProcessingLongNote)
                    && judgment != JudgmentType.Miss && judgment != JudgmentType.Undefined)
                {
                    double error = judgeResult.Error;
                    if (Volatile.Read(ref s_logged) < 5 && Interlocked.Increment(ref s_logged) <= 5)
                    {
                        Core.Log.Msg($"[JudgmentBar] 판정 {judgment} error={error} offsetMs={ReadTimingOffset(judgeResult)}");
                    }
                    PlayOverlay.RegisterHit(error, judgment);
                }
            }
            if (allPerfect && judgment != JudgmentType.PerfectHigh && judgment != JudgmentType.Undefined)
                ForcePerfect(judgeResult);
        }

        private const string SetPerfectHook = "PlayAssist.SetPerfectDirect";
        private const string TimingOffsetHook = "PlayAssist.ReadTimingOffset";

        private static double ReadTimingOffset(JudgeResult judgeResult)
        {
            if (!HookGuard.IsDisabled(TimingOffsetHook))
            {
                try { return ReadTimingOffsetDirect(judgeResult); }
                catch (Exception e) { HookGuard.Fail(TimingOffsetHook, e); }
            }
            return UpdateResilience.SafeGetFieldOrProperty(judgeResult, "TimingOffsetMilliseconds", double.NaN);
        }

        [MethodImpl(MethodImplOptions.NoInlining), Guarded(TimingOffsetHook)]
        private static double ReadTimingOffsetDirect(JudgeResult judgeResult) => judgeResult.TimingOffsetMilliseconds;

        /// <summary>
        /// 1차: 프로퍼티 세터 직접 호출. 2차(세터가 없어졌거나 실패): 이름 기반 리플렉션.
        /// 예전에는 노트마다 두 경로를 모두 실행했다 (같은 세터를 두 번 호출, 리플렉션 비용).
        /// 바인딩 실패 시 SetPerfectDirect만 비활성화해 이후 노트에서는 예외 없이 바로 리플렉션으로 간다.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining), Guarded("PatternPlayer.ProcessJudgeResult")] // 리플렉션 폴백이 JudgmentType을 박싱한다
        private static void ForcePerfect(JudgeResult judgeResult)
        {
            if (judgeResult is null || judgeResult.WasCollected) return;
            if (!HookGuard.IsDisabled(SetPerfectHook))
            {
                try
                {
                    SetPerfectDirect(judgeResult);
                    return;
                }
                catch (Exception e) { HookGuard.Fail(SetPerfectHook, e); }
            }
            if (!UpdateResilience.SafeSetFieldOrProperty(judgeResult, "Judgment", JudgmentType.PerfectHigh) && Interlocked.Exchange(ref s_setFailureLogged, 1) == 0)
            {
                Core.Log.Warning("[PlayAssist] 올 퍼펙트: JudgeResult.Judgment 설정 실패");
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining), Guarded(SetPerfectHook)]
        private static void SetPerfectDirect(JudgeResult judgeResult) => judgeResult.Judgment = JudgmentType.PerfectHigh;
    }

    [HarmonyPatch(typeof(PatternPlayer), nameof(PatternPlayer.ProcessTickResult))]
    private static class PatternPlayer_ProcessTickResult_Patch
    {
        private static void Prefix(ref JudgmentType tickResult)
        {
            if (AllPerfectActive && tickResult != JudgmentType.Undefined) tickResult = JudgmentType.PerfectHigh;
        }
    }
}
