using HarmonyLib;
using Il2CppCysharp.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main.Catalog;
using Il2CppPlatinaLab.Main.Endpoint;
using Il2CppPlatinaLab.Main.Endpoint.Model;
using Il2CppPlatinaLab.Main.Record.Score;
using Il2CppPlatinaLab.Main.Record.Score.Schema;
using Il2CppPlatinaLab.Main.SceneLoader;

namespace PLATiNALAB.Mod;

/// <summary>
/// 커스텀 곡은 서버에 없는 패턴 번호라 RequestGameStart가 "서버와의 통신 과정에서 오류" 팝업으로 거부된다.
/// 커스텀 패턴이면 서버 호출을 건너뛰고 로컬에서 완료된 UniTask를 돌려준다. 점수는 서버로 보내지 않는다 (원곡/랭킹 오염 방지).
/// OfflineMode=1(<see cref="Offline.Enabled"/>)이면 공식 곡도 같은 로컬 경로를 탄다 (서버가 없는 독립 실행).
/// OfflineMode=0이면 공식 곡은 게임 원본대로 서버와 통신한다 (decf3b7에서 무조건 로컬로 바뀌었던 것을 19차 감사에서 되돌림).
/// </summary>
internal static class OfflineSession
{
    public const string Token = "platinalab-mod-custom-offline";
}

[HarmonyPatch(typeof(InGameSurface), nameof(InGameSurface.RequestGameStart))]
internal static class InGameSurface_RequestGameStart_Patch
{
    private const string Hook = "InGameSurface.RequestGameStart";

    /// <summary>
    /// 모든 곡의 게임 시작에서 불린다. 로컬 세션을 만드는 게임 타입 참조는 StartLocal로 격리해서,
    /// 업데이트로 그 타입이 바뀌어도 일반 곡 시작은 원본대로 진행된다 (HookGuard 설명 참고).
    /// </summary>
    private static bool Prefix(int patternId, ref UniTask<SurfaceResult<GameSessionResult>> __result)
    {
        var chart = CustomSongs.ByPatternIndex(patternId);
        CustomSongs.Current = chart;
        CustomSongs.LastStarted = chart; // 로컬 세션을 못 만들어도 커스텀 곡 결과는 서버로 보내지 않도록 기록
        if (chart == null)
        {
            // 공식 곡: 온라인이면 원본(서버). 오프라인이면 아래 로컬 세션.
            if (!Offline.Enabled || HookGuard.IsDisabled(Hook)) return true;
        }
        else if (!ModHealth.CustomSongsAllowed || HookGuard.IsDisabled(Hook))
        {
            // 서버 우회가 안 되는 상태: 원본으로 넘긴다 (서버가 없는 패턴 번호를 거부하고 오류 팝업, 기록은 남지 않음)
            CustomSongs.Current = null;
            Core.Log.Error($"[OfflineSession] 커스텀 곡 로컬 세션을 만들 수 없는 상태라 원본 경로로 넘깁니다 (pattern {patternId})");
            return true;
        }

        try
        {
            if (chart != null)
            {
                chart.Song.RefreshMedia(); // 곡 폴더 파일을 바꿨으면 이번 플레이부터 반영
            }
            __result = StartLocal(chart);
            Core.Log.Msg($"[OfflineSession] RequestGameStart({patternId}) 로컬 세션 발급 ({(chart != null ? "커스텀" : "공식")})");
            return false;
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e, required: true)) Core.Log.Error($"[OfflineSession] RequestGameStart 래퍼 예외 발생: {e}");
            CustomSongs.Current = null;
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("InGameSurface.RequestGameStart", required: true)]
    private static UniTask<SurfaceResult<GameSessionResult>> StartLocal(CustomChart chart)
    {
        var session = new GameSessionResult();
        if (!UpdateResilience.SafeSetFieldOrProperty(session, "Token", OfflineSession.Token))
            Core.Log.Warning("[OfflineSession] 세션 Token 설정 실패: RenewGameSession이 서버로 갈 수 있음");
        var result = new UniTask<SurfaceResult<GameSessionResult>>(SurfaceResult<GameSessionResult>.Success(session));
        if (chart != null) ModHealth.BeginPlay(chart.Song);
        return result;
    }
}

