using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using PLATiNALAB.Mod;

internal static partial class PureLogicTests
{
    private static int TestBmsConverter(string tmp)
    {
        int failed = 0;
        var bmsPath = Path.Combine(tmp, "test_hard.bms");
        File.WriteAllText(bmsPath, string.Join('\n',
            "#TITLE Test   Song",
            "#ARTIST Don ' t Stop",
            "#BPM 150",
            "#PLAYLEVEL 9",
            "#LNOBJ 04",
            "#WAV01 ShortNote.wav",
            "#WAV02 LongNote 홀드 시작.wav",
            "#WAV03 LongNote 홀드 끝.wav",
            "#WAV04 PitchNote.wav",
            "#WAV05 music.ogg",
            "#WAV06 PitchNote.wav",
            "#BPM01 180",
            "#BPM02 0",
            "#00001:0500",
            "#00116:01000200",
            "#00116:00000003",
            "#00108:0102",
            "#00211:0104",
            "#00252:01000100",
            "#00313:0600"));

        var hdr = BmsConverter.ParseHeader(bmsPath);
        if (hdr.Title != "Test Song" || hdr.Artist != "Don't Stop" || Math.Abs(hdr.Bpm - 150) > 0.001 || hdr.PlayLevel != 9)
        {
            Console.WriteLine($"   [FAIL BmsHeader] title='{hdr.Title}' artist='{hdr.Artist}' bpm={hdr.Bpm} lv={hdr.PlayLevel}");
            failed++;
        }

        var bms = BmsConverter.Parse(bmsPath);
        var baseChart = new JsonObject
        {
            ["bgms"] = new JsonArray { new JsonObject { ["position"] = 1, ["sound"] = "base.fmod.ogg", ["column"] = 0 } },
            ["notes"] = new JsonArray(),
            ["sections"] = new JsonArray(),
        };
        var ppp = BmsConverter.Convert(bms, "music.ogg", new[] { "16", "11", "12", "13" }, baseChart);
        var notes = ppp["notes"]?.AsArray();
        // 기대: #00116 단노트(01) + 롱노트(02~03), #00211 LNOBJ 롱노트(01~04), #00252 LNTYPE1 롱노트(01~01), #00313 피치노트(04 -> key 255) = 총 5노트
        if (notes == null || notes.Count != 5)
        {
            Console.WriteLine($"   [FAIL BmsConvert] 노트 수={notes?.Count} (기대 5)");
            return failed + 1;
        }
        int holds = notes.Count(n => n!["endPosition"] != null);
        int pitches = notes.Count(n => n!["key"]?.GetValue<int>() == BmsConverter.PitchKey);
        if (holds != 3 || pitches != 1)
        {
            Console.WriteLine($"   [FAIL BmsConvert] holds={holds} (기대 3), pitches={pitches} (기대 1)");
            failed++;
        }
        var bpms = ppp["bpms"]?.AsObject();
        if (bpms == null || bpms.Count != 1 || Math.Abs((bpms["2"]?.GetValue<double>() ?? 0) - 180) > 0.001)
        {
            Console.WriteLine($"   [FAIL BmsConvert] bpms 필터링 실패: {bpms?.ToJsonString()}");
            failed++;
        }

        // 난이도 정규화 다국어 회귀
        var diffCases = new (string input, string expected)[]
        {
            ("", "easy"), ("EZ", "easy"), ("简单", "easy"), ("하드", "hard"),
            ("专家", "over"), ("SP", "plus"), ("테스트", "testpattern"), ("custom_diff", "custom_diff"),
        };
        foreach (var (input, expected) in diffCases)
        {
            var actual = BmsConverter.NormalizeDifficulty(input);
            if (actual != expected)
            {
                Console.WriteLine($"   [FAIL NormalizeDifficulty] '{input}' -> '{actual}' (기대 '{expected}')");
                failed++;
            }
        }
        // 탭 구분자 BMS 헤더(#TITLE\t..., #WAV01\t...) 지원 회귀
        var tabBmsPath = Path.Combine(tmp, "tab_header.bms");
        File.WriteAllText(tabBmsPath, "#TITLE\tTab Song\n#ARTIST\tTab Artist\n#BPM\t140\n#WAV01\tShortNote.wav\n#00116:0100\n");
        var tabHdr = BmsConverter.ParseHeader(tabBmsPath);
        if (tabHdr.Title != "Tab Song" || tabHdr.Artist != "Tab Artist" || Math.Abs(tabHdr.Bpm - 140) > 0.001)
        {
            Console.WriteLine($"   [FAIL BmsTabHeader] title='{tabHdr.Title}' artist='{tabHdr.Artist}' bpm={tabHdr.Bpm}");
            failed++;
        }
        // #RANDOM/#IF: 1번 분기만 변환해야 한다 (분기마다 노트가 있으면 겹치지 않아야 함)
        var randPath = Path.Combine(tmp, "random.bms");
        File.WriteAllText(randPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#RANDOM 2",
            "#IF 1",
            "#00111:01",
            "#ENDIF",
            "#IF 2",
            "#00112:01",
            "#ENDIF",
            "#ENDRANDOM",
            "#00113:01"));
        var randChart = BmsConverter.Parse(randPath);
        var randChannels = randChart.Objects.Select(o => o.Channel).OrderBy(c => c).ToArray();
        if (randChannels.Length != 2 || randChannels[0] != "11" || randChannels[1] != "13")
        {
            Console.WriteLine($"   [FAIL BmsRandom] 채널={string.Join(",", randChannels)} (기대 11,13)");
            failed++;
        }

