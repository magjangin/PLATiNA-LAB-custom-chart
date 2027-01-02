using System.Text;
using System.Text.Json.Nodes;
using PLATiNALAB.Mod;

internal static partial class PureLogicTests
{
    private static int TestAuditRound8(string tmp)
    {
        int failed = 0;
        void Fail(string msg) { Console.WriteLine($"   [FAIL AuditR8] {msg}"); failed++; }

        failed += TestLogOnceSet(Fail);
        failed += TestTextNormalizerExtended(Fail);
        failed += TestBmsHeaderAndMeterEdgeCases(Fail);
        failed += TestEncodingAndJsonEdgeCases(tmp, Fail);
        failed += TestInteropNamesPathological(Fail);
        failed += TestPathBoundaryAndFileName(tmp, Fail);
        failed += TestDifficultyAndNfdFindFor(tmp, Fail);
        failed += TestMediaDurationCacheAndSharedRead(tmp, Fail);
        failed += TestBmsWavRoleSpanAndEncodingShared(tmp, Fail);
        failed += TestP3AuditRegressions(tmp, Fail);
        failed += TestP4AuditRegressions(Fail);
        failed += TestP5AuditRegressions(tmp, Fail);
        return failed;
    }

    private static int TestLogOnceSet(Action<string> Fail)
    {
        int before = 0;
        var set = new LogOnceSet(3);
        if (set.TryClaim(null) || set.TryClaim("") || !set.TryClaim("", allowEmpty: true) || set.TryClaim("", allowEmpty: true))
        {
            Fail("LogOnceSet null/빈 키 처리 오류");
            before++;
        }
        if (!set.TryClaim("a") || set.TryClaim("a") || !set.TryClaim("b") || set.TryClaim("c"))
        {
            Fail("LogOnceSet 중복 억제 또는 상한(3) 처리 오류");
            before++;
        }

        var ci = new LogOnceSet(4, StringComparer.OrdinalIgnoreCase);
        if (!ci.TryClaim("Warn") || ci.TryClaim("warn") || ci.TryClaim("WARN"))
        {
            Fail("LogOnceSet 대소문자 무시 비교기 오류");
            before++;
        }

        var concurrent = new LogOnceSet(64);
        int claimed = 0;
        Parallel.For(0, 200, i =>
        {
            if (concurrent.TryClaim("same-key")) Interlocked.Increment(ref claimed);
        });
        if (claimed != 1)
        {
            Fail($"LogOnceSet 동시성 동일 키 청구 횟수={claimed} (기대 1)");
            before++;
        }

        // 서로 다른 키가 동시에 몰려도 실제 true 반환 횟수는 상한(limit)을 넘지 않아야 한다
        var capped = new LogOnceSet(10);
        int cappedClaims = 0;
        Parallel.For(0, 200, i =>
        {
            if (capped.TryClaim($"distinct-{i}")) Interlocked.Increment(ref cappedClaims);
        });
        if (cappedClaims != 10)
        {
            Fail($"LogOnceSet 동시성 상한 초과: claimed={cappedClaims} (기대 10)");
            before++;
        }
        return before;
    }

    private static int TestTextNormalizerExtended(Action<string> Fail)
    {
        int errors = 0;
        foreach (var (raw, want) in new[]
        {
            ("e\u0301", "é"),
            ("A\u0308", "Ä"),
            ("ウ\u3099", "ヴ"),
            ("は\u309A", "ぱ"),
            ("か\u3099き\u3099", "がぎ"),
            ("\u1109\u1175\u110B\u1161\u11AB", "시안"),
        })
        {
            var got = TextNormalizer.Compose(raw);
            if (got != want) { Fail($"Compose('{raw}') = '{got}' (기대 '{want}')"); errors++; }
        }
        foreach (var (raw, want) in new[]
        {
            ("＃ＦＦ００８０", "#FF0080"),
            ("２５５，１２８，０", "255,128,0"),
            ("\u3000ＡＢＣ\u3000", " ABC "),
            ("\u1109\u1175\u110B\u1161\u11AB", "시안"),
        })
        {
            var got = TextNormalizer.ToHalfWidth(raw);
            if (got != want) { Fail($"ToHalfWidth('{raw}') = '{got}' (기대 '{want}')"); errors++; }
        }
        foreach (var (raw, want) in new[]
        {
            ("１，５", "1.5"),
            ("－２．５", "-2.5"),
            ("\u22120.75", "-0.75"),
            ("1,234,567", "1,234,567"),
        })
        {
            var got = TextNormalizer.ToNumberText(raw);
            if (got != want) { Fail($"ToNumberText('{raw}') = '{got}' (기대 '{want}')"); errors++; }
        }
        return errors;
    }