[HarmonyPatch(typeof(InGameSurface), nameof(InGameSurface.RenewGameSession))]
internal static class InGameSurface_RenewGameSession_Patch
{
    private const string Hook = "InGameSurface.RenewGameSession";

    private static bool Prefix(string gameToken, ref UniTask<SurfaceResult> __result)
    {
        // 로컬 세션 토큰이거나 오프라인 모드일 때만 (온라인 공식 곡의 세션 갱신은 서버로)
        if ((gameToken != OfflineSession.Token && !Offline.Enabled) || HookGuard.IsDisabled(Hook)) return true;
        try
        {
            __result = RenewLocal();
            return false;
        }
        catch (Exception e)
        {
            HookGuard.Fail(Hook, e, required: true);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("InGameSurface.RenewGameSession", required: true)]
    private static UniTask<SurfaceResult> RenewLocal() => new(SurfaceResult.Success());
}

[HarmonyPatch(typeof(InGameSurface), nameof(InGameSurface.SendGameEnd))]
internal static class InGameSurface_SendGameEnd_Patch
{
    private const string Hook = "InGameSurface.SendGameEnd";
    private const string BuildLocalRecordHook = "OfflineSession.BuildLocalRecord";
    private const string CreateEndGameResponseHook = "OfflineSession.CreateEndGameResponse";