        // 같은 위치·레인에 겹친 노트는 하나로, 4개를 넘는 명시 레인은 앞 4개만
        var dupPath = Path.Combine(tmp, "dup.bms");
        File.WriteAllText(dupPath, string.Join('\n',
            "#BPM 120", "#WAV01 ShortNote.wav",
            "#00111:01", "#00111:01", "#00112:01"));
        var dupPpp = BmsConverter.Convert(BmsConverter.Parse(dupPath), null, new[] { "11", "12", "13", "14", "15" }, null);
        int dupNotes = dupPpp["notes"]!.AsArray().Count;
        if (dupNotes != 2)
        {
            Console.WriteLine($"   [FAIL BmsDuplicate] 노트 수={dupNotes} (기대 2)");
            failed++;
        }

        // 단노트와 롱노트 시작이 같은 자리면 하나로 합치고 롱노트를 남긴다 (16차)
        var overlapPath = Path.Combine(tmp, "overlap.bms");
        File.WriteAllText(overlapPath, string.Join('\n',
            "#BPM 120", "#WAV01 ShortNote.wav", "#WAV02 LongNote 홀드 시작.wav", "#WAV03 LongNote 홀드 끝.wav",
            "#00111:01", "#00111:02", "#00211:03"));
        var overlapNotes = BmsConverter.Convert(BmsConverter.Parse(overlapPath), null, new[] { "11" }, null)["notes"]!.AsArray();
        if (overlapNotes.Count != 1 || overlapNotes[0]!["endPosition"] == null)
        {
            Console.WriteLine($"   [FAIL BmsOverlapHold] 노트 수={overlapNotes.Count} (기대 1, 롱노트)");
            failed++;
        }