    private static int TestBmsHeaderAndMeterEdgeCases(Action<string> Fail)
    {
        int errors = 0;
        var headerOnly = BmsConverter.ParseLines(new[]
        {
            "\uFEFF  #TITLE Header Only",
            "#ARTIST Composer",
            "#BPM 145.5",
            "#PLAYLEVEL 11",
            "#BPMMAX 999",
            "#BPMMIN 10",
            "#BPMINFO ignored",
            "#WAV01 ShortNote.wav",
            "#00111:0101",
        }, "header_only.bms", headerOnly: true);
        if (headerOnly.Title != "Header Only" || headerOnly.Artist != "Composer"
            || Math.Abs(headerOnly.Bpm - 145.5) > 1e-9 || headerOnly.PlayLevel != 11
            || headerOnly.Wav.Count != 0 || headerOnly.Objects.Count != 0)
        {
            Fail($"ParseLines(headerOnly) 오류: title='{headerOnly.Title}', bpm={headerOnly.Bpm}, wav={headerOnly.Wav.Count}, obj={headerOnly.Objects.Count}");
            errors++;
        }

        var meterReset = BmsConverter.ParseLines(new[]
        {
            "#BPM 120",
            "#BPMMAX 300",
            "#BPM01 180",
            "#WAV01 ShortNote.wav",
            "#00202:0.75",
            "#00202:1.0",
            "#00302:1.5",
            "#00111:01",
        }, "meter_reset.bms");
        if (meterReset.BpmTable.Count != 1 || !meterReset.BpmTable.ContainsKey("01"))
        {
            Fail($"#BPM 지시어 필터링 실패: count={meterReset.BpmTable.Count}");
            errors++;
        }
        if (meterReset.MeterChanges.Count != 1 || !meterReset.MeterChanges.ContainsKey(3))
        {
            Fail($"#mmm02 1.0 초기화 실패: count={meterReset.MeterChanges.Count}");
            errors++;
        }

        foreach (var (name, alias, expect) in new[]
        {
            ("song_hard", "hard", true),
            ("next_hard", "ex", false),
            ("space_mix", "sp", false),
            ("track[EX]", "ex", true),
            ("곡_이지_버전", "이지", true),
            ("song", "", false),
        })
        {
            if (BmsConverter.NameHasAlias(name, alias) != expect)
            {
                Fail($"NameHasAlias('{name}', '{alias}') != {expect}");
                errors++;
            }
        }

        var bpms = new JsonObject { ["2"] = 180, ["4"] = 90 };
        var bars = new JsonObject { ["2"] = new JsonObject { ["numerator"] = 3, ["denominator"] = 4 } };
        double secs = ChartTiming.SecondsBetween(1, 5, 120, bpms, bars);
        double pos = ChartTiming.PositionAfterSeconds(1, secs, 120, bpms, bars);
        if (Math.Abs(pos - 5.0) > 1e-6)
        {
            Fail($"ChartTiming 변속+변박 왕복 실패: secs={secs}, pos={pos}");
            errors++;
        }
        return errors;
    }

