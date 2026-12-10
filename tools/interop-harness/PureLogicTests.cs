using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using PLATiNALAB.Mod;

internal static class PureLogicTests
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
            failed += TestAuditRegressions();
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
        Console.WriteLine($"[PureLogic] 실패 {failed}건");
        return failed == 0;
    }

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
        double flat = BmsConverter.PositionAfterSeconds(1, 4, 120, null);
        // 위치 2에서 240BPM으로 변속: 첫 2초에 1마디(→위치 2), 남은 2초는 마디당 1초 → 위치 4
        var change = new JsonObject { ["2"] = 240, ["-1"] = 999, ["NaN"] = 300, ["Infinity"] = 300 };
        double fast = BmsConverter.PositionAfterSeconds(1, 4, 120, change);
        // 시작 위치(1)에서 이미 적용된 변속은 초기 BPM 대신 쓴다
        double already = BmsConverter.PositionAfterSeconds(2, 2, 120, change);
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
        double nanPos = BmsConverter.PositionAfterSeconds(double.NaN, double.PositiveInfinity, 120, null);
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

        // 34차: FindFor 미존재 폴더 안전 반환(null) + 대문자 확장자(.BMS/.BME) 탐색
        if (BmsConverter.FindFor(Path.Combine(tmp, "missing_folder"), "easy") != null)
        {
            Console.WriteLine("   [FAIL BmsFindMissingFolder] 미존재 폴더에서 null이 아닌 값 반환");
            failed++;
        }
        var upperDir = Path.Combine(tmp, "upper_ext");
        Directory.CreateDirectory(upperDir);
        File.WriteAllText(Path.Combine(upperDir, "song_hard.BMS"), "");
        File.WriteAllText(Path.Combine(upperDir, "song_easy.BME"), "");
        if (Path.GetFileName(BmsConverter.FindFor(upperDir, "hard") ?? "") != "song_hard.BMS" ||
            Path.GetFileName(BmsConverter.FindFor(upperDir, "easy") ?? "") != "song_easy.BME")
        {
            Console.WriteLine("   [FAIL BmsFindUpperExt] 대문자 확장자(.BMS/.BME) 탐색 실패");
            failed++;
        }

        // 36차: #WAVCMD/#WAVVOL 지시어가 슬라이스 폭을 3으로 부풀리지 않아야 하며, PitchNote.wav는 채널 무관 인식 + 피치 전용 채널은 자동 레인에서 제외
        var pitchWavCmdPath = Path.Combine(tmp, "pitch_wavcmd.bms");
        File.WriteAllText(pitchWavCmdPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#WAV02 PitchNote.wav",
            "#WAVCMD 00 01 100",
            "#WAVVOL 01 80",
            "#00101:0200",
            "#00216:0200",
            "#00111:0100",
            "#00112:0100",
            "#00113:0100",
            "#00114:0100"));
        var pitchWavCmdChart = BmsConverter.Parse(pitchWavCmdPath);
        if (pitchWavCmdChart.Wav.Count != 2)
        {
            Console.WriteLine($"   [FAIL BmsWavFilter] Wav.Count={pitchWavCmdChart.Wav.Count} (기대 2)");
            failed++;
        }
        var pitchWavCmdPpp = BmsConverter.Convert(pitchWavCmdChart, null, null, null);
        var pitchWavCmdNotes = pitchWavCmdPpp["notes"]!.AsArray();
        int pitchCount = pitchWavCmdNotes.Count(n => n!["key"]?.GetValue<int>() == BmsConverter.PitchKey);
        int laneCount = pitchWavCmdNotes.Count(n => n!["key"]?.GetValue<int>() is >= 1 and <= 4);
        if (pitchCount != 2 || laneCount != 4)
        {
            Console.WriteLine($"   [FAIL BmsPitchAutoLane] pitch={pitchCount} (기대 2), laneNotes={laneCount} (기대 4)");
            failed++;
        }

        // 39차: #BPMCMD 등 비슬롯 지시어 필터링, LNTYPE 1(51~54) NoteChannel 상수 매핑, 동일 수치 위치("2"/"2.0") 안정 정렬
        var bpmCmdPath = Path.Combine(tmp, "bpm_cmd_lntype.bms");
        File.WriteAllText(bpmCmdPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#BPMCMD 999",
            "#BPM01 180",
            "#00151:0100",
            "#00251:0100"));
        var bpmCmdChart = BmsConverter.Parse(bpmCmdPath);
        if (bpmCmdChart.BpmTable.Count != 1 || !bpmCmdChart.BpmTable.ContainsKey("01"))
        {
            Console.WriteLine($"   [FAIL BmsBpmFilter] BpmTable.Count={bpmCmdChart.BpmTable.Count} (기대 1)");
            failed++;
        }
        var lnTypeNotes = BmsConverter.Convert(bpmCmdChart, null, new[] { "11", "12", "13", "14" }, null)["notes"]!.AsArray();
        if (lnTypeNotes.Count != 1 || lnTypeNotes[0]!["endPosition"] == null)
        {
            Console.WriteLine($"   [FAIL BmsLnTypeMap] count={lnTypeNotes.Count} (기대 1, 롱노트)");
            failed++;
        }
        var dupBpmPos = new JsonObject { ["2"] = 120, ["2.0"] = 240 };
        double stablePos = BmsConverter.PositionAfterSeconds(1, 3, 120, dupBpmPos);
        if (Math.Abs(stablePos - 3) > 1e-9)
        {
            Console.WriteLine($"   [FAIL BmsPosStableSort] stablePos={stablePos} (기대 3)");
            failed++;
        }

        // 43차: 중첩 #RANDOM/#IF/#ENDIF 격리, #WAV000 차단, 1-ULP 근접 중복 노트 병합
        var nestedPath = Path.Combine(tmp, "nested_random.bms");
        File.WriteAllText(nestedPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#RANDOM 2",
            "#IF 2",
            "#RANDOM 2",
            "#IF 1",
            "#00111:0100",
            "#ELSE",
            "#00112:0100",
            "#ENDIF",
            "#ENDRANDOM",
            "#00113:0100",
            "#ELSE",
            "#IF 1",
            "#00114:0100",
            "#ENDIF",
            "#ENDIF",
            "#ENDRANDOM"));
        var nestedChart = BmsConverter.Parse(nestedPath);
        if (nestedChart.Objects.Count != 1 || nestedChart.Objects[0].Channel != "14")
        {
            Console.WriteLine($"   [FAIL BmsNestedIf] count={nestedChart.Objects.Count} channels={string.Join(",", nestedChart.Objects.Select(o => o.Channel))}");
            failed++;
        }

        var wavZeroPath = Path.Combine(tmp, "wav_zero.bms");
        File.WriteAllText(wavZeroPath, "#BPM 120\n#WAV000 ignore.wav\n#WAV01 ShortNote.wav\n#00111:0100\n");
        var wavZeroChart = BmsConverter.Parse(wavZeroPath);
        if (wavZeroChart.Wav.Count != 1 || wavZeroChart.Objects.Count != 1)
        {
            Console.WriteLine($"   [FAIL BmsWavZero] wav={wavZeroChart.Wav.Count} obj={wavZeroChart.Objects.Count}");
            failed++;
        }

        var ulpChart = new BmsConverter.BmsChart { Path = Path.Combine(tmp, "ulp_dup.bms"), Bpm = 120 };
        ulpChart.Wav["01"] = "ShortNote.wav";
        ulpChart.Wav["02"] = "LongNote 홀드 시작.wav";
        ulpChart.Wav["03"] = "LongNote 홀드 끝.wav";
        ulpChart.Objects.Add(new BmsConverter.BmsObject(0, "11", 0.3, "01", 0));
        ulpChart.Objects.Add(new BmsConverter.BmsObject(0, "11", 0.3 + 1e-12, "02", 1));
        ulpChart.Objects.Add(new BmsConverter.BmsObject(1, "11", 0.0, "03", 2));
        var ulpNotes = BmsConverter.Convert(ulpChart, null, new[] { "11" }, null)["notes"]!.AsArray();
        if (ulpNotes.Count != 1 || ulpNotes[0]!["endPosition"] == null)
        {
            Console.WriteLine($"   [FAIL BmsUlpMerge] count={ulpNotes.Count}");
            failed++;
        }

        // 45차: 건너뛴 #IF 내 #RANDOM(ENDRANDOM 유무)·활성 #IF 내 미종료 #SETRANDOM·UTF-8 BOM+선행공백·Infinity 초기 BPM 방어
        var skippedRndPath = Path.Combine(tmp, "skipped_random.bms");
        File.WriteAllText(skippedRndPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#SETRANDOM 2",
            "#IF 1",
            "#RANDOM 2",
            "#00111:0100",
            "#ENDIF",
            "#IF 2",
            "#00112:0100",
            "#ENDIF",
            "#ENDRANDOM"));
        var skippedRndChart = BmsConverter.Parse(skippedRndPath);
        if (skippedRndChart.Objects.Count != 1 || skippedRndChart.Objects[0].Channel != "12")
        {
            Console.WriteLine($"   [FAIL BmsSkippedRandomNoEnd] count={skippedRndChart.Objects.Count} channels={string.Join(",", skippedRndChart.Objects.Select(o => o.Channel))}");
            failed++;
        }

        var skippedEndRndPath = Path.Combine(tmp, "skipped_endrandom.bms");
        File.WriteAllText(skippedEndRndPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#SETRANDOM 2",
            "#IF 1",
            "#RANDOM 2",
            "#ENDRANDOM",
            "#ENDIF",
            "#IF 2",
            "#00113:0100",
            "#ENDIF",
            "#ENDRANDOM"));
        var skippedEndRndChart = BmsConverter.Parse(skippedEndRndPath);
        if (skippedEndRndChart.Objects.Count != 1 || skippedEndRndChart.Objects[0].Channel != "13")
        {
            Console.WriteLine($"   [FAIL BmsSkippedEndRandomPop] count={skippedEndRndChart.Objects.Count} channels={string.Join(",", skippedEndRndChart.Objects.Select(o => o.Channel))}");
            failed++;
        }

        var activeUnclosedRndPath = Path.Combine(tmp, "active_unclosed_random.bms");
        File.WriteAllText(activeUnclosedRndPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#SETRANDOM 2",
            "#IF 2",
            "#SETRANDOM 3",
            "#IF 3",
            "#00114:0100",
            "#ENDIF",
            "#ENDIF",
            "#IF 2",
            "#00115:0100",
            "#ENDIF",
            "#ENDRANDOM"));
        var activeUnclosedRnd = BmsConverter.Parse(activeUnclosedRndPath);
        var activeCh = string.Join(",", activeUnclosedRnd.Objects.Select(o => o.Channel).OrderBy(c => c));
        if (activeCh != "14,15")
        {
            Console.WriteLine($"   [FAIL BmsActiveUnclosedRandom] channels={activeCh} (기대 14,15)");
            failed++;
        }

        var bomSpacePath = Path.Combine(tmp, "bom_space.bms");
        File.WriteAllBytes(bomSpacePath, new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("   #TITLE BOM   Song\n#BPM 120\n#WAV01 ShortNote.wav\n   #00111:0100\n")).ToArray());
        var bomSpaceChart = BmsConverter.Parse(bomSpacePath);
        if (bomSpaceChart.Title != "BOM Song" || bomSpaceChart.Objects.Count != 1)
        {
            Console.WriteLine($"   [FAIL BmsBomSpace] title='{bomSpaceChart.Title}' obj={bomSpaceChart.Objects.Count}");
            failed++;
        }

        double infPos = BmsConverter.PositionAfterSeconds(1, 2, double.PositiveInfinity, null);
        double nanBpmPos = BmsConverter.PositionAfterSeconds(1, 2, double.NaN, null);
        double hugeBpmPos = BmsConverter.PositionAfterSeconds(1, 2, 120, new JsonObject { ["1"] = 1e300 });
        if (Math.Abs(infPos - 2) > 1e-9 || Math.Abs(nanBpmPos - 2) > 1e-9 || !double.IsFinite(hugeBpmPos))
        {
            Console.WriteLine($"   [FAIL BmsInfInitialBpm] inf={infPos} nan={nanBpmPos} huge={hugeBpmPos}");
            failed++;
        }

        // 비오디오 메타 채널(08/03/04/09)이 BGM 위치를 탈취하거나 유령 피치 노트를 만들지 않아야 하며, 3자리 WAV에서도 09 STOP이 파싱돼야 한다
        var nonAudioPath = Path.Combine(tmp, "non_audio_channels.bms");
        File.WriteAllText(nonAudioPath, string.Join('\n',
            "#BPM 120",
            "#WAV001 music.ogg",
            "#WAV002 PitchNote.wav",
            "#WAV003 ShortNote.wav",
            "#BPM01 180",
            "#BPM02 200",
            "#00008:0102",
            "#00003:02",
            "#00004:02",
            "#00109:01",
            "#00201:001000",
            "#00311:003000"));
        var nonAudioChart = BmsConverter.Parse(nonAudioPath);
        if (!nonAudioChart.Objects.Any(o => o.Channel == "09" && o.Value == "01"))
        {
            Console.WriteLine("   [FAIL BmsStop3Digit] 3자리 WAV 차트에서 2자리 09 STOP 채널 누락");
            failed++;
        }
        var nonAudioPpp = BmsConverter.Convert(nonAudioChart, "music.ogg", new[] { "11" }, null);
        var nonAudioNotes = nonAudioPpp["notes"]!.AsArray();
        var nonAudioBgmPos = BmsConverter.ReadDouble(nonAudioPpp["bgms"]![0]!["position"], -1);
        int ghostPitches = nonAudioNotes.Count(n => n!["key"]?.GetValue<int>() == BmsConverter.PitchKey);
        if (Math.Abs(nonAudioBgmPos - 3) > 1e-9 || ghostPitches != 0 || nonAudioNotes.Count != 1)
        {
            Console.WriteLine($"   [FAIL BmsNonAudioIsolation] bgmPos={nonAudioBgmPos} (기대 3), ghostPitches={ghostPitches} (기대 0), notes={nonAudioNotes.Count} (기대 1)");
            failed++;
        }

        // 48차: 2P 채널에만 노트가 있으면 2P 순서로 레인을 잡는다 / PLAYLEVEL "12+"·"Lv.7"은 첫 숫자 덩어리
        var p2Path = Path.Combine(tmp, "p2_only.bms");
        File.WriteAllText(p2Path, string.Join('\n', "#BPM 120", "#WAV01 ShortNote.wav", "#00121:01", "#00122:01", "#00223:0101"));
        var p2Notes = BmsConverter.Convert(BmsConverter.Parse(p2Path), null, null, null)["notes"]!.AsArray();
        if (p2Notes.Count != 4)
        {
            Console.WriteLine($"   [FAIL Bms2PFallback] notes={p2Notes.Count} (기대 4)");
            failed++;
        }
        foreach (var (text, expect) in new[] { ("12+", 12), ("Lv.7", 7), ("★5", 5), ("7.6", 8), ("-3", 0), ("abc", 0), ("150", 99) })
        {
            int got = BmsConverter.TryPlayLevel(text, out var lv) ? lv : 0;
            if (got != expect)
            {
                Console.WriteLine($"   [FAIL BmsPlayLevel] '{text}' → {got} (기대 {expect})");
                failed++;
            }
        }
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
        // 57차: config.txt 줄 끝 주석 (52차 규칙 + 전각 공백 앞 주석), 색 값 #RRGGBB 보존
        foreach (var (raw, want) in new[] { ("1 # 켜기", "1 "), ("1\u3000# 켜기", "1\u3000"), ("1\t// on", "1\t"), ("#26BFD9D9", "#26BFD9D9"), ("a#b", "a#b"), ("http://x", "http://x"), ("", "") })
            if (TextSanitizer.StripInlineComment(raw) != want) Fail($"StripInlineComment('{raw}') = '{TextSanitizer.StripInlineComment(raw)}' (기대 '{want}')");
        if (TextSanitizer.NormalizeKey("Auto Play") != "autoplay" || TextSanitizer.NormalizeKey("OfflineMode\u3000") != "offlinemode") Fail("설정 키 정규화 실패");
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
        return failed;
    }
}