        // #ELSE/#ELSEIF/#IFEND: 1번 분기를 골랐으면 나머지 분기는 넣지 않는다 (16차)
        var elsePath = Path.Combine(tmp, "else.bms");
        File.WriteAllText(elsePath, string.Join('\n',
            "#BPM 0", "#WAV01 ShortNote.wav",
            "#RANDOM 3",
            "#IF 1", "#00111:01",
            "#ELSEIF 2", "#00112:01",
            "#ELSE", "#00113:01",
            "#IFEND",
            "#IF 2", "#00114:01",
            "#ELSE", "#00115:01",
            "#ENDIF",
            "#00118:01"));
        var elseChart = BmsConverter.Parse(elsePath);
        var elseChannels = string.Join(",", elseChart.Objects.Select(o => o.Channel).OrderBy(c => c));
        if (elseChannels != "11,15,18")
        {
            Console.WriteLine($"   [FAIL BmsElse] 채널={elseChannels} (기대 11,15,18)");
            failed++;
        }
        if (Math.Abs(elseChart.Bpm - 130) > 1e-9)
        {
            Console.WriteLine($"   [FAIL BmsZeroBpm] #BPM 0 → {elseChart.Bpm} (기대 기본값 130)");
            failed++;
        }

        // JSON 숫자 읽기: double/int/long/JsonElement/문자열 및 NaN/Infinity 방어
        if (BmsConverter.ReadDouble(JsonValue.Create(1), -1) != 1 ||
            BmsConverter.ReadDouble(JsonValue.Create(10_000_000_000L), -1) != 10_000_000_000L ||
            BmsConverter.ReadDouble(JsonNode.Parse("2.5"), -1) != 2.5 ||
            BmsConverter.ReadDouble(JsonValue.Create("3"), -1) != 3 ||
            BmsConverter.ReadDouble(JsonValue.Create(double.NaN), -1) != -1 ||
            BmsConverter.ReadDouble(JsonValue.Create(double.PositiveInfinity), -1) != -1 ||
            BmsConverter.ReadDouble(null, -1) != -1)
        {
            Console.WriteLine("   [FAIL ReadDouble] double/int/long/JsonElement/문자열/NaN/null 값 읽기");
            failed++;
        }

        // 길이 → endPosition 계산: BPM 변속 구간별 반영 + 비정상 키(음수/NaN/Infinity) 방어
        // 120BPM = 마디당 2초. 시작 위치 1에서 4초 → 위치 3.
        double flat = ChartTiming.PositionAfterSeconds(1, 4, 120, null);
        // 위치 2에서 240BPM으로 변속: 첫 2초에 1마디(→위치 2), 남은 2초는 마디당 1초 → 위치 4
        var change = new JsonObject { ["2"] = 240, ["-1"] = 999, ["NaN"] = 300, ["Infinity"] = 300 };
        double fast = ChartTiming.PositionAfterSeconds(1, 4, 120, change);
        // 시작 위치(1)에서 이미 적용된 변속은 초기 BPM 대신 쓴다
        double already = ChartTiming.PositionAfterSeconds(2, 2, 120, change);
        if (Math.Abs(flat - 3) > 1e-9 || Math.Abs(fast - 4) > 1e-9 || Math.Abs(already - 4) > 1e-9)
        {
            Console.WriteLine($"   [FAIL PositionAfterSeconds] flat={flat} (기대 3) fast={fast} (기대 4) already={already} (기대 4)");
            failed++;
        }

        // 26차: #BPMxx Infinity/NaN/음수 필터링(JSON 직렬화 크래시 방지), 3자리 #WAV + 2자리 08채널 변속, 언더스코어/하이픈 롱노트 키음 회귀
        var extBmsPath = Path.Combine(tmp, "ext_bpm_ln.bms");
        File.WriteAllText(extBmsPath, string.Join('\n',
            "#BPM 120",
            "#WAV001 hold_start.wav",
            "#WAV002 hold-end.wav",
            "#BPM01 200",
            "#BPM02 Infinity",
            "#BPM03 NaN",
            "#BPM04 -50",
            "#00108:01020304",
            "#00111:001000",
            "#00211:002000"));
        var extPpp = BmsConverter.Convert(BmsConverter.Parse(extBmsPath), null, new[] { "11" }, null);
        var extBpms = extPpp["bpms"]!.AsObject();
        var extNotes = extPpp["notes"]!.AsArray();
        try
        {
            _ = extPpp.ToJsonString(); // Infinity/NaN이 남아 있으면 직렬화 예외
        }
        catch (Exception e)
        {
            Console.WriteLine($"   [FAIL BmsExtBpmSerialize] JSON 직렬화 예외: {e.Message}");
            failed++;
        }
        if (extBpms.Count != 1 || Math.Abs((extBpms["2"]?.GetValue<double>() ?? 0) - 200) > 1e-9)
        {
            Console.WriteLine($"   [FAIL BmsExtBpm] 3자리 WAV + 08채널 변속/비정상 BPM 필터링 실패: {extBpms.ToJsonString()}");
            failed++;
        }
        if (extNotes.Count != 1 || extNotes[0]!["endPosition"] == null)
        {
            Console.WriteLine($"   [FAIL BmsExtHoldName] hold_start/hold-end 롱노트 인식 실패: count={extNotes.Count}");
            failed++;
        }