    /// <summary>
    /// 모든 곡의 결과 전송에서 불린다. 결과·UniTask 생성은 별도 메서드로 격리해서, 업데이트로 그 타입이 바뀌어도
    /// 일반 곡의 서버 기록 전송은 원본대로 진행된다. 커스텀 곡은 어떤 경우에도 서버로 보내지 않는다.
    /// </summary>
    private static bool Prefix(GameEndResult request, Pattern pattern, ref UniTask<SurfaceResult<FreeModePlayRecordV2>> __result)
    {
        // 패턴 번호를 못 읽으면 커스텀인지 모른다 → 방금 시작한 곡이 커스텀이었다면 서버로 보내지 않는다.
        // Current는 PlayDirector.Exit 등 정리에서 먼저 지워질 수 있어(호출 순서 미실측) 지우지 않는 LastStarted로 판정한다.
        // 한 번 꺼진 뒤에는 IsCustom을 다시 시도하지 않아 일반 곡 결과 전송마다 예외가 반복되지 않는다.
        // Pattern.PatternId가 사전 점검에서 꺼진 경우에도 LastStarted로 커스텀 여부를 판별해 서버 전송을 막는다.
        bool custom;
        if (HookGuard.IsDisabled(Hook) || HookGuard.IsDisabled(CustomSongs.PatternIndexHook))
            custom = CustomSongs.LastStarted != null;
        else
        {
            try
            {
                custom = CustomSongs.IsCustom(pattern);
                if (!custom && HookGuard.IsDisabled(CustomSongs.PatternIndexHook))
                    custom = CustomSongs.LastStarted != null;
            }
            catch (Exception e)
            {
                HookGuard.Fail(Hook, e, required: true);
                custom = CustomSongs.LastStarted != null;
            }
        }
        // 온라인 공식 곡은 원본(서버 전송). 오프라인 모드면 공식 곡도 로컬 결과.
        if (!custom && (!Offline.Enabled || HookGuard.IsDisabled(Hook))) return true;

        if (custom) CustomSections.RegisterPlayed(CustomSongs.LastStarted);

        FreeModePlayRecordV2 localRecord = null;
        int finalScore = 0;
        if (!HookGuard.IsDisabled(BuildLocalRecordHook))
        {
            try { localRecord = BuildLocalRecord(request, pattern, out finalScore); }
            catch (Exception e)
            {
                if (!HookGuard.Fail(BuildLocalRecordHook, e))
                    Core.Log.Error($"[OfflineSession] 로컬 결과 생성 실패: {e}");
            }
        }

        if (localRecord is not null && !localRecord.WasCollected && !HookGuard.IsDisabled(Hook)) // 게임 record의 != 는 IL2CPP 호출 → 참조 비교
        {
            try
            {
                __result = Success(localRecord);
                Core.Log.Msg($"[OfflineSession] SendGameEnd 서버 전송 생략, 로컬 결과 반환 (score={finalScore})");
                return false;
            }
            catch (Exception e)
            {
                if (!HookGuard.Fail(Hook, e, required: true))
                    Core.Log.Error($"[OfflineSession] 로컬 결과 UniTask 생성 실패: {e}");
            }
        }

        if (!HookGuard.IsDisabled(Hook))
        {
            try { __result = NetworkError(); }
            catch (Exception e) { HookGuard.Fail(Hook, e, required: true); }
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("InGameSurface.SendGameEnd", required: true)]
    private static UniTask<SurfaceResult<FreeModePlayRecordV2>> Success(FreeModePlayRecordV2 record) =>
        new(SurfaceResult<FreeModePlayRecordV2>.Success(record));

    [MethodImpl(MethodImplOptions.NoInlining), Guarded("InGameSurface.SendGameEnd", required: true)]
    private static UniTask<SurfaceResult<FreeModePlayRecordV2>> NetworkError() =>
        new(SurfaceResult<FreeModePlayRecordV2>.NetworkError());

    private const string FinalScoreDirectHook = "OfflineSession.ReadFinalScoreDirect";

    private static int FinalScore(GameEndResult request)
    {
        if (request is null || request.WasCollected) return 0;
        if (!HookGuard.IsDisabled(FinalScoreDirectHook))
        {
            try { return ReadFinalScoreDirect(request); }
            catch (Exception e) { HookGuard.Fail(FinalScoreDirectHook, e); }
        }
        return Math.Max(
            UpdateResilience.SafeGetFieldOrProperty(request, "Score", 0),
            UpdateResilience.SafeGetFieldOrProperty(request, "FinalScore", 0));
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(FinalScoreDirectHook)]
    private static int ReadFinalScoreDirect(GameEndResult request) => Math.Max(request.Score, request.FinalScore);

    /// <summary>
    /// 서버 응답 없이 결과 화면에 넘길 레코드를 만든다.
    /// RecordUpdateHelper.UpdatePatternRecordAndBuildSnapshot은 세이브에 패턴 990001 기록을 남기므로 쓰지 않고,
    /// 스냅샷은 Record* 메서드로 직접 채운다 (이전 값 0 → 이번 값).
    /// 직접 생성자 호출은 CreateRecordDirect로 분리했다. 같은 메서드에 두면 시그니처가 바뀔 때 JIT 단계에서 메서드 전체가 실패해 Reflection 폴백에 도달하지 못한다.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining), Guarded(BuildLocalRecordHook)]
    private static FreeModePlayRecordV2 BuildLocalRecord(GameEndResult request, Pattern pattern, out int finalScore)
    {
        // SectionDetailPanelController NRE 방지: SectionRecords가 null이면 빈 배열 할당 (내부에서 예외 격리)
        EnsureSectionRecords(request);

        finalScore = FinalScore(request);
        // 서버 응답에 들어 있던 정확도/P.A.T.C.H.를 게임의 계산식으로 직접 구한다 (없으면 결과 화면이 0%, 랭크 C로 나옴)
        int accuracy = TryComputeAccuracy(request);
        int mastery = TryComputeMastery(pattern, accuracy);

        var response = TryCreateEndGameResponse(accuracy, mastery);
        var snapshot = new GameEndResultSnapShot();
        TryFillSnapshot(snapshot, finalScore, accuracy, mastery);

        var emptyFeatureList = new Il2CppSystem.Collections.Generic.List<Il2CppPlatinaLab.Main.Common.FeatureId>();

        // 1차: 표준 직접 생성자 호출
        if (!HookGuard.IsDisabled(CreateRecordDirectHook))
        {
            try
            {
                return CreateRecordDirect(request, snapshot, response, emptyFeatureList);
            }
            catch (Exception e)
            {
                HookGuard.Fail(CreateRecordDirectHook, e);
                Core.Log.Warning($"[OfflineSession] FreeModePlayRecordV2 직접 생성 실패, 동적 생성자 폴백: {e.Message}");
            }
        }

        // 2차: Reflection을 통한 동적 생성자 탐색 (파라미터가 가장 풍부한 생성자 우선)
        return CreateRecordViaReflection(request, snapshot, response, emptyFeatureList);
    }

    private static int TryComputeAccuracy(GameEndResult request)
    {
        if (HookGuard.IsDisabled(ComputeAccuracyHook)) return 0;
        try { return ComputeAccuracy(request); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(ComputeAccuracyHook, e))
                Core.Log.Warning($"[OfflineSession] 정확도 계산 실패 (0으로 진행): {e.Message}");
            return 0;
        }
    }

