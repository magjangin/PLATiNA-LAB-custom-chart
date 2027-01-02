using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using PLATiNALAB.Mod;

internal static partial class PureLogicTests
{
    public static bool RunAll()
    {
        int failed = 0;
        var tmp = Path.Combine(Path.GetTempPath(), "platinalab_harness_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            failed += TestBmsConverter(tmp);
            failed += TestEncodingHelper(tmp);
            failed += TestMediaDuration(tmp);
            failed += TestJsonMapFile(tmp);
            failed += TestSongOwnershipStore();
            failed += TestSmokeVerdict();
            failed += TestHudMotion();
            failed += TestChartTiming();
            failed += TestAuditRegressions();
            failed += TestAuditRound8(tmp);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
        Console.WriteLine($"[PureLogic] 실패 {failed}건");
        return failed == 0;
    }

    /// <summary>무인 점검의 합격 판정: 정상 값은 통과하고, 어긋난 값마다 그 이유 하나가 나와야 한다.</summary>
    private static int TestSmokeVerdict()
    {
        int failed = 0;
        SmokeSample Good() => new()
        {
            Name = "커스텀 곡", NoteCount = 100, ClockBeforeMs = 12_000, ClockAfterMs = 13_000, MusicPlaying = true,
            VideoExpected = true, VideoUrlOk = true, VideoPlaying = true, PerfectHigh = 20,
        };
        void Expect(string name, Action<SmokeSample> change, string reason)
        {
            var s = Good();
            change(s);
            var got = SmokeVerdict.Problems(s);
            bool ok = reason == null ? got.Count == 0 : got.Count == 1 && got[0].Contains(reason);
            if (ok) return;
            Console.WriteLine($"   [FAIL SmokeVerdict:{name}] [{string.Join(" / ", got)}] (기대 '{reason ?? "문제 없음"}')");
            failed++;
        }
        Expect("정상", _ => { }, null);
        Expect("영상 없는 곡", s => { s.VideoExpected = s.VideoUrlOk = s.VideoPlaying = false; }, null);
        Expect("노트 없음", s => s.NoteCount = 0, "노트가 없음");
        Expect("시계 멈춤", s => s.ClockAfterMs = s.ClockBeforeMs, "흐르지 않음");
        Expect("시계 못 읽음", s => s.ClockBeforeMs = -1, "흐르지 않음");
        Expect("음악 멈춤", s => s.MusicPlaying = false, "음악이 재생되지 않음");
        Expect("다른 영상", s => s.VideoUrlOk = false, "곡 폴더 영상이 아님");
        Expect("영상 멈춤", s => s.VideoPlaying = false, "BGA가 멈춰");
        Expect("판정 없음", s => s.PerfectHigh = 0, "판정이 한 번도");
        Expect("미스", s => s.Miss = 2, "GOOD/MISS 2개");
        if (SmokeVerdict.Problems(null).Count != 1 || SmokeVerdict.Describe(null) != "측정값 없음")
        {
            Console.WriteLine("   [FAIL SmokeVerdict:null] null 측정값 처리");
            failed++;
        }
        if (SmokeVerdict.Describe(Good()) != "커스텀 곡: 노트 100개 · 곡 12.0→13.0초 · 음악 재생 중 · BGA 재생 중 · 판정 PH20/P0/GR0/GD0/M0")
        {
            Console.WriteLine($"   [FAIL SmokeVerdict:describe] {SmokeVerdict.Describe(Good())}");
            failed++;
        }
        return failed;
    }

    /// <summary>판정바·키뷰어의 짧은 반응: 누른 프레임에 바로 최대, 뗀 프레임에 바로 어두워진 뒤 정해진 시간 안에 0.</summary>
    private static int TestHudMotion()
    {
        int failed = 0;
        void Check(string name, bool ok)
        {
            if (ok) return;
            Console.WriteLine($"   [FAIL HudMotion:{name}]");
            failed++;
        }
        Check("강조 시작·끝", HudMotion.Pop(0f) == 1f && HudMotion.Pop(HudMotion.PopSeconds) == 0f && HudMotion.Pop(-1f) == 0f && HudMotion.Pop(float.NaN) == 0f);
        Check("흰빛 범위", HudMotion.Whiten(0.3f, 0f) == 0.3f && HudMotion.Whiten(0.3f, 1f) is > 0.3f and < 1f && HudMotion.Whiten(1f, 1f) == 1f);
        Check("키 색 양끝", HudMotion.KeyMix(0.2f, 0.9f, 0) == 0.2f && HudMotion.KeyMix(0.2f, 0.9f, HudMotion.KeySteps) == 0.9f);
        Check("키 탭 강조", HudMotion.KeyMix(0.2f, 0.6f, HudMotion.TapSteps) is > 0.6f and < 1f
            && HudMotion.KeyMix(0.2f, 0.6f, HudMotion.TapSteps + 5) == HudMotion.KeyMix(0.2f, 0.6f, HudMotion.TapSteps));
        Check("누름 단계", HudMotion.StepWhileHeld(0d) == HudMotion.TapSteps
            && HudMotion.StepWhileHeld(HudMotion.TapSeconds / 2d) is >= HudMotion.KeySteps and <= HudMotion.TapSteps
            && HudMotion.StepWhileHeld(HudMotion.TapSeconds) == HudMotion.KeySteps
            && HudMotion.StepWhileHeld(-0.1d) == HudMotion.KeySteps
            && HudMotion.StepWhileHeld(double.NaN) == HudMotion.KeySteps);
        var glow = new KeyGlow();
        Check("누르기 전", glow.Step(false, 1d) == 0);
        Check("누른 순간", glow.Step(true, 1.01d) == HudMotion.TapSteps
            && glow.Step(true, 1.01d + HudMotion.TapSeconds) == HudMotion.KeySteps
            && glow.Step(true, 2d) == HudMotion.KeySteps);
        Check("뗀 순간", glow.Step(false, 2.01d) == HudMotion.ReleaseStep && HudMotion.ReleaseStep < HudMotion.KeySteps);
        Check("빠지는 중", glow.Step(false, 2.01d + HudMotion.ReleaseSeconds / 2) is > 0 and < HudMotion.ReleaseStep);
        Check("다시 누름", glow.Step(true, 2.08d) == HudMotion.TapSteps);
        Check("끝", glow.Step(false, 2.09d) > 0 && glow.Step(false, 2.09d + HudMotion.ReleaseSeconds) == 0 && glow.Step(false, 2.1d) == 0);
        glow.Step(true, 3d);
        glow.Reset();
        Check("키뷰어 초기화", glow.Step(false, 3.01d) == 0 && glow.Step(true, 3.02d) == HudMotion.TapSteps);

        // 최근 판정 평균 표시: 몇 개 쌓인 뒤 평균 자리에서 나타나고, 지나치지 않고 따라가며, 판정이 끊기면 사라진다
        var trend = new OffsetTrend();
        Check("밀집도 초기", trend.Tightness == 0f);
        for (int i = 0; i < OffsetTrend.MinHits; i++)
        {
            Check("평균 표시 전", trend.Step(10d, out _) == 0f);
            trend.Add(20f, 10d);
        }
        Check("평균 첫 자리", trend.Step(10d, out float at) == 1f && Math.Abs(at - 20f) < 0.001f);
        Check("밀집도 높음", trend.Tightness > 0.99f);
        trend.Add(float.NaN, 10d);
        for (int i = 0; i < 200; i++) trend.Add(-30f, 10d);
        float previous = at;
        bool smooth = true;
        for (int i = 1; i <= 120; i++)
        {
            smooth &= trend.Step(10d + i / 120d, out at) == 1f && at <= previous && at >= -30.001f;
            previous = at;
        }
        Check("평균 따라가기", smooth && at < -29f);
        Check("평균 사라짐", trend.Step(10d + OffsetTrend.HoldSeconds + OffsetTrend.FadeSeconds, out _) == 0f);
        var spread = new OffsetTrend();
        for (int i = 0; i < 40; i++) spread.Add(i % 2 == 0 ? 40f : -40f, 10d);
        Check("밀집도 낮음", spread.Tightness >= 0f && spread.Tightness < 0.2f);
        spread.Reset();
        Check("평균 초기화", spread.Tightness == 0f && spread.Step(10d, out _) == 0f);

        // 기준선 빛: 정확한 판정이 이어질 때만 서서히 밝아지고, 빗나가면 줄며, 판정이 끊기면 사라진다
        var steady = new SteadyGlow();
        double beat = 10d;
        float lit = 0f;
        bool calm = true;
        for (int i = 0; i < 40; i++)
        {
            beat += 0.1d;
            steady.Add(true, beat);
            float alpha = steady.Step(beat);
            calm &= (i >= 5 || alpha == 0f) && alpha >= lit && alpha - lit < 0.05f && alpha <= SteadyGlow.MaxAlpha;
            lit = alpha;
        }
        Check("빛 서서히", calm && lit > SteadyGlow.MaxAlpha * 0.95f);
        steady.Add(false, beat);
        Check("빛 줄어듦", steady.Step(beat + 0.3d) < lit * 0.4f);
        Check("빛 사라짐", steady.Step(beat + OffsetTrend.HoldSeconds + OffsetTrend.FadeSeconds) == 0f);
        steady.Reset();
        Check("빛 초기화", steady.Step(beat) == 0f);
        return failed;
    }

    private static int TestEncodingHelper(string tmp)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        int failed = 0;
        var cases = new (string name, Encoding enc, string text)[]
        {
            ("utf8_bom.txt", new UTF8Encoding(true), "테스트 中文 日本語"),
            ("utf8.txt", new UTF8Encoding(false), "테스트 中文 日本語"),
            ("gbk.txt", Encoding.GetEncoding(936), "测试曲名 谱师 难度"),
            ("sjis.txt", Encoding.GetEncoding(932), "どりーむもーど テスト"),
            ("cp949.txt", Encoding.GetEncoding(949), "한글 제목 테스트"),
        };
        foreach (var (name, enc, text) in cases)
        {
            var p = Path.Combine(tmp, name);
            File.WriteAllBytes(p, enc.GetBytes(text));
            var lines = EncodingHelper.ReadAllLinesSafe(p);
            if (lines.Length != 1 || lines[0] != text)
            {
                Console.WriteLine($"   [FAIL Encoding:{name}] '{(lines.Length > 0 ? lines[0] : "")}' (기대 '{text}')");
                failed++;
            }
        }
        // 과장 UTF-8 시퀀스(0xC0 0xA1 — CP949/GBK 유효 바이트)가 UTF-8로 오판되지 않아야 한다
        var overlongBytes = new byte[] { 0xC0, 0xA1, 0xB0, 0xA1 };
        if (EncodingHelper.DetectEncoding(overlongBytes).CodePage == 65001)
        {
            Console.WriteLine("   [FAIL Encoding:overlong] 과장 UTF-8 시퀀스(0xC0 0xA1)를 UTF-8로 오판");
            failed++;
        }
        // 빈 파일 단락 회귀
        var emptyPath = Path.Combine(tmp, "empty.txt");
        File.WriteAllBytes(emptyPath, Array.Empty<byte>());
        if (EncodingHelper.ReadAllLinesSafe(emptyPath).Length != 0)
        {
            Console.WriteLine("   [FAIL Encoding:empty] 빈 파일에서 빈 배열이 아닌 값 반환");
            failed++;
        }
        // 37차: UTF-32 LE BOM이 UTF-16 LE보다 먼저 판별되어야 한다
        var utf32Path = Path.Combine(tmp, "utf32le.txt");
        var utf32Enc = new UTF32Encoding(bigEndian: false, byteOrderMark: true);
        File.WriteAllBytes(utf32Path, utf32Enc.GetPreamble().Concat(utf32Enc.GetBytes("가나다 ABC")).ToArray());
        var utf32Lines = EncodingHelper.ReadAllLinesSafe(utf32Path);
        if (utf32Lines.Length != 1 || utf32Lines[0] != "가나다 ABC")
        {
            Console.WriteLine($"   [FAIL Encoding:utf32le] '{(utf32Lines.Length > 0 ? utf32Lines[0] : "")}' (기대 '가나다 ABC')");
            failed++;
        }

        // 42차: UTF-32 BE BOM, TryReadAllLines 미존재 파일(true/빈 배열), 잠긴 파일(false/오류 메시지)
        var utf32BePath = Path.Combine(tmp, "utf32be.txt");
        var utf32BeEnc = new UTF32Encoding(bigEndian: true, byteOrderMark: true);
        File.WriteAllBytes(utf32BePath, utf32BeEnc.GetPreamble().Concat(utf32BeEnc.GetBytes("가나다 BE")).ToArray());
        if (!EncodingHelper.TryReadAllLines(utf32BePath, out var beLines, out var beErr) || beErr != null || beLines.Length != 1 || beLines[0] != "가나다 BE")
        {
            Console.WriteLine($"   [FAIL Encoding:utf32be] err={beErr} text='{(beLines.Length > 0 ? beLines[0] : "")}'");
            failed++;
        }
        if (!EncodingHelper.TryReadAllLines(Path.Combine(tmp, "nonexistent_cfg.txt"), out var missingLines, out var missingErr) || missingLines.Length != 0 || missingErr != null)
        {
            Console.WriteLine($"   [FAIL Encoding:missing] err={missingErr} len={missingLines.Length}");
            failed++;
        }
        var lockedPath = Path.Combine(tmp, "locked.txt");
        File.WriteAllText(lockedPath, "AutoPlay=1");
        using (var fs = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            if (EncodingHelper.TryReadAllLines(lockedPath, out _, out var lockErr) || string.IsNullOrEmpty(lockErr))
            {
                Console.WriteLine($"   [FAIL Encoding:locked] 잠긴 파일에서 false/오류 메시지 반환 실패 (err={lockErr})");
                failed++;
            }
        }
        // 편집기가 쓰기로 열어 둔 파일: 곡 파일은 읽고, config.txt(TryReadAllLines)는 일부러 실패해 이전 값을 지킨다
        using (new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var openLines = EncodingHelper.ReadAllLinesSafe(lockedPath);
            if (openLines.Length != 1 || openLines[0] != "AutoPlay=1" || EncodingHelper.ReadAllBytesShared(lockedPath).Length != 10
                || EncodingHelper.TryReadAllLines(lockedPath, out _, out _))
            {
                Console.WriteLine($"   [FAIL Encoding:open] 열려 있는 파일 처리 실패 (줄 {openLines.Length})");
                failed++;
            }
        }
        return failed;
    }

}