        // STARGAZER 차트의 홀드 표기(hold 시작 / hold 끝)
        var sgHoldPath = Path.Combine(tmp, "stargazer_hold.bms");
        File.WriteAllText(sgHoldPath, string.Join('\n',
            "#BPM 120",
            "#WAV001 hold 시작.wav",
            "#WAV002 hold 끝.wav",
            "#00111:001002"));
        var sgHoldNotes = BmsConverter.Convert(BmsConverter.Parse(sgHoldPath), null, new[] { "11" }, null)["notes"]!.AsArray();
        if (sgHoldNotes.Count != 1 || sgHoldNotes[0]!["endPosition"] == null)
        {
            Console.WriteLine($"   [FAIL BmsStargazerHoldName] hold 시작/hold 끝 롱노트 인식 실패: count={sgHoldNotes.Count}");
            failed++;
        }

        // 28차: #LNOBJ 소문자/여분 길이 정규화 + 대문자 채널 데이터 매칭
        var lnObjCasePath = Path.Combine(tmp, "lnobj_case.bms");
        File.WriteAllText(lnObjCasePath, string.Join('\n',
            "#BPM 120",
            "#LNOBJ 0a0",
            "#WAV01 ShortNote.wav",
            "#00111:010A"));
        var lnObjNotes = BmsConverter.Convert(BmsConverter.Parse(lnObjCasePath), null, new[] { "11" }, null)["notes"]!.AsArray();
        if (lnObjNotes.Count != 1 || lnObjNotes[0]!["endPosition"] == null)
        {
            Console.WriteLine($"   [FAIL BmsLnObjCase] #LNOBJ 정규화 롱노트 변환 실패: count={lnObjNotes.Count}");
            failed++;
        }

