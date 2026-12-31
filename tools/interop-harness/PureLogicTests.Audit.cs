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

    private sealed class TestDummyNormalType
    {
        public int Value { get; set; }
    }
}