    private static int TestEncodingAndJsonEdgeCases(string tmp, Action<string> Fail)
    {
        int errors = 0;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        var samples = new (string name, int cp, string text)[]
        {
            ("cp932", 932, "ひらがなカタカナのテスト"),
            ("cp936", 936, "简体中文测试曲目名称"),
            ("cp949", 949, "한국어 노래 제목 테스트"),
        };
        foreach (var (name, cp, text) in samples)
        {
            var bytes = Encoding.GetEncoding(cp).GetBytes(text);
            int got = EncodingHelper.DetectCodePage(bytes);
            if (got != cp) { Fail($"DetectCodePage({name}) = {got} (기대 {cp})"); errors++; }
        }

        var sharedDir = Path.Combine(tmp, "r8_io");
        var nestedMap = Path.Combine(sharedDir, "sub", "nested_map.json");
        if (!JsonMapFile.Write(nestedMap, new Dictionary<string, int> { ["ok"] = 7, ["skip"] = 0, ["  "] = 9 }, msg => Fail($"JsonMapFile.Write 경고: {msg}")))
        {
            Fail("JsonMapFile.Write 중첩 디렉터리 생성 실패");
            errors++;
        }
        if (!JsonMapFile.TryRead(nestedMap, out var readMap, out var readErr, minValue: 1) || readErr != null
            || readMap.Count != 1 || readMap.GetValueOrDefault("OK") != 7)
        {
            Fail($"JsonMapFile.TryRead 필터링 실패: err={readErr}, count={readMap?.Count}");
            errors++;
        }

        foreach (var len in new[] { 0, 1, 2 })
        {
            var arr = new byte[len];
            for (int i = 0; i < len; i++) arr[i] = 0xEF;
            if (JsonMapFile.StripUtf8Bom(arr).Length != len)
            {
                Fail($"StripUtf8Bom 길이 {len} 경계 실패");
                errors++;
            }
        }
        var onlyBom = new byte[] { 0xEF, 0xBB, 0xBF };
        if (JsonMapFile.StripUtf8Bom(onlyBom).Length != 0)
        {
            Fail("StripUtf8Bom BOM 단독(3바이트) 실패");
            errors++;
        }
        return errors;
    }

    private static int TestInteropNamesPathological(Action<string> Fail)
    {
        if (InteropNames.ReasonSelf(typeof(TestDummyNormalType), InteropNames.Signals.All) != InteropNames.Signals.None)
        {
            Fail("일반 테스트 타입이 컴파일러 생성으로 오탐됨");
            return 1;
        }
        if (InteropNames.OriginalName(null) != null || InteropNames.IsCompilerGenerated((Type)null) || InteropNames.IsCompilerGenerated((System.Reflection.MethodBase)null))
        {
            Fail("InteropNames null 가드 실패");
            return 1;
        }
        var longText = string.Concat(Enumerable.Repeat("don ' t  ", 500));
        var sanitized = TextSanitizer.Sanitize(longText);
        if (!sanitized.StartsWith("don't ", StringComparison.Ordinal))
        {
            Fail("긴 문자열 TextSanitizer.Sanitize 결과 오류");
            return 1;
        }
        return 0;
    }

    private static int TestPathBoundaryAndFileName(string tmp, Action<string> Fail)
    {
        int errors = 0;
        var baseDir = Path.Combine(tmp, "boundary_base");
        var siblingDir = Path.Combine(tmp, "boundary_base2");
        var validChild = Path.Combine(baseDir, "chart.json");
        var escapeChild = Path.Combine(baseDir, "..", "escape.json");
        var siblingChild = Path.Combine(siblingDir, "chart.json");

        if (!TextSanitizer.IsPathWithinDirectory(baseDir, validChild))
        {
            Fail("IsPathWithinDirectory 정상 하위 경로 거부");
            errors++;
        }
        if (TextSanitizer.IsPathWithinDirectory(baseDir, escapeChild))
        {
            Fail("IsPathWithinDirectory '..' 경로 이탈 허용");
            errors++;
        }
        if (TextSanitizer.IsPathWithinDirectory(baseDir, siblingChild))
        {
            Fail("IsPathWithinDirectory 형제 접두사 디렉터리 오탐 허용");
            errors++;
        }
        if (TextSanitizer.IsPathWithinDirectory(baseDir, "") || TextSanitizer.IsPathWithinDirectory("", validChild))
        {
            Fail("IsPathWithinDirectory 빈 경로 가드 실패");
            errors++;
        }
        if (OperatingSystem.IsWindows() && !TextSanitizer.IsPathWithinDirectory(baseDir.ToUpperInvariant(), validChild.ToLowerInvariant()))
        {
            Fail("IsPathWithinDirectory Windows 대소문자 무시 비교 실패");
            errors++;
        }

        foreach (var (raw, expect) in new[]
        {
            ("..", ""),
            (".", ""),
            ("CON", "_CON"),
            ("NUL ", "_NUL"),
            ("COM1.json", "_COM1.json"),
            ("CON .foo", "_CON .foo"),
            ("a/../../b", "a_.._.._b"),
        })
        {
            var got = TextSanitizer.SanitizeFileName(raw);
            if (got != expect) { Fail($"SanitizeFileName('{raw}') = '{got}' (기대 '{expect}')"); errors++; }
        }
        return errors;
    }