        // 29차: #WAV 큰따옴표 감싼 파일명 인식 + PositionAfterSeconds NaN/Infinity 입력 방어
        var quotedWavPath = Path.Combine(tmp, "quoted_wav.bms");
        File.WriteAllText(quotedWavPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 \"LongNote 홀드 시작.wav\"",
            "#WAV02 \"LongNote 홀드 끝.wav\"",
            "#00111:01",
            "#00211:02"));
        var quotedNotes = BmsConverter.Convert(BmsConverter.Parse(quotedWavPath), null, new[] { "11" }, null)["notes"]!.AsArray();
        if (quotedNotes.Count != 1 || quotedNotes[0]!["endPosition"] == null)
        {
            Console.WriteLine($"   [FAIL BmsQuotedWav] #WAV 큰따옴표 롱노트 변환 실패: count={quotedNotes.Count}");
            failed++;
        }
        double nanPos = ChartTiming.PositionAfterSeconds(double.NaN, double.PositiveInfinity, 120, null);
        if (double.IsNaN(nanPos) || double.IsInfinity(nanPos) || Math.Abs(nanPos - 1) > 1e-9)
        {
            Console.WriteLine($"   [FAIL PositionAfterSecondsNaN] got={nanPos} (기대 1)");
            failed++;
        }

        // 30차: 채널 데이터 공백 무시(#00111: 01 00) + 비정상 범위 BPM(0.01 / 999999) 무시
        var wsBmsPath = Path.Combine(tmp, "whitespace_bpm_range.bms");
        File.WriteAllText(wsBmsPath, string.Join('\n',
            "#BPM 0.01",
            "#BPM01 999999",
            "#WAV01 ShortNote.wav",
            "#00108: 01 00",
            "#00111: 01 00"));
        var wsChart = BmsConverter.Parse(wsBmsPath);
        var wsPpp = BmsConverter.Convert(wsChart, null, new[] { "11" }, null);
        if (Math.Abs(wsChart.Bpm - 130) > 1e-9 || wsPpp["bpms"]!.AsObject().Count != 0 || wsPpp["notes"]!.AsArray().Count != 1)
        {
            Console.WriteLine($"   [FAIL BmsWhitespaceRange] bpm={wsChart.Bpm} bpms={wsPpp["bpms"]!.AsObject().Count} notes={wsPpp["notes"]!.AsArray().Count}");
            failed++;
        }

        // 31차: 대량 "00" 빈 슬롯을 포함한 고분할(192분할) BMS 파싱 정확도
        var denseBmsPath = Path.Combine(tmp, "dense_zero.bms");
        var denseLine = new string('0', 382) + "01"; // 192분할 중 마지막 슬롯만 노트
        File.WriteAllText(denseBmsPath, $"#BPM 120\n#WAV01 ShortNote.wav\n#00111:{denseLine}\n");
        var denseChart = BmsConverter.Parse(denseBmsPath);
        if (denseChart.Objects.Count != 1 || Math.Abs(denseChart.Objects[0].Fraction - 191.0 / 192.0) > 1e-9)
        {
            Console.WriteLine($"   [FAIL BmsDenseZero] count={denseChart.Objects.Count}");
            failed++;
        }

        // 32차: #PLAYLEVEL 소수점(9.6 -> 10) 반올림 + #00102:1.0 기본 4/4 박자 MeterChanges 미등록 회귀
        var lvlMeterPath = Path.Combine(tmp, "level_meter.bms");
        File.WriteAllText(lvlMeterPath, "#BPM 120\n#PLAYLEVEL 9.6\n#WAV01 ShortNote.wav\n#00102:1.0\n#00111:01\n");
        var lvlMeterChart = BmsConverter.Parse(lvlMeterPath);
        if (lvlMeterChart.PlayLevel != 10 || lvlMeterChart.MeterChanges.Count != 0)
        {
            Console.WriteLine($"   [FAIL BmsLevelMeter] level={lvlMeterChart.PlayLevel} (기대 10) meters={lvlMeterChart.MeterChanges.Count} (기대 0)");
            failed++;
        }

        // 33차: 음수 마디(#-0111:01) 무시 + 중복 lanes(16, 16, 11, 12) 레인 소실 방지
        var negLanePath = Path.Combine(tmp, "neg_measure_dup_lanes.bms");
        File.WriteAllText(negLanePath, "#BPM 120\n#WAV01 ShortNote.wav\n#-0111:01\n#00116:01\n#00111:01\n#00112:01\n");
        var negLanePpp = BmsConverter.Convert(BmsConverter.Parse(negLanePath), null, new[] { "16", "16", "11", "12" }, null);
        var negLaneNotes = negLanePpp["notes"]!.AsArray();
        if (negLaneNotes.Count != 3 || negLaneNotes[0]!["key"]?.GetValue<int>() != 1 || negLaneNotes[1]!["key"]?.GetValue<int>() != 2 || negLaneNotes[2]!["key"]?.GetValue<int>() != 3)
        {
            Console.WriteLine($"   [FAIL BmsNegDupLanes] notes={negLaneNotes.ToJsonString()}");
            failed++;
        }

        failed += TestBmsConverterExtended(tmp);
        return failed;
    }
}
