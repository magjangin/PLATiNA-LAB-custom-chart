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

    private static int TestMediaDuration(string tmp)
    {
        int failed = 0;

        // 1) 최소 OGG Vorbis: 앞 페이지에 \x01vorbis 헤더(44100Hz), 마지막 페이지에 granule=88200 (2.0s)
        var oggPath = Path.Combine(tmp, "test.ogg");
        var ogg = new byte[128];
        Encoding.ASCII.GetBytes("OggS").CopyTo(ogg, 0);
        ogg[28] = 1;
        Encoding.ASCII.GetBytes("vorbis").CopyTo(ogg, 29);
        BinaryPrimitives.WriteInt32LittleEndian(ogg.AsSpan(40, 4), 44100);
        Encoding.ASCII.GetBytes("OggS").CopyTo(ogg, 64);
        BinaryPrimitives.WriteInt64LittleEndian(ogg.AsSpan(70, 8), 88200);
        File.WriteAllBytes(oggPath, ogg);
        var oggSec = MediaDuration.Ogg(oggPath);
        if (oggSec == null || Math.Abs(oggSec.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Ogg] {oggSec} (기대 2.0)");
            failed++;
        }

        // 1-b) 마지막 진짜 페이지 뒤에 일련번호가 다른 가짜 "OggS"(오디오 데이터 속 우연한 바이트 등)가 있어도 무시해야 한다
        var oggFakePath = Path.Combine(tmp, "test_fake_tail.ogg");
        var oggFake = new byte[160];
        ogg.CopyTo(oggFake, 0);
        Encoding.ASCII.GetBytes("OggS").CopyTo(oggFake, 128);
        BinaryPrimitives.WriteInt64LittleEndian(oggFake.AsSpan(134, 8), 999_999_999);
        BinaryPrimitives.WriteUInt32LittleEndian(oggFake.AsSpan(142, 4), 0x1234);
        File.WriteAllBytes(oggFakePath, oggFake);
        var fakeSec = MediaDuration.Ogg(oggFakePath);
        if (fakeSec == null || Math.Abs(fakeSec.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Ogg] 가짜 OggS 꼬리: {fakeSec} (기대 2.0)");
            failed++;
        }

        // 1-c) 같은 일련번호여도 header_type 예약 비트(상위 5비트)가 세워진 가짜 OggS는 무시해야 한다
        var oggBadFlagsPath = Path.Combine(tmp, "test_bad_flags_tail.ogg");
        var oggBadFlags = (byte[])oggFake.Clone();
        oggBadFlags[128 + 5] = 0x80; // header_type 예약 비트 설정
        BinaryPrimitives.WriteUInt32LittleEndian(oggBadFlags.AsSpan(142, 4), 0); // 일련번호 일치
        File.WriteAllBytes(oggBadFlagsPath, oggBadFlags);
        var badFlagsSec = MediaDuration.Ogg(oggBadFlagsPath);
        if (badFlagsSec == null || Math.Abs(badFlagsSec.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Ogg] 예약 비트 설정 가짜 OggS 꼬리: {badFlagsSec} (기대 2.0)");
            failed++;
        }

        // 2) 최소 MP4: moov(48B) > mvhd(40B, 내용 32B: version 0, timescale=1000, duration=5000 -> 5.0s)
        var mp4Path = Path.Combine(tmp, "test.mp4");
        var mp4 = new byte[48];
        BinaryPrimitives.WriteUInt32BigEndian(mp4.AsSpan(0, 4), 48);
        Encoding.ASCII.GetBytes("moov").CopyTo(mp4, 4);
        BinaryPrimitives.WriteUInt32BigEndian(mp4.AsSpan(8, 4), 40);
        Encoding.ASCII.GetBytes("mvhd").CopyTo(mp4, 12);
        BinaryPrimitives.WriteUInt32BigEndian(mp4.AsSpan(28, 4), 1000);
        BinaryPrimitives.WriteUInt32BigEndian(mp4.AsSpan(32, 4), 5000);
        File.WriteAllBytes(mp4Path, mp4);
        var mp4Sec = MediaDuration.Mp4(mp4Path);
        if (mp4Sec == null || Math.Abs(mp4Sec.Value - 5.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Mp4] {mp4Sec} (기대 5.0)");
            failed++;
        }

        // 2-b) MP4 길이 미정(duration=0xFFFFFFFF, fragmented/streamed) 및 알 수 없는 버전(2)은 null 반환
        var mp4UndefPath = Path.Combine(tmp, "test_undef.mp4");
        var mp4Undef = (byte[])mp4.Clone();
        BinaryPrimitives.WriteUInt32BigEndian(mp4Undef.AsSpan(32, 4), uint.MaxValue);
        File.WriteAllBytes(mp4UndefPath, mp4Undef);
        if (MediaDuration.Mp4(mp4UndefPath) != null)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Mp4] 길이 미정(0xFFFFFFFF)에서 null이 아닌 값 반환");
            failed++;
        }
        var mp4BadVerPath = Path.Combine(tmp, "test_badver.mp4");
        var mp4BadVer = (byte[])mp4.Clone();
        mp4BadVer[16] = 2; // mvhd version = 2 (비표준)
        File.WriteAllBytes(mp4BadVerPath, mp4BadVer);
        if (MediaDuration.Mp4(mp4BadVerPath) != null)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Mp4] 알 수 없는 mvhd 버전(2)에서 null이 아닌 값 반환");
            failed++;
        }

        // 2-b2) 50차: fragmented MP4 — mvhd duration 0, moov/mvex/mehd(version 0) fragment_duration=7000 → 7.0s
        var fragPath = Path.Combine(tmp, "test_frag.mp4");
        var frag = new byte[48 + 8 + 16];
        mp4.CopyTo(frag, 0);
        BinaryPrimitives.WriteUInt32BigEndian(frag.AsSpan(0, 4), (uint)frag.Length);
        BinaryPrimitives.WriteUInt32BigEndian(frag.AsSpan(32, 4), 0); // mvhd duration 0
        BinaryPrimitives.WriteUInt32BigEndian(frag.AsSpan(48, 4), 24);
        Encoding.ASCII.GetBytes("mvex").CopyTo(frag, 52);
        BinaryPrimitives.WriteUInt32BigEndian(frag.AsSpan(56, 4), 16);
        Encoding.ASCII.GetBytes("mehd").CopyTo(frag, 60);
        BinaryPrimitives.WriteUInt32BigEndian(frag.AsSpan(68, 4), 7000);
        File.WriteAllBytes(fragPath, frag);
        var fragSec = MediaDuration.Mp4(fragPath);
        if (fragSec == null || Math.Abs(fragSec.Value - 7.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Mp4] fragmented mehd {fragSec} (기대 7.0)");
            failed++;
        }

        // 2-c) WAV: fmt(byteRate=176400) + data(352800B) = 2.0s. Audio()가 RIFF 헤더로 WAV를 알아본다.
        var wavPath = Path.Combine(tmp, "test.wav");
        var wav = new byte[12 + 24 + 8 + 352800];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(wav.AsSpan(4, 4), (uint)(wav.Length - 8));
        Encoding.ASCII.GetBytes("WAVE").CopyTo(wav, 8);
        Encoding.ASCII.GetBytes("fmt ").CopyTo(wav, 12);
        BinaryPrimitives.WriteUInt32LittleEndian(wav.AsSpan(16, 4), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(20, 2), 1);       // PCM
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(22, 2), 2);       // 채널
        BinaryPrimitives.WriteUInt32LittleEndian(wav.AsSpan(24, 4), 44100);   // 샘플레이트
        BinaryPrimitives.WriteUInt32LittleEndian(wav.AsSpan(28, 4), 176400);  // byteRate
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(32, 2), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(34, 2), 16);
        Encoding.ASCII.GetBytes("data").CopyTo(wav, 36);
        BinaryPrimitives.WriteUInt32LittleEndian(wav.AsSpan(40, 4), 352800);
        File.WriteAllBytes(wavPath, wav);
        var wavSec = MediaDuration.Audio(wavPath);
        if (wavSec == null || Math.Abs(wavSec.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Audio] WAV {wavSec} (기대 2.0)");
            failed++;
        }
        // 2-c2) 50차: byteRate=0으로 적힌 WAV는 샘플레이트 × blockAlign(44100 × 4)으로 계산
        var wavZeroRatePath = Path.Combine(tmp, "test_zero_rate.wav");
        var wavZr = (byte[])wav.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(wavZr.AsSpan(28, 4), 0);
        File.WriteAllBytes(wavZeroRatePath, wavZr);
        var wavZrSec = MediaDuration.Audio(wavZeroRatePath);
        if (wavZrSec == null || Math.Abs(wavZrSec.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Audio] WAV byteRate=0 {wavZrSec} (기대 2.0)");
            failed++;
        }
        // 2-d) WAV data 청크가 fmt 청크보다 앞에 와도(표준 허용) 길이를 읽어야 한다
        var wavDataFirstPath = Path.Combine(tmp, "test_data_first.wav");
        var wavDf = new byte[12 + 8 + 352800 + 24];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(wavDf, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(wavDf.AsSpan(4, 4), (uint)(wavDf.Length - 8));
        Encoding.ASCII.GetBytes("WAVE").CopyTo(wavDf, 8);
        Encoding.ASCII.GetBytes("data").CopyTo(wavDf, 12);
        BinaryPrimitives.WriteUInt32LittleEndian(wavDf.AsSpan(16, 4), 352800);
        int fmtOff = 12 + 8 + 352800;
        Encoding.ASCII.GetBytes("fmt ").CopyTo(wavDf, fmtOff);
        BinaryPrimitives.WriteUInt32LittleEndian(wavDf.AsSpan(fmtOff + 4, 4), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(wavDf.AsSpan(fmtOff + 8, 2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(wavDf.AsSpan(fmtOff + 10, 2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(wavDf.AsSpan(fmtOff + 12, 4), 44100);
        BinaryPrimitives.WriteUInt32LittleEndian(wavDf.AsSpan(fmtOff + 16, 4), 176400);
        BinaryPrimitives.WriteUInt16LittleEndian(wavDf.AsSpan(fmtOff + 20, 2), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(wavDf.AsSpan(fmtOff + 22, 2), 16);
        File.WriteAllBytes(wavDataFirstPath, wavDf);
        var wavDfSec = MediaDuration.Audio(wavDataFirstPath);
        if (wavDfSec == null || Math.Abs(wavDfSec.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Audio] WAV data-first {wavDfSec} (기대 2.0)");
            failed++;
        }
        // 2-e) BMS #SETRANDOM 2는 2번 분기를 선택해야 한다
        var setRndPath = Path.Combine(tmp, "setrandom.bms");
        File.WriteAllText(setRndPath, "#BPM 120\n#WAV01 ShortNote.wav\n#SETRANDOM 2\n#IF 1\n#00111:0100\n#ELSEIF 2\n#00211:0100\n#ENDIF\n");
        var setRnd = BmsConverter.Parse(setRndPath);
        if (setRnd.Objects.Count != 1 || setRnd.Objects[0].Measure != 2)
        {
            Console.WriteLine($"   [FAIL BmsSetRandom] count={setRnd.Objects.Count}, measure={(setRnd.Objects.Count > 0 ? setRnd.Objects[0].Measure : -1)} (기대 1, 2)");
            failed++;
        }
        var oggAudioSec = MediaDuration.Audio(oggPath);
        if (oggAudioSec == null || Math.Abs(oggAudioSec.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Audio] Ogg {oggAudioSec} (기대 2.0)");
            failed++;
        }

        // 3) 손상된/빈 파일 및 비표준 버전 OggS 헤더는 안전하게 처리
        var badPath = Path.Combine(tmp, "corrupt.bin");
        File.WriteAllBytes(badPath, new byte[] { 0, 1, 2, 3, 4 });
        if (MediaDuration.Ogg(badPath) != null || MediaDuration.Mp4(badPath) != null)
        {
            Console.WriteLine("   [FAIL MediaDuration] 손상된 파일에서 null이 아닌 값 반환");
            failed++;
        }

        // 첫 페이지 버전 바이트가 0이 아니면 serial 추출을 생략해도 유효 마지막 페이지로 정상 계산
        var oggBadVerPath = Path.Combine(tmp, "test_badver_head.ogg");
        var oggBadVer = (byte[])ogg.Clone();
        oggBadVer[4] = 99;
        File.WriteAllBytes(oggBadVerPath, oggBadVer);
        var badVerSec = MediaDuration.Ogg(oggBadVerPath);
        if (badVerSec == null || Math.Abs(badVerSec.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration.Ogg] 비표준 첫 페이지 버전 방어 실패: {badVerSec}");
            failed++;
        }

        // 37차: 미존재 파일은 null 영구 캐시하지 않고, 동일 타임스탬프라도 길이가 바뀌면 캐시를 갱신해야 한다
        var transientWavPath = Path.Combine(tmp, "transient.wav");
        if (MediaDuration.Audio(transientWavPath) != null)
        {
            Console.WriteLine("   [FAIL MediaDuration] 미존재 파일에서 null이 아닌 값 반환");
            failed++;
        }
        File.WriteAllBytes(transientWavPath, wav);
        var fixedStamp = File.GetLastWriteTimeUtc(transientWavPath);
        var firstDur = MediaDuration.Audio(transientWavPath);
        if (firstDur == null || Math.Abs(firstDur.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration] 미존재→생성 후 길이 읽기 실패: {firstDur}");
            failed++;
        }
        var halfWav = new byte[12 + 24 + 8 + 176400];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(halfWav, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(halfWav.AsSpan(4, 4), (uint)(halfWav.Length - 8));
        Encoding.ASCII.GetBytes("WAVE").CopyTo(halfWav, 8);
        Buffer.BlockCopy(wav, 12, halfWav, 12, 24);
        Encoding.ASCII.GetBytes("data").CopyTo(halfWav, 36);
        BinaryPrimitives.WriteUInt32LittleEndian(halfWav.AsSpan(40, 4), 176400);
        File.WriteAllBytes(transientWavPath, halfWav);
        File.SetLastWriteTimeUtc(transientWavPath, fixedStamp);
        var updatedDur = MediaDuration.Audio(transientWavPath);
        if (updatedDur == null || Math.Abs(updatedDur.Value - 1.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration] 동일 초 파일 크기 변경 시 캐시 갱신 실패: {updatedDur} (기대 1.0)");
            failed++;
        }

        // 43차: 비정상 초과 청크 크기를 가진 WAV도 무한 루프·예외 없이 안전하게 종료해야 한다
        var badChunkWavPath = Path.Combine(tmp, "bad_chunk.wav");
        var badChunkWav = (byte[])wav.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(badChunkWav.AsSpan(40, 4), 0x7FFF0000);
        File.WriteAllBytes(badChunkWavPath, badChunkWav);
        var badChunkDur = MediaDuration.Audio(badChunkWavPath);
        if (badChunkDur == null || Math.Abs(badChunkDur.Value - 2.0) > 0.001)
        {
            Console.WriteLine($"   [FAIL MediaDuration] 초과 data 청크 WAV 방어 실패: {badChunkDur} (기대 2.0)");
            failed++;
        }

        return failed;
    }

    /// <summary>song_ids.json / song_ownership.json 공용 저장: 교체 저장(.bak), 손상 시 .corrupt 보관 후 .bak 복구, 최소값 필터 (19차).</summary>
    private static int TestJsonMapFile(string tmp)
    {
        int failed = 0;
        var path = Path.Combine(tmp, "map.json");
        var warnings = new List<string>();
        void Fail(string msg) { Console.WriteLine($"   [FAIL JsonMapFile] {msg}"); failed++; }

        var first = JsonMapFile.LoadWithRecovery(path, warnings.Add, out var r0, minValue: 1);
        if (first.Count != 0 || r0 != JsonMapFile.LoadResult.Ok || warnings.Count != 0) Fail($"없는 파일: count={first.Count}, result={r0}, 경고 {warnings.Count}");

        JsonMapFile.Write(path, new Dictionary<string, int> { ["a"] = 1, ["zero"] = 0, ["   "] = 5 }, warnings.Add);
        JsonMapFile.Write(path, new Dictionary<string, int> { ["a"] = 2, ["b"] = 3 }, warnings.Add);
        if (!File.Exists(path + ".bak")) Fail("두 번째 저장에서 .bak이 생기지 않음");
        var loaded = JsonMapFile.LoadWithRecovery(path, warnings.Add, out var r1, minValue: 1);
        if (r1 != JsonMapFile.LoadResult.Ok || loaded.Count != 2 || loaded["A"] != 2) Fail($"정상 읽기: result={r1}, count={loaded.Count} (대소문자 무시 키 기대)");

        File.WriteAllText(path, "{ broken");
        var recovered = JsonMapFile.LoadWithRecovery(path, warnings.Add, out var r2, minValue: 1);
        if (r2 != JsonMapFile.LoadResult.RecoveredFromBackup || recovered.Count != 1 || !recovered.ContainsKey("a"))
            Fail($"손상 복구: result={r2}, count={recovered.Count} (.bak의 'a'=1만 기대, 0 값은 minValue로 제외)");
        if (!File.Exists(path + ".corrupt")) Fail("손상 파일이 .corrupt로 보관되지 않음");
        if (!JsonMapFile.TryRead(path, out var revived, out _) || revived.Count != 1) Fail("복구 후 본 파일이 되살아나지 않음");

        File.WriteAllText(path, "nope");
        File.WriteAllText(path + ".bak", "nope");
        var reset = JsonMapFile.LoadWithRecovery(path, warnings.Add, out var r3);
        if (r3 != JsonMapFile.LoadResult.Reset || reset.Count != 0) Fail($"백업까지 손상: result={r3}, count={reset.Count}");

        // 42차: JSON 루트가 "null"인 경우 손상으로 판정해 .bak에서 복구해야 한다
        var nullPath = Path.Combine(tmp, "null_root.json");
        JsonMapFile.Write(nullPath, new Dictionary<string, int> { ["keep"] = 1 }, warnings.Add);
        JsonMapFile.Write(nullPath, new Dictionary<string, int> { ["next"] = 2 }, warnings.Add);
        File.WriteAllText(nullPath, "null");
        var nullRec = JsonMapFile.LoadWithRecovery(nullPath, warnings.Add, out var r4, minValue: 1);
        if (r4 != JsonMapFile.LoadResult.RecoveredFromBackup || nullRec.Count != 1 || !nullRec.ContainsKey("keep") || !File.Exists(nullPath + ".corrupt"))
            Fail($"null 루트 복구 실패: result={r4}, count={nullRec.Count}");
        return failed;
    }

    /// <summary>공식 곡 소유 기록: 기록·재현, 기록 없는 곡은 잠김, 변경 시에만 저장 필요, 잘못된 비트 무시 (19차).</summary>
    private static int TestSongOwnershipStore()
    {
        int failed = 0;
        void Fail(string msg) { Console.WriteLine($"   [FAIL SongOwnership] {msg}"); failed++; }

        var store = new SongOwnershipStore();
        if (!store.Record("s1", SongOwnershipStore.Available, true)) Fail("첫 기록이 변경으로 보고되지 않음");
        if (store.Record("s1", SongOwnershipStore.Available, true)) Fail("같은 값 재기록이 변경으로 보고됨 (매 호출 저장 유발)");
        if (!store.Record("s1", SongOwnershipStore.NotOwned, false) || !store.Record("s1", SongOwnershipStore.Lock, false)) Fail("다른 판정 기록 실패");
        if (!store.Record("s1", SongOwnershipStore.Available, false)) Fail("값 변경이 변경으로 보고되지 않음");

        if (store.Resolve("s1", SongOwnershipStore.Available, out bool k1) || !k1) Fail("Available 재현 실패 (false 기대)");
        if (store.Resolve("s1", SongOwnershipStore.NotOwned, out _) || store.Resolve("s1", SongOwnershipStore.Lock, out _)) Fail("NotOwned/Lock 재현 실패 (false 기대)");

        // 기록 없는 곡 = 사용 불가·미보유·잠김 (소유를 모르는 유료 곡을 열지 않는다)
        if (store.Resolve("unknown", SongOwnershipStore.Available, out bool k2) || k2) Fail("기록 없는 곡 Available이 true");
        if (!store.Resolve("unknown", SongOwnershipStore.NotOwned, out _) || !store.Resolve("unknown", SongOwnershipStore.Lock, out _)) Fail("기록 없는 곡이 보유/해금으로 나옴");
        // 일부 판정만 기록된 곡: 기록 안 된 판정은 잠김 기본값
        store.Record("s2", SongOwnershipStore.Available, true);
        if (!store.Resolve("s2", SongOwnershipStore.Lock, out bool k3) || k3) Fail("부분 기록 곡의 Lock 기본값이 잠김이 아님");

        // 저장 → 다시 읽기 왕복, 잘못된 값(0·범위 밖 비트) 무시
        var snap = store.Snapshot();
        snap["bad"] = 0;
        snap["junk"] = 1 << 20;
        TestSectionLayout(Fail);

        // 곡 상태(ESD 사용 가능·보유) ↔ 판정 3종 왕복 (빌드 27621406 이식)
        var states = new SongOwnershipStore();
        foreach (var (esd, owned) in new[] { (true, true), (true, false), (false, true), (false, false) })
        {
            var sid = $"st_{esd}_{owned}";
            if (!states.RecordState(sid, esd, owned) || states.RecordState(sid, esd, owned)) Fail($"RecordState 변경 보고 오류 ({sid})");
            if (!states.ResolveState(sid, out bool e2, out bool o2) || e2 != esd || o2 != owned) Fail($"ResolveState 왕복 실패 ({sid} → {e2}, {o2})");
        }
        if (states.ResolveState("unknown", out bool e3, out bool o3) || e3 || o3) Fail("기록 없는 곡이 잠기지 않음");
        states.Record("availOnly", SongOwnershipStore.Available, true);
        if (!states.ResolveState("availOnly", out bool e4, out bool o4) || !e4 || !o4) Fail("Available만 있는 예전 기록(참)을 열지 못함");
        states.Record("conflict", SongOwnershipStore.Available, false);
        states.Record("conflict", SongOwnershipStore.NotOwned, false);
        states.Record("conflict", SongOwnershipStore.Lock, false);
        if (!states.ResolveState("conflict", out _, out bool o5) || o5) Fail("어긋난 기록이 잠긴 쪽으로 정리되지 않음");
        states.Record("lockOnly", SongOwnershipStore.Lock, false);
        if (!states.ResolveState("lockOnly", out bool e6, out _) || e6) Fail("ESD 기록이 없는 곡이 사용 가능으로 나옴");

        var round = new SongOwnershipStore(snap);
        if (round.Count != 2 || round.Resolve("s1", SongOwnershipStore.Available, out _) || !round.Resolve("s2", SongOwnershipStore.Available, out _))
            Fail($"왕복 실패: count={round.Count}");
        if (store.Record(null, 0, true) || store.Record("s", 7, true)) Fail("null ID·잘못된 판정 번호가 기록됨");
        // 45차: 반복 동일 기록 락 프리 빠른 경로 및 값 전환 회귀
        for (int r = 0; r < 5; r++)
            if (store.Record("s1", SongOwnershipStore.Available, false)) Fail("반복 동일 기록이 변경으로 보고됨");
        if (!store.Record("s1", SongOwnershipStore.Available, true) || !store.Resolve("s1", SongOwnershipStore.Available, out _))
            Fail("락 프리 빠른 경로 이후 값 전환 실패");
        return failed;
    }

    /// <summary>56차~ 감사 회귀: 회차마다 고친 순수 로직을 여기에 쌓는다.</summary>
    private static int TestAuditRegressions()
    {
        int failed = 0;
        void Fail(string msg) { Console.WriteLine($"   [FAIL Audit] {msg}"); failed++; }

        // 56차: info.txt 키의 탭·전각 공백·NBSP·ZWSP 제거
        foreach (var (raw, want) in new[] { ("곡 제목", "곡제목"), ("曲\t名", "曲名"), ("곡\u3000제목", "곡제목"), (" Title\u00A0", "title"), ("BPM\u200B", "bpm") })
            if (TextSanitizer.NormalizeKey(raw) != want) Fail($"NormalizeKey('{raw}') = '{TextSanitizer.NormalizeKey(raw)}' (기대 '{want}')");
        // 전각 숫자·쉼표 소수점·맥에서 풀어 쓴 한글 (게임 안의 .NET에서는 string.Normalize가 아무것도 바꾸지 않아 직접 처리한다)
        foreach (var (raw, want) in new[] { ("１．５", "1.5"), ("1,5", "1.5"), ("－３", "-3"), ("\u22123", "-3"), ("1,000.5", "1,000.5"), ("\u300030\u3000", "30") })
            if (TextNormalizer.ToNumberText(raw) != want) Fail($"ToNumberText('{raw}') = '{TextNormalizer.ToNumberText(raw)}' (기대 '{want}')");
        foreach (var (raw, want) in new[] { ("\u1112\u1169\u11AF\u1103\u1173\u1101\u1173\u11C0", "홀드끝"), ("\u110C\u1166\u1106\u1169\u11A8", "제목"), ("か\u3099", "が"), ("제목 abc", "제목 abc") })
            if (TextNormalizer.Compose(raw) != want) Fail($"Compose('{raw}') = '{TextNormalizer.Compose(raw)}' (기대 '{want}')");
        if (!TextSanitizer.TryParseSwitch("１", out var fullOn) || !fullOn || !TextSanitizer.TryParseSwitch("ＯＦＦ", out var fullOff) || fullOff) Fail("전각 켜기/끄기");
        // 57차: config.txt 줄 끝 주석 (52차 규칙 + 전각 공백 앞 주석), 색 값 #RRGGBB 보존
        foreach (var (raw, want) in new[] { ("1 # 켜기", "1 "), ("1\u3000# 켜기", "1\u3000"), ("1\t// on", "1\t"), ("#26BFD9D9", "#26BFD9D9"), ("a#b", "a#b"), ("http://x", "http://x"), ("", "") })
            if (TextSanitizer.StripInlineComment(raw) != want) Fail($"StripInlineComment('{raw}') = '{TextSanitizer.StripInlineComment(raw)}' (기대 '{want}')");
        if (TextSanitizer.NormalizeKey("Auto Play") != "autoplay" || TextSanitizer.NormalizeKey("OfflineMode\u3000") != "offlinemode") Fail("설정 키 정규화 실패");
        // 다른 커스텀 모드의 config.txt에서 되던 켜기/끄기 낱말 (안내문의 "켜기/끄기" 자체를 못 읽었다)
        foreach (var word in new[] { "1", "ON", "켜기", "켬", "사용", "활성", "예", "开", "启用", "有効", "t" })
            if (!TextSanitizer.TryParseSwitch(word, out var on) || !on) Fail($"TryParseSwitch('{word}')가 켜기가 아님");
        foreach (var word in new[] { "0", "Off", "끄기", "끔", "사용안함", "사용 안 함", "미사용", "아니오", "关", "禁用", "無効", "f" })
            if (!TextSanitizer.TryParseSwitch(word, out var on) || on) Fail($"TryParseSwitch('{word}')가 끄기가 아님");
        foreach (var word in new[] { "", "2", "켜 기" })
            if (TextSanitizer.TryParseSwitch(word, out _)) Fail($"TryParseSwitch('{word}')를 받아들임");
        // 58차: BGA 레이어2(0A)·지뢰(D1) 오브젝트가 #WAV01 music.ogg로 해석돼 BGM 시작 위치를 당기던 문제
        foreach (var ch in new[] { "04", "06", "07", "0A", "0B", "0E", "D1", "E9", "SC", "03", "08", "09" })
            if (!BmsConverter.IsNonAudioChannel(ch)) Fail($"IsNonAudioChannel({ch}) = false (비오디오 기대)");
        foreach (var ch in new[] { "01", "11", "19", "26", "31", "45", "51", "69" })
            if (BmsConverter.IsNonAudioChannel(ch)) Fail($"IsNonAudioChannel({ch}) = true (오디오 기대)");
        var bms58 = Path.Combine(Path.GetTempPath(), "platinalab_58_" + Guid.NewGuid().ToString("N") + ".bms");
        try
        {
            File.WriteAllText(bms58, string.Join('\n', "#BPM 120", "#WAV01 music.ogg", "#WAV02 ShortNote.wav", "#WAV03 PitchNote.wav", "#BMP01 bg.png",
                "#0000A:01", "#000D1:03", "#00101:01", "#00111:02"));
            var ppp58 = BmsConverter.Convert(BmsConverter.Parse(bms58), "music.ogg", null, null);
            double bgm58 = BmsConverter.ReadDouble(ppp58["bgms"]?[0]?["position"], -1);
            int notes58 = ppp58["notes"]?.AsArray().Count ?? -1;
            if (Math.Abs(bgm58 - 2) > 1e-9 || notes58 != 1) Fail($"BGA/지뢰 채널 오염: BGM 시작 {bgm58} (기대 2), 노트 {notes58} (기대 1)");
        }
        finally { try { File.Delete(bms58); } catch { } }
        // 62차: 잠긴 파일(.bak 없음)은 Unreadable — .corrupt로 옮기지 않고, 호출부가 덮어쓰지 않게 구분한다
        var lockDir62 = Path.Combine(Path.GetTempPath(), "platinalab_62_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(lockDir62);
        try
        {
            var lockPath = Path.Combine(lockDir62, "map.json");
            File.WriteAllText(lockPath, "{\"a\":1}");
            using (new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var locked = JsonMapFile.LoadWithRecovery(lockPath, _ => { }, out var r62, minValue: 1);
                if (r62 != JsonMapFile.LoadResult.Unreadable || locked.Count != 0 || File.Exists(lockPath + ".corrupt"))
                    Fail($"잠긴 파일: result={r62} (Unreadable 기대), count={locked.Count}, corrupt={File.Exists(lockPath + ".corrupt")}");
            }
        }
        finally { try { Directory.Delete(lockDir62, true); } catch { } }
        // 62차: 나중에 읽은 기록 합치기 — 이번 실행 기록 우선, 없는 판정만 채움
        var st62 = new SongOwnershipStore();
        st62.Record("s1", SongOwnershipStore.Available, false);
        int merged62 = st62.MergeMissing(new Dictionary<string, int> { ["s1"] = 0b11 | 0b1100, ["s2"] = 0b11 });
        if (merged62 != 2 || st62.Resolve("s1", SongOwnershipStore.Available, out _) || !st62.Resolve("s1", SongOwnershipStore.NotOwned, out bool k62) || !k62
            || !st62.Resolve("s2", SongOwnershipStore.Available, out _))
            Fail($"MergeMissing 실패: merged={merged62}");
        // 64차: 아시아권 4종이 모두 불가능한 바이트(Windows-1252 "Café 1")는 949로 깨뜨리지 않고 1252로 읽는다
        var latin64 = new byte[] { 0x43, 0x61, 0x66, 0xE9, 0x20, 0x31 };
        if (EncodingHelper.DetectCodePage(latin64) != EncodingHelper.Latin1CodePage || EncodingHelper.DetectEncoding(latin64).GetString(latin64) != "Caf\u00e9 1")
            Fail($"Latin-1 폴백 실패: cp={EncodingHelper.DetectCodePage(latin64)}");
        // 64차: 한국어 CP949 바이트("가나")는 여전히 949
        var kr64 = new byte[] { 0xB0, 0xA1, 0xB3, 0xAA };
        if (EncodingHelper.DetectCodePage(kr64) != 949)
            Fail($"CP949 감지 회귀: cp={EncodingHelper.DetectCodePage(kr64)}");
        // 116~118차: 빈 입력/null 가드 회귀 (EncodingHelper·JsonMapFile·SongOwnershipStore·InteropNames)
        if (!EncodingHelper.TryReadAllLines("", out var emptyPathLines, out var emptyPathErr) || emptyPathLines.Length != 0 || emptyPathErr != null)
            Fail("EncodingHelper.TryReadAllLines(\"\") 빈 경로 가드 실패");
        if (EncodingHelper.DetectCodePage(null) != 949 || EncodingHelper.DetectCodePage(Array.Empty<byte>()) != 949)
            Fail("EncodingHelper.DetectCodePage(null/empty) 기본값 949 실패");
        if (!JsonMapFile.TryRead("", out var emptyMap, out _) || emptyMap.Count != 0)
            Fail("JsonMapFile.TryRead(\"\") 빈 경로 가드 실패");
        if (JsonMapFile.Write("dummy.json", null, _ => { }))
            Fail("JsonMapFile.Write(null map) false 반환 실패");
        if (st62.MergeMissing(new Dictionary<string, int>()) != 0)
            Fail("SongOwnershipStore.MergeMissing(empty) 0 반환 실패");
        if (InteropNames.SafeGetTypes(null).Length != 0)
            Fail("InteropNames.SafeGetTypes(null) 빈 배열 반환 실패");
        // 127차: UTF-8 BOM(EF BB BF)이 붙은 JSON 맵·차트 파싱 방어
        var bomSample = new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}' };
        if (JsonMapFile.StripUtf8Bom(bomSample).Length != 2 || JsonMapFile.StripUtf8Bom(new byte[] { (byte)'{', (byte)'}' }).Length != 2)
            Fail("JsonMapFile.StripUtf8Bom 슬라이싱 실패");
        var bomDir127 = Path.Combine(Path.GetTempPath(), "platinalab_127_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bomDir127);
        try
        {
            var bomMapPath = Path.Combine(bomDir127, "bom_map.json");
            File.WriteAllBytes(bomMapPath, new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("{\"song_a\":3}")).ToArray());
            if (!JsonMapFile.TryRead(bomMapPath, out var bomMap, out var bomErr, minValue: 1) || bomErr != null || bomMap.GetValueOrDefault("song_a") != 3)
                Fail($"UTF-8 BOM JSON 맵 읽기 실패: err={bomErr}, count={bomMap?.Count}");
            var bomJson = JsonNode.Parse(JsonMapFile.StripUtf8Bom(File.ReadAllBytes(bomMapPath))) as JsonObject;
            if (bomJson == null || bomJson["song_a"]?.GetValue<int>() != 3)
                Fail("UTF-8 BOM JsonNode.Parse(StripUtf8Bom) 실패");
        }
        finally { try { Directory.Delete(bomDir127, true); } catch { } }
        // 10회차 감사: BMS #STOP 상한, #mmm02 마디 배율 상·하한, ChartTiming.AddStop/TryReadBar 극단값·비유한값 방어
        var extremeBms = BmsConverter.ParseLines(new[]
        {
            "#BPM 120",
            "#STOP01 96",
            "#STOP02 1e300",
            "#STOP03 NaN",
            "#STOP04 -10",
            "#WAV01 ShortNote.wav",
            "#00102:1e300",
            "#00202:1e-12",
            "#00302:0.75",
            "#00111:01",
        }, "extreme_bounds.bms");
        if (extremeBms.StopTable.Count != 1 || !extremeBms.StopTable.ContainsKey("01"))
            Fail($"#STOP 극단값 필터링 실패: count={extremeBms.StopTable.Count}");
        if (extremeBms.MeterChanges.Count != 1 || !extremeBms.MeterChanges.ContainsKey(3))
            Fail($"#mmm02 극단값 필터링 실패: count={extremeBms.MeterChanges.Count}");
        var badBarJson = JsonNode.Parse("""{"bars":{"1":{"numerator":1e308,"denominator":1},"2":{"numerator":1,"denominator":10000},"3":{"numerator":3,"denominator":4}}}""")!.AsObject();
        if (ChartTiming.RemoveUnusable(badBarJson) != 2 || badBarJson["bars"]!.AsObject().Count != 1)
            Fail($"ChartTiming.RemoveUnusable 극단 마디 배율 제거 실패: {badBarJson.ToJsonString()}");
        var stopMap = new JsonObject();
        if (ChartTiming.AddStop(stopMap, 1, 2, double.PositiveInfinity, 120, 1)
            || ChartTiming.AddStop(stopMap, 1, 2, -1, 120, 1)
            || ChartTiming.AddStop(stopMap, 1, 2, 1e30, 120, 1)
            || ChartTiming.AddStop(stopMap, 1, 2, 0.5, double.NaN, 1)
            || ChartTiming.AddStop(stopMap, 1, 2, 0.5, 120, 0)
            || stopMap.Count != 0)
            Fail($"ChartTiming.AddStop 비정상 입력 차단 실패: {stopMap.ToJsonString()}");
        if (!ChartTiming.AddStop(stopMap, 1, 2, 0.5, 120, 1) || stopMap.Count != 2)
            Fail($"ChartTiming.AddStop 정상 정지 추가 실패: {stopMap.ToJsonString()}");
        // 10회차 강화: #STOPMAX/#STOPCMD/#STOPMIN/#STOPVOL/#STOPPAN/#STOPINFO 지시어를 3자리 STOP 슬롯으로 오인하지 않아야 한다
        var stopDirBms = BmsConverter.ParseLines(new[]
        {
            "#BPM 120",
            "#STOPMAX 192",
            "#STOPCMD 96",
            "#STOPMIN 48",
            "#STOPVOL 100",
            "#STOPPAN 0",
            "#STOPINFO test",
            "#STOP01 96",
            "#WAV01 ShortNote.wav",
            "#00109:000001",
            "#00111:01",
        }, "stop_directives.bms");
        if (stopDirBms.StopTable.Count != 1 || !stopDirBms.StopTable.ContainsKey("01"))
            Fail($"#STOP 지시어 필터링 실패: keys={string.Join(',', stopDirBms.StopTable.Keys)}");
        var stopDirChart = BmsConverter.Convert(stopDirBms, null, new[] { "11", "12", "13", "14" }, null);
        if (stopDirChart["bpms"]!.AsObject().Count < 2)
            Fail($"#STOP 지시어 혼합 차트에서 2자리 정지(09) 누락: {stopDirChart["bpms"]!.ToJsonString()}");

        // v1.13.1 10회차 심층 풀코스 회귀 테스트
        // 1) ChartTiming.MeterFraction 비유한/0 이하 ratio 방어 및 SecondsBetween 음수 from 클램프
        if (ChartTiming.MeterFraction(double.NaN, 120) != (4, 4)
            || ChartTiming.MeterFraction(double.PositiveInfinity, 120) != (4, 4)
            || ChartTiming.MeterFraction(0, 120) != (4, 4)
            || ChartTiming.MeterFraction(-0.5, 120) != (4, 4))
            Fail("ChartTiming.MeterFraction 비유한/비양수 방어 실패");
        if (Math.Abs(ChartTiming.SecondsBetween(-1, 1, 120, null) - ChartTiming.SecondsBetween(0, 1, 120, null)) > 1e-9)
            Fail("ChartTiming.SecondsBetween 음수 from 클램프 실패");
        // 2) BMS 비영숫자 채널 무시 및 잘린 결과/#LNOBJ 00 무시 (기존 28차 여분 길이 절단은 유지)
        var badChBms = BmsConverter.ParseLines(new[]
        {
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#LNOBJ 001",
            "#001--:01",
            "#00111:0100",
        }, "bad_ch_lnobj.bms");
        if (badChBms.LnObj != null || badChBms.Objects.Count != 1 || badChBms.Objects[0].Channel != "11")
            Fail($"BMS 비영숫자 채널/00 LNOBJ 방어 실패: lnObj={badChBms.LnObj}, obj={badChBms.Objects.Count}");
        var zeroLnObjBms = BmsConverter.ParseLines(new[]
        {
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#LNOBJ 00",
            "#00111:01",
        }, "zero_lnobj.bms");
        if (zeroLnObjBms.LnObj != null)
            Fail($"BMS #LNOBJ 00 무효화 실패: lnObj={zeroLnObjBms.LnObj}");
        // 3) TextSanitizer 문화권 무관 정규화 (대소문자 축약형)
        if (TextSanitizer.Sanitize("don ' t   YOU '  RE   o ' clock") != "don't YOU'RE o'clock")
            Fail("TextSanitizer 축약형 정규화 실패");
        // 4) JsonMapFile: 본 파일 잠금(I/O 오류) + .bak 존재 시 RecoveredFromBackupUnreadable 반환 및 .corrupt 미생성
        var lockBakDir = Path.Combine(Path.GetTempPath(), "platinalab_lockbak_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(lockBakDir);
        try
        {
            var lbPath = Path.Combine(lockBakDir, "map.json");
            JsonMapFile.Write(lbPath, new Dictionary<string, int> { ["old"] = 1 }, _ => { });
            JsonMapFile.Write(lbPath, new Dictionary<string, int> { ["new"] = 2 }, _ => { });
            using (new FileStream(lbPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var lbLoaded = JsonMapFile.LoadWithRecovery(lbPath, _ => { }, out var lbResult, minValue: 1);
                if (lbResult != JsonMapFile.LoadResult.RecoveredFromBackupUnreadable
                    || lbLoaded.Count != 1 || !lbLoaded.ContainsKey("old")
                    || File.Exists(lbPath + ".corrupt"))
                    Fail($"잠긴 파일+.bak 임시 복구 실패: result={lbResult}, count={lbLoaded.Count}, corrupt={File.Exists(lbPath + ".corrupt")}");
            }
        }
        finally { try { Directory.Delete(lockBakDir, true); } catch { } }

        // v1.13.2 10회차 심층 풀코스 회귀 테스트
        // 1) TextSanitizer.SanitizeFileName: 경로 구분자·금지 문자·끝 점/공백·Windows 예약 장치명 방어
        foreach (var (raw, want) in new[]
        {
            (null, ""), ("", ""), (".", ""), ("..", ""), ("...", ""), ("   ", ""),
            ("easy", "easy"), ("song1__FourLines_Easy", "song1__FourLines_Easy"),
            ("CONSOLE", "CONSOLE"), ("CON1", "CON1"),
            ("../../evil", ".._.._evil"),
            ("a/b\\c:d*e?f\"g<h>i|j", "a_b_c_d_e_f_g_h_i_j"),
            ("song. ", "song"),
            ("CON", "_CON"), ("CON.", "_CON"), ("con.json", "_con.json"), ("CON .json", "_CON .json"),
            ("PRN", "_PRN"), ("AUX", "_AUX"), ("NUL", "_NUL"), ("CONIN$", "_CONIN$"), ("CONOUT$", "_CONOUT$"),
            ("COM1.txt", "_COM1.txt"), ("lpt9", "_lpt9"),
        })
        {
            var got = TextSanitizer.SanitizeFileName(raw);
            if (got != want) Fail($"SanitizeFileName('{raw}') = '{got}' (기대 '{want}')");
        }
        // 정상 파일명은 추가 할당 없이 동일 참조 반환
        const string normalName = "song1__FourLines_Easy";
        if (!ReferenceEquals(TextSanitizer.SanitizeFileName(normalName), normalName))
            Fail("SanitizeFileName 정상 파일명 무할당 반환 실패");
        // 2) BmsConverter.Convert: 비정상 MeterChanges(0/NaN)가 들어와도 Ticks 계산이 폭주·예외 없이 4/4(1.0)로 폴백
        var badMeterChart = new BmsConverter.BmsChart { Path = "bad_meter.bms", Bpm = 120 };
        badMeterChart.Wav["01"] = "HoldStart.wav";
        badMeterChart.Wav["02"] = "HoldEnd.wav";
        badMeterChart.MeterChanges[0] = 0;
        badMeterChart.MeterChanges[1] = double.NaN;
        badMeterChart.Objects.Add(new BmsConverter.BmsObject(0, "11", 0.0, "01", 0));
        badMeterChart.Objects.Add(new BmsConverter.BmsObject(1, "11", 0.5, "02", 1));
        var badMeterPpp = BmsConverter.Convert(badMeterChart, null, new[] { "11" }, null);
        var badMeterTicks = badMeterPpp["notes"]?[0]?["ticks"]?.AsArray();
        if (badMeterTicks == null || badMeterTicks.Count != 24)
            Fail($"비정상 MeterChanges 롱노트 Ticks 방어 실패: count={badMeterTicks?.Count}");
        return failed;
    }

    /// <summary>커스텀 차트 구간 나누기 (빌드 27621406 이식: 구간이 공식 곡보다 적으면 결과 화면이 멈춘다).</summary>
    static void TestSectionLayout(Action<string> Fail)
    {
        static System.Text.Json.Nodes.JsonObject Json(string text) => (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(text);
        static string Starts(System.Text.Json.Nodes.JsonObject o)
        {
            var parts = new List<string>();
            foreach (var n in (System.Text.Json.Nodes.JsonArray)o["sections"]) parts.Add($"{n["name"]}@{BmsConverter.ReadDouble(n["startPosition"], -1)}");
            return string.Join(" ", parts);
        }
        void Check(string name, string json, int count, string expected, double lastEnd)
        {
            var root = Json(json);
            var result = SectionLayout.Normalize(root, count);
            if (Starts(root) != expected) Fail($"구간 나누기({name}): {Starts(root)} ≠ {expected}");
            if (result == null || result.Count < count) { Fail($"구간 수 부족({name})"); return; }
            for (int i = 0; i < result.Count; i++)
                if (result[i].End < result[i].Start || (i > 0 && result[i].Start != result[i - 1].End)) Fail($"구간 시간이 이어지지 않음({name} #{i})");
            if (Math.Abs(result[^1].End - lastEnd) > 1e-6) Fail($"마지막 구간 끝({name}): {result[^1].End} ≠ {lastEnd}");
        }
        Check("BMS 기본", """{"initialBpm":120,"sections":[{"name":"NOTES","startPosition":0}],"endPosition":80}""", 4, "NOTES@0 NOTES@20 NOTES@40 NOTES@60", 160);
        Check("구간 없음", """{"initialBpm":240,"endPosition":8}""", 4, "NOTES@0 NOTES@2 NOTES@4 NOTES@6", 8);
        Check("이미 충분", """{"initialBpm":120,"sections":[{"name":"LONG","startPosition":30},{"name":"DRILL","startPosition":1}],"endPosition":40}""", 2, "LONG@30 DRILL@1", 80);
        Check("작성자 구간 보존", """{"initialBpm":120,"sections":[{"name":"DRILL","startPosition":0},{"name":"LONG","startPosition":10}],"endPosition":50}""", 4, "DRILL@0 LONG@10 LONG@20 LONG@30", 100);
        Check("끝 밖·중복 제거", """{"initialBpm":120,"sections":[{"name":"A","startPosition":5},{"name":"B","startPosition":5},{"name":"C","startPosition":99}],"endPosition":9}""", 2, "A@5 A@7", 18);
        Check("변속", """{"initialBpm":120,"bpms":{"0":120,"10":240},"sections":[{"name":"NOTES","startPosition":0}],"endPosition":20}""", 4, "NOTES@0 NOTES@5 NOTES@10 NOTES@15", 30);
        if (SectionLayout.Normalize(Json("""{"endPosition":0}"""), 4) != null) Fail("끝 위치가 없는 차트에서 구간이 나옴");
        var bpms = (System.Text.Json.Nodes.JsonObject)Json("""{"b":{"2":90,"7.5":200,"12":60}}""")["b"];
        foreach (var (from, to) in new[] { (0.0, 1.0), (1.0, 9.0), (2.0, 20.0), (7.5, 12.0) })
        {
            double back = ChartTiming.PositionAfterSeconds(from, ChartTiming.SecondsBetween(from, to, 150, bpms), 150, bpms);
            if (Math.Abs(back - to) > 1e-6) Fail($"SecondsBetween ↔ PositionAfterSeconds 왕복 실패 ({from}→{to}: {back})");
        }
    }
}