    private static int TryComputeMastery(Pattern pattern, int accuracy)
    {
        if (HookGuard.IsDisabled(ComputeMasteryHook)) return 0;
        try { return ComputeMastery(pattern, accuracy); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(ComputeMasteryHook, e))
                Core.Log.Warning($"[OfflineSession] P.A.T.C.H. 계산 실패 (0으로 진행): {e.Message}");
            return 0;
        }
    }

    private static void TryFillSnapshot(GameEndResultSnapShot snapshot, int finalScore, int accuracy, int mastery)
    {
        if (HookGuard.IsDisabled(FillSnapshotHook)) return;
        try { FillSnapshot(snapshot, finalScore, accuracy, mastery); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(FillSnapshotHook, e))
                Core.Log.Warning($"[OfflineSession] GameEndResultSnapShot 기록 예외 (기본값 진행): {e.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(BuildLocalRecordHook)]
    private static FreeModePlayRecordV2 CreateRecordViaReflection(
        GameEndResult request,
        GameEndResultSnapShot snapshot,
        EndGameResponse response,
        Il2CppSystem.Collections.Generic.List<Il2CppPlatinaLab.Main.Common.FeatureId> emptyFeatureList)
    {
        System.Reflection.ConstructorInfo[] ctors;
        try { ctors = typeof(FreeModePlayRecordV2).GetConstructors(); }
        catch (Exception e)
        {
            Core.Log.Warning($"[OfflineSession] FreeModePlayRecordV2 생성자 목록 조회 실패: {e.Message}");
            return null;
        }
        Array.Sort(ctors, static (a, b) => SafeParamCount(b).CompareTo(SafeParamCount(a)));
        foreach (var ctor in ctors)
        {
            System.Reflection.ParameterInfo[] parms;
            try { parms = ctor.GetParameters(); }
            catch { continue; }
            // 인터롭 공통 생성자(IntPtr)와 복사 생성자는 레코드를 새로 만들 수 없다
            if (parms.Length == 1 && (parms[0].ParameterType == typeof(IntPtr) || parms[0].ParameterType == typeof(FreeModePlayRecordV2))) continue;
            try
            {
                var args = new object[parms.Length];
                for (int i = 0; i < parms.Length; i++)
                {
                    var pType = parms[i].ParameterType;
                    if (pType.IsAssignableFrom(typeof(GameEndResult))) args[i] = request;
                    else if (pType.IsAssignableFrom(typeof(GameEndResultSnapShot))) args[i] = snapshot;
                    else if (pType.IsAssignableFrom(typeof(EndGameResponse))) args[i] = response;
                    else if (pType.IsAssignableFrom(typeof(Il2CppSystem.Collections.Generic.List<Il2CppPlatinaLab.Main.Common.FeatureId>))) args[i] = emptyFeatureList;
                    else args[i] = pType.IsValueType ? Activator.CreateInstance(pType) : null;
                }
                if (ctor.Invoke(args) is FreeModePlayRecordV2 record && !record.WasCollected)
                {
                    Core.Log.Msg($"[OfflineSession] FreeModePlayRecordV2 동적 생성 성공 (파라미터 {parms.Length}개)");
                    return record;
                }
            }
            catch (Exception ex)
            {
                Core.Log.Warning($"[OfflineSession] FreeModePlayRecordV2 생성자(파라미터 {parms.Length}개) 실패: {ex.GetBaseException().Message}");
            }
        }

        Core.Log.Error("[OfflineSession] FreeModePlayRecordV2를 만들 수 있는 생성자가 없음");
        return null;
    }

    private static int SafeParamCount(System.Reflection.ConstructorInfo ctor)
    {
        try { return ctor.GetParameters().Length; }
        catch { return -1; }
    }

    private const string EnsureSectionRecordsDirectHook = "OfflineSession.EnsureSectionRecordsDirect";
    private const string CreateEmptySectionRecordsHook = "OfflineSession.CreateEmptySectionRecords";

    private static void EnsureSectionRecords(GameEndResult request)
    {
        if (request is null || request.WasCollected) return;
        if (!HookGuard.IsDisabled(EnsureSectionRecordsDirectHook))
        {
            try { EnsureSectionRecordsDirect(request); return; }
            catch (Exception e) { HookGuard.Fail(EnsureSectionRecordsDirectHook, e); }
        }
        if (UpdateResilience.SafeGetFieldOrProperty<object>(request, "SectionRecords") == null && !HookGuard.IsDisabled(CreateEmptySectionRecordsHook))
        {
            try { UpdateResilience.SafeSetFieldOrProperty(request, "SectionRecords", CreateEmptySectionRecords()); }
            catch (Exception e) { HookGuard.Fail(CreateEmptySectionRecordsHook, e); }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(EnsureSectionRecordsDirectHook)]
    private static void EnsureSectionRecordsDirect(GameEndResult request)
    {
        if (request is null || request.WasCollected) return;
        var existing = request.SectionRecords;
        if (existing is null || existing.WasCollected)
            request.SectionRecords = new Il2CppReferenceArray<SectionRecord>(0);
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CreateEmptySectionRecordsHook)]
    private static object CreateEmptySectionRecords() => new Il2CppReferenceArray<SectionRecord>(0);

    private const string ComputeAccuracyHook = "OfflineSession.ComputeAccuracy";
    private const string ComputeMasteryHook = "OfflineSession.ComputeMastery";
    private const string FillSnapshotHook = "OfflineSession.FillSnapshot";
    private const string ResponseArraysHook = "OfflineSession.ResponseArrays";

    private static EndGameResponse TryCreateEndGameResponse(int accuracy, int mastery)
    {
        if (HookGuard.IsDisabled(CreateEndGameResponseHook)) return null;
        try { return CreateEndGameResponse(accuracy, mastery); }
        catch (Exception e)
        {
            if (!HookGuard.Fail(CreateEndGameResponseHook, e))
                Core.Log.Warning($"[OfflineSession] EndGameResponse 생성 실패: {e.Message}");
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CreateEndGameResponseHook)]
    private static EndGameResponse CreateEndGameResponse(int accuracy, int mastery)
    {
        var response = new EndGameResponse();
        var playResult = new PlayResult();
        bool acc = UpdateResilience.SafeSetFieldOrProperty(playResult, "NormalizedAccuracy", accuracy);
        bool mas = UpdateResilience.SafeSetFieldOrProperty(playResult, "MasteryNormalized", mastery);
        Core.Log.Msg($"[OfflineSession] 로컬 판정 계산: accuracy={accuracy} mastery={mastery} (PlayResult 설정 acc={acc}, mastery={mas})");
        response.PlayResult = playResult;
        if (!HookGuard.IsDisabled(ResponseArraysHook))
        {
            try { SetEmptyResponseArrays(response); }
            catch (Exception e)
            {
                if (!HookGuard.Fail(ResponseArraysHook, e))
                    Core.Log.Warning($"[OfflineSession] EndGameResponse 빈 배열 초기화 실패: {e.Message}");
            }
        }
        return response;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(ResponseArraysHook)]
    private static void SetEmptyResponseArrays(EndGameResponse response)
    {
        if (response is null || response.WasCollected) return;
        response.GrantedItems = new Il2CppReferenceArray<Il2CppPlatinaLab.DataModel.ItemBase>(0);
        response.UpdatedAchievements = new Il2CppReferenceArray<UserAchievementState>(0);
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(FillSnapshotHook)]
    private static void FillSnapshot(GameEndResultSnapShot snapshot, int finalScore, int accuracy, int mastery)
    {
        if (snapshot is null || snapshot.WasCollected) return;
        var zeroAccuracy = Il2CppPlatinaLab.Main.Common.Types.Accuracy.CreateFrom(0);
        var zeroMastery = Il2CppPlatinaLab.Main.Common.Types.Mastery.CreateFrom(0);
        snapshot.RecordPatternScore(0, finalScore);
        snapshot.RecordPatternAccuracy(zeroAccuracy, Il2CppPlatinaLab.Main.Common.Types.Accuracy.CreateFrom(accuracy));
        snapshot.RecordPatternMastery(zeroMastery, Il2CppPlatinaLab.Main.Common.Types.Mastery.CreateFrom(mastery));
        // 플레이어 전체 P.A.T.C.H.는 로컬 결과로 바뀌면 안 되므로 0 → 0 유지 (커스텀 곡·오프라인 공식 곡 모두)
        snapshot.RecordTotalMastery(snapshot.PlayedGameMode, zeroMastery, zeroMastery);
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(ComputeAccuracyHook)]
    private static int ComputeAccuracy(GameEndResult request) =>
        request is null || request.WasCollected
            ? 0
            : Il2CppPlatinaLab.Main.Mastery.Utility.AccuracyV2Formula.GetAccuracyV2(request.Judge, request.WasPaused).Total;

    private const string ReadMasteryRawDirectHook = "OfflineSession.ReadMasteryRawDirect";
    private const string CreateRecordDirectHook = "OfflineSession.CreateRecordDirect";

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(ComputeMasteryHook)]
    private static int ComputeMastery(Pattern pattern, int accuracy)
    {
        if (!pattern.IsValid) return 0; // 46차: 빈 패턴이면 게임 계산식이 예외 → 매 결과마다 경고만 남기던 것을 조용히 0
        var m = Il2CppPlatinaLab.Main.Mastery.Utility.MasteryV2Formula.CalcFromPattern(pattern, accuracy);
        if (!HookGuard.IsDisabled(ReadMasteryRawDirectHook))
        {
            try { return ReadMasteryRawDirect(m); }
            catch (Exception e) { HookGuard.Fail(ReadMasteryRawDirectHook, e); }
        }
        return UpdateResilience.SafeGetFieldOrProperty(m, "ScaledRawValue", 0);
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(ReadMasteryRawDirectHook)]
    private static int ReadMasteryRawDirect(Il2CppPlatinaLab.Main.Common.Types.Mastery m) =>
        m._ScaledRawValue_k__BackingField;

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CreateRecordDirectHook)]
    private static FreeModePlayRecordV2 CreateRecordDirect(GameEndResult request, GameEndResultSnapShot snapshot, EndGameResponse response,
        Il2CppSystem.Collections.Generic.List<Il2CppPlatinaLab.Main.Common.FeatureId> features)
    {
        return new FreeModePlayRecordV2(request, snapshot, response, null, null, features);
    }
}

// --- 게임 종료 경로 정리 ---

[HarmonyPatch(typeof(Il2CppPlatinaLab.Main.Director.PlayDirector), nameof(Il2CppPlatinaLab.Main.Director.PlayDirector.Exit))]
internal static class PlayDirector_Exit_Patch
{
    private static void Prefix(bool isGameOver)
    {
        if (ModConfig.DiagnosticLogs) Core.Log.Msg($"[Diag] PlayDirector.Exit(isGameOver={isGameOver})");
    }

    private static void Postfix()
    {
        try
        {
            PlayOverlay.InPlay = false;
            PlayAssist.StopAutoPlay();
            CustomSongs.Current = null;
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[PlayDirector.Exit] 나가기 상태 정리 오류: {e.Message}");
        }
    }
}