    private static int TestDifficultyAndNfdFindFor(string tmp, Action<string> Fail)
    {
        int errors = 0;
        foreach (var (raw, expect) in new[]
        {
            ("ｅａｓｙ", "easy"),
            ("ｈａｒｄ", "hard"),
            ("ｏｖｅｒ", "over"),
            ("\u1112\u1161\u1103\u1173", "hard"), // NFD "하드"
            ("\u110B\u1175\u110C\u1175", "easy"), // NFD "이지"
        })
        {
            var got = BmsConverter.NormalizeDifficulty(raw);
            if (got != expect) { Fail($"NormalizeDifficulty('{raw}') = '{got}' (기대 '{expect}')"); errors++; }
        }

        var folder = Path.Combine(tmp, "bms_nfd_find");
        Directory.CreateDirectory(folder);
        var appleDouble = Path.Combine(folder, "._song_hard.bms");
        var nfdHard = Path.Combine(folder, "곡_\u1112\u1161\u1103\u1173.bms");
        var other = Path.Combine(folder, "aaa_easy.bms");
        File.WriteAllText(appleDouble, "");
        File.WriteAllText(nfdHard, "");
        File.WriteAllText(other, "");

        var pickedHard = BmsConverter.FindFor(folder, "hard");
        if (!string.Equals(pickedHard, nfdHard, StringComparison.OrdinalIgnoreCase))
        {
            Fail($"FindFor(hard) NFD/AppleDouble 오류: got='{Path.GetFileName(pickedHard)}', expect='{Path.GetFileName(nfdHard)}'");
            errors++;
        }
        var pickedEasy = BmsConverter.FindFor(folder, "easy");
        if (!string.Equals(pickedEasy, other, StringComparison.OrdinalIgnoreCase))
        {
            Fail($"FindFor(easy) AppleDouble 제외 오류: got='{Path.GetFileName(pickedEasy)}'");
            errors++;
        }
        return errors;
    }

    private static int TestMediaDurationCacheAndSharedRead(string tmp, Action<string> Fail)
    {
        int errors = 0;
        var dir = Path.Combine(tmp, "media_cache_p2");
        Directory.CreateDirectory(dir);
        var wavPath = Path.Combine(dir, "Sample.wav");

        // 44바이트 헤더 + 1초 분량 PCM (8000Hz, mono, 8bit = 8000 bytes)
        const int sampleRate = 8000;
        const int dataBytes = 8000;
        var wav = new byte[44 + dataBytes];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0);
        BitConverter.GetBytes(36 + dataBytes).CopyTo(wav, 4);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(wav, 8);
        BitConverter.GetBytes(16).CopyTo(wav, 16);
        BitConverter.GetBytes((short)1).CopyTo(wav, 20); // PCM
        BitConverter.GetBytes((short)1).CopyTo(wav, 22); // channels
        BitConverter.GetBytes(sampleRate).CopyTo(wav, 24);
        BitConverter.GetBytes(sampleRate).CopyTo(wav, 28); // byteRate
        BitConverter.GetBytes((short)1).CopyTo(wav, 32); // blockAlign
        BitConverter.GetBytes((short)8).CopyTo(wav, 34); // bitsPerSample
        Encoding.ASCII.GetBytes("data").CopyTo(wav, 36);
        BitConverter.GetBytes(dataBytes).CopyTo(wav, 40);
        File.WriteAllBytes(wavPath, wav);

        using (var writer = new FileStream(wavPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            var d1 = MediaDuration.Audio(wavPath);
            var d2 = MediaDuration.Audio(wavPath.ToLowerInvariant());
            if (d1 == null || Math.Abs(d1.Value - 1.0) > 0.01)
            {
                Fail($"MediaDuration.Audio(shared WAV) = {d1} (기대 1.0)");
                errors++;
            }
            if (d2 == null || Math.Abs(d2.Value - 1.0) > 0.01)
            {
                Fail($"MediaDuration.Audio(대소문자 다른 캐시 키) = {d2} (기대 1.0)");
                errors++;
            }
            // 다른 kind("ogg") 캐시 키는 "audio"와 충돌하지 않아야 한다.
            var oggResult = MediaDuration.Ogg(wavPath);
            if (oggResult != null)
            {
                Fail($"MediaDuration.Ogg(WAV) 캐시 충돌: {oggResult} (기대 null)");
                errors++;
            }
        }
        return errors;
    }

    private static int TestBmsWavRoleSpanAndEncodingShared(string tmp, Action<string> Fail)
    {
        int errors = 0;
        var chart = BmsConverter.ParseLines(new[]
        {
            "#BPM 120",
            "#WAV01 MUSIC.WAV",
            "#WAV02 ShortNote.wav",
            "#00201:01",
            "#00111:02",
        }, "wav_role_span.bms");
        var json = BmsConverter.Convert(chart, "music.wav", null, null);
        var bgms = json["bgms"] as JsonArray;
        double bgmPos = bgms != null && bgms.Count > 0 ? BmsConverter.ReadDouble(bgms[0]?["position"], -1) : -1;
        if (Math.Abs(bgmPos - 3.0) > 1e-9)
        {
            Fail($"BmsConverter.Convert 대소문자 무시 WAV 매칭 실패: bgmPos={bgmPos} (기대 3.0)");
            errors++;
        }

        // Shared read while open for write
        var sharedFile = Path.Combine(tmp, "shared_bytes_p2.txt");
        var expected = Encoding.UTF8.GetBytes("shared-content-한글");
        File.WriteAllBytes(sharedFile, expected);
        using (var writer = new FileStream(sharedFile, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            var actual = EncodingHelper.ReadAllBytesShared(sharedFile);
            if (!actual.AsSpan().SequenceEqual(expected))
            {
                Fail("EncodingHelper.ReadAllBytesShared 쓰기 열림 파일 읽기 불일치");
                errors++;
            }
        }

        // Windows-1252 fallback (0xE9 + ASCII 'x' is invalid in CP949/932/936/950 & UTF-8)
        int cp1252 = EncodingHelper.DetectCodePage(new byte[] { (byte)'C', (byte)'a', (byte)'f', 0xE9 });
        if (cp1252 != EncodingHelper.Latin1CodePage)
        {
            Fail($"DetectCodePage(Win1252 fallback) = {cp1252} (기대 {EncodingHelper.Latin1CodePage})");
            errors++;
        }
        return errors;
    }

    private static int TestP3AuditRegressions(string tmp, Action<string> Fail)
    {
        int errors = 0;

        // 1. DefaultBpm constant & header fallback
        if (Math.Abs(BmsConverter.DefaultBpm - 130.0) > 1e-9)
        {
            Fail($"BmsConverter.DefaultBpm = {BmsConverter.DefaultBpm} (기대 130)");
            errors++;
        }
        var emptyBpmChart = BmsConverter.ParseLines(new[] { "#WAV01 ShortNote.wav", "#00111:01" }, "p3_default_bpm.bms");
        if (Math.Abs(emptyBpmChart.Bpm - BmsConverter.DefaultBpm) > 1e-9)
        {
            Fail($"빈 BPM 헤더 기본값 불일치: {emptyBpmChart.Bpm}");
            errors++;
        }

        // 2. BmsConverter DetectWavKeyWidth + PopulateChannelObjects (3자리 #STOP001 + 2자리 #WAV01)
        var mixedChart = BmsConverter.ParseLines(new[]
        {
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#STOP001 48",
            "#00109:001",
            "#00211:01",
        }, "p3_mixed_width.bms");
        if (mixedChart.StopTable.Count != 1 || mixedChart.Objects.Count != 2)
        {
            Fail($"혼합 폭 BMS 파싱 실패: stops={mixedChart.StopTable.Count}, objs={mixedChart.Objects.Count}");
            errors++;
        }

        // 3. TextSanitizer.SanitizeFileName 리팩토링 회귀
        if (TextSanitizer.SanitizeFileName("clean_name") != "clean_name"
            || TextSanitizer.SanitizeFileName("a/b:c.txt") != "a_b_c.txt"
            || TextSanitizer.SanitizeFileName("CON.json") != "_CON.json"
            || TextSanitizer.SanitizeFileName("trail... ") != "trail"
            || TextSanitizer.SanitizeFileName("...") != string.Empty)
        {
            Fail("TextSanitizer.SanitizeFileName p3 회귀 불일치");
            errors++;
        }

        // 4. EncodingHelper.ReadAllBytesShared 빈 파일 경계
        var emptyFile = Path.Combine(tmp, "empty_shared_p3.txt");
        File.WriteAllBytes(emptyFile, Array.Empty<byte>());
        if (EncodingHelper.ReadAllBytesShared(emptyFile).Length != 0)
        {
            Fail("EncodingHelper.ReadAllBytesShared(빈 파일) 길이 != 0");
            errors++;
        }

        // 5. MediaDuration.Audio odd-sized INFO chunk padding (TryReadWavChunk regression)
        var paddedWav = Path.Combine(tmp, "padded_p3.wav");
        using (var fs = File.Create(paddedWav))
        using (var bw = new BinaryWriter(fs))
        {
            const uint sampleRate = 44100;
            const ushort channels = 1, bits = 16;
            const uint byteRate = sampleRate * channels * (bits / 8);
            const uint dataBytes = byteRate; // 1.0 sec
            const uint junkSize = 3; // 홀수 크기 → 패딩 1바이트
            bw.Write("RIFF"u8);
            bw.Write(4 + (8 + 16) + (8 + junkSize + 1) + (8 + dataBytes));
            bw.Write("WAVE"u8);
            bw.Write("fmt "u8); bw.Write(16u); bw.Write((ushort)1); bw.Write(channels);
            bw.Write(sampleRate); bw.Write(byteRate); bw.Write((ushort)(channels * (bits / 8))); bw.Write(bits);
            bw.Write("JUNK"u8); bw.Write(junkSize); bw.Write(new byte[] { 1, 2, 3, 0 });
            bw.Write("data"u8); bw.Write(dataBytes); bw.Write(new byte[dataBytes]);
        }
        var paddedDur = MediaDuration.Audio(paddedWav);
        if (paddedDur == null || Math.Abs(paddedDur.Value - 1.0) > 0.01)
        {
            Fail($"MediaDuration.Audio(odd chunk padded WAV) = {paddedDur} (기대 1.0)");
            errors++;
        }

        return errors;
    }

    private static int TestP4AuditRegressions(Action<string> Fail)
    {
        int errors = 0;

        // 1. SectionLayout.Normalize 극단적 작은 구간·비유한 endPosition·중복 startPosition 회귀
        var tinyChart = new JsonObject
        {
            ["initialBpm"] = 120,
            ["endPosition"] = 1e-12,
            ["sections"] = new JsonArray
            {
                new JsonObject { ["name"] = "A", ["startPosition"] = 0 },
                new JsonObject { ["name"] = "DUP", ["startPosition"] = 0 },
            },
        };
        var tinySections = SectionLayout.Normalize(tinyChart, 100);
        if (tinySections == null || tinySections.Count == 0 || tinySections.Count > 100)
        {
            Fail($"SectionLayout.Normalize(극단 소수 endPosition) 실패: count={tinySections?.Count}");
            errors++;
        }
        var invalidEnd = new JsonObject { ["initialBpm"] = 120, ["endPosition"] = 0 };
        if (SectionLayout.Normalize(invalidEnd, 5) != null)
        {
            Fail("SectionLayout.Normalize(endPosition=0) null 반환 실패");
            errors++;
        }
        var nanEnd = new JsonObject { ["initialBpm"] = 120, ["endPosition"] = double.NaN };
        if (SectionLayout.Normalize(nanEnd, 5) != null)
        {
            Fail("SectionLayout.Normalize(endPosition=NaN) null 반환 실패");
            errors++;
        }
        if (SectionLayout.Equal(0).Count != 0 || SectionLayout.Equal(-3).Count != 0 || SectionLayout.Equal(5).Count != 5)
        {
            Fail("SectionLayout.Equal(0/-3/5) 경계값 실패");
            errors++;
        }

        // 2. SongOwnershipStore 불일치 상태 시 잠긴 쪽 우선 & 범위 밖 입력 무해성
        var store = new SongOwnershipStore();
        store.Record("conflict", SongOwnershipStore.Available, false);
        store.Record("conflict", SongOwnershipStore.NotOwned, false);
        store.Record("conflict", SongOwnershipStore.Lock, false);
        if (!store.ResolveState("conflict", out bool esd, out bool owned) || !esd || owned)
        {
            Fail($"SongOwnershipStore.ResolveState 불일치 잠금 우선 실패: esd={esd}, owned={owned}");
            errors++;
        }
        if (store.Record("", SongOwnershipStore.Available, true) || store.Record("s", -1, true) || store.Record("s", 99, true)
            || store.TryGet("", SongOwnershipStore.Available, out _) || store.TryGet("s", 99, out _))
        {
            Fail("SongOwnershipStore 빈 키/범위 밖 kind 가드 실패");
            errors++;
        }

        // 3. BmsConverter 헤더 슬롯 등록 헬퍼 분리 회귀 (#WAV/#BPM/#STOP 정상 + 지시어 제외)
        var slotChart = BmsConverter.ParseLines(new[]
        {
            "#BPM 128",
            "#WAV01 \"ShortNote.wav\"",
            "#WAVCMD 01 100",
            "#BPM01 192.5",
            "#BPMMAX 300",
            "#BPMINFO ignored",
            "#STOP01 48",
            "#STOPVOL 100",
            "#STOP02 99999999",
            "#00111:01",
        }, "p4_header_slots.bms");
        if (slotChart.Wav.Count != 1 || slotChart.Wav.GetValueOrDefault("01") != "ShortNote.wav"
            || slotChart.BpmTable.Count != 1 || Math.Abs(slotChart.BpmTable.GetValueOrDefault("01") - 192.5) > 1e-9
            || slotChart.StopTable.Count != 1 || Math.Abs(slotChart.StopTable.GetValueOrDefault("01") - 48) > 1e-9)
        {
            Fail($"BMS 헤더 슬롯 분리 회귀 실패: wav={slotChart.Wav.Count}, bpm={slotChart.BpmTable.Count}, stop={slotChart.StopTable.Count}");
            errors++;
        }

        return errors;
    }

    private static int TestP5AuditRegressions(string tmp, Action<string> Fail)
    {
        int errors = 0;

        // 1. TextNormalizer.ToNumberText null/빈 문자열/전각+쉼표 소수점 경계
        if (TextNormalizer.ToNumberText(null) != string.Empty
            || TextNormalizer.ToNumberText("") != string.Empty
            || TextNormalizer.ToNumberText("   ") != string.Empty
            || TextNormalizer.ToNumberText("１２,５") != "12.5")
        {
            Fail("TextNormalizer.ToNumberText p5 경계값 불일치");
            errors++;
        }

        // 2. JsonMapFile.Write 고유 임시 파일 정리 및 백업 생성 확인
        var uniqueMapPath = Path.Combine(tmp, "p5_unique_map.json");
        var warns = new List<string>();
        if (!JsonMapFile.Write(uniqueMapPath, new Dictionary<string, int> { ["k1"] = 1 }, warns.Add)
            || !JsonMapFile.Write(uniqueMapPath, new Dictionary<string, int> { ["k1"] = 2 }, warns.Add)
            || !File.Exists(uniqueMapPath + ".bak")
            || Directory.GetFiles(tmp, "p5_unique_map.json.*.tmp").Length != 0
            || !JsonMapFile.TryRead(uniqueMapPath, out var mapAfter, out _, minValue: 1)
            || mapAfter.GetValueOrDefault("k1") != 2)
        {
            Fail($"JsonMapFile.Write 고유 임시 파일 정리/교체 실패 (warnings={warns.Count})");
            errors++;
        }

        // 3. MediaDuration.Mp4 version 1(64비트) 및 fragmented mehd version 1 파싱 (TryReadVersionedDuration 회귀)
        var mp4V1Path = Path.Combine(tmp, "p5_v1.mp4");
        var mp4V1 = new byte[60]; // moov(8) + mvhd header(8) + v1 body(44: ver/flags 4 + create 8 + mod 8 + scale 4 + dur 8 + rest 12)
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(mp4V1.AsSpan(0, 4), (uint)mp4V1.Length);
        Encoding.ASCII.GetBytes("moov").CopyTo(mp4V1, 4);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(mp4V1.AsSpan(8, 4), 52);
        Encoding.ASCII.GetBytes("mvhd").CopyTo(mp4V1, 12);
        mp4V1[16] = 1; // version 1
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(mp4V1.AsSpan(36, 4), 1000);  // timescale at body+20
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(mp4V1.AsSpan(40, 8), 8500);  // duration at body+24 -> 8.5s
        File.WriteAllBytes(mp4V1Path, mp4V1);
        var mp4V1Dur = MediaDuration.Mp4(mp4V1Path);
        if (mp4V1Dur == null || Math.Abs(mp4V1Dur.Value - 8.5) > 0.001)
        {
            Fail($"MediaDuration.Mp4(mvhd v1) = {mp4V1Dur} (기대 8.5)");
            errors++;
        }

        var fragV1Path = Path.Combine(tmp, "p5_frag_v1.mp4");
        var fragV1 = new byte[60 + 8 + 20]; // mvex(8) + mehd header(8) + v1 body(12)
        mp4V1.CopyTo(fragV1, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(fragV1.AsSpan(0, 4), (uint)fragV1.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(fragV1.AsSpan(40, 8), 0); // mvhd dur=0
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(fragV1.AsSpan(60, 4), 28);
        Encoding.ASCII.GetBytes("mvex").CopyTo(fragV1, 64);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(fragV1.AsSpan(68, 4), 20);
        Encoding.ASCII.GetBytes("mehd").CopyTo(fragV1, 72);
        fragV1[76] = 1; // version 1
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(fragV1.AsSpan(80, 8), 11250); // 11.25s
        File.WriteAllBytes(fragV1Path, fragV1);
        var fragV1Dur = MediaDuration.Mp4(fragV1Path);
        if (fragV1Dur == null || Math.Abs(fragV1Dur.Value - 11.25) > 0.001)
        {
            Fail($"MediaDuration.Mp4(mehd v1) = {fragV1Dur} (기대 11.25)");
            errors++;
        }

        // 4. BmsConverter.TryPlayLevel 특수 표기 및 상·하한 경계
        if (!BmsConverter.TryPlayLevel("12+", out var lv1) || lv1 != 12
            || !BmsConverter.TryPlayLevel("Lv.7", out var lv2) || lv2 != 7
            || !BmsConverter.TryPlayLevel("★5", out var lv3) || lv3 != 5
            || !BmsConverter.TryPlayLevel("999", out var lv4) || lv4 != 99
            || !BmsConverter.TryPlayLevel("12.6", out var lv5) || lv5 != 13
            || BmsConverter.TryPlayLevel("-3", out _)
            || BmsConverter.TryPlayLevel("0", out _)
            || BmsConverter.TryPlayLevel("", out _))
        {
            Fail("BmsConverter.TryPlayLevel 특수 표기/경계 검증 실패");
            errors++;
        }

        // 5. TextSanitizer.IsPathWithinDirectory 경로 경계 (OS 대소문자 의미론 반영)
        var baseDir = Path.Combine(tmp, "boundary_root");
        var child = Path.Combine(baseDir, "chart.json");
        var sibling = Path.Combine(tmp, "boundary_root2", "chart.json");
        var escaped = Path.Combine(baseDir, "..", "other.json");
        if (!TextSanitizer.IsPathWithinDirectory(baseDir, child)
            || TextSanitizer.IsPathWithinDirectory(baseDir, sibling)
            || TextSanitizer.IsPathWithinDirectory(baseDir, escaped))
        {
            Fail("TextSanitizer.IsPathWithinDirectory 기본 경계 검증 실패");
            errors++;
        }
        if (OperatingSystem.IsWindows())
        {
            var upperChild = Path.Combine(baseDir.ToUpperInvariant(), "CHART.JSON");
            if (!TextSanitizer.IsPathWithinDirectory(baseDir, upperChild))
            {
                Fail("TextSanitizer.IsPathWithinDirectory Windows 대소문자 무시 검증 실패");
                errors++;
            }
        }

        return errors;
    }

    private sealed class TestDummyNormalType
    {
        public int Value { get; set; }
    }
}
