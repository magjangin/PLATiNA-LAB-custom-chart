using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using PLATiNALAB.Mod;

internal static partial class PureLogicTests
{
    private static int TestBmsConverterExtended(string tmp)
    {
        int failed = 0;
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
            "#WAVPAN 01 20",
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
        double stablePos = ChartTiming.PositionAfterSeconds(1, 3, 120, dupBpmPos);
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

        // #SWITCH도 맞는 CASE 하나만 (예전에는 모든 CASE의 노트가 겹쳐 들어갔다, v1.13.7)
        var switchPath = Path.Combine(tmp, "switch.bms");
        File.WriteAllText(switchPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#RANDOM 2",
            "#IF 1",
            "#00111:0100",
            "#ENDIF",
            "#IF 2",
            "#00112:0100",
            "#ENDIF",
            "#ENDRANDOM",
            "#SWITCH 2",
            "#CASE 2",
            "#00112:0100",
            "#SKIP",
            "#CASE 1",
            "#00113:0100",
            "#SKIP",
            "#DEF",
            "#00112:0100",
            "#ENDSW"));
        var switchCh = string.Join(",", BmsConverter.Parse(switchPath).Objects.Select(o => o.Channel).OrderBy(c => c));
        if (switchCh != "11,13")
        {
            Console.WriteLine($"   [FAIL BmsSwitch] channels={switchCh} (기대 11,13)");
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

        double infPos = ChartTiming.PositionAfterSeconds(1, 2, double.PositiveInfinity, null);
        double nanBpmPos = ChartTiming.PositionAfterSeconds(1, 2, double.NaN, null);
        double hugeBpmPos = ChartTiming.PositionAfterSeconds(1, 2, 120, new JsonObject { ["1"] = 1e300 });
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

        // 100차: 6의 배수 길이(예: "000001")의 3자리 #BPMxxx 채널 08도 앞 슬롯이 "000"일 때 3자리로 정확히 판별
        var bpm3LeadZeroPath = Path.Combine(tmp, "bpm3_lead_zero.bms");
        File.WriteAllText(bpm3LeadZeroPath, string.Join('\n',
            "#BPM 120",
            "#BPM001 180",
            "#WAV001 ShortNote.wav",
            "#00108:000001",
            "#00111:001000"));
        var bpm3LeadZeroPpp = BmsConverter.Convert(BmsConverter.Parse(bpm3LeadZeroPath), null, new[] { "11" }, null);
        var bpm3Map = bpm3LeadZeroPpp["bpms"]!.AsObject();
        if (bpm3Map.Count != 1 || Math.Abs(BmsConverter.ReadDouble(bpm3Map["2.5"], 0) - 180) > 1e-9)
        {
            Console.WriteLine($"   [FAIL Bms3DigitLeadZero] bpms={bpm3Map.ToJsonString()} (기대 2.5→180)");
            failed++;
        }

        // 3자리 #STOP001: 정의가 3자리면 채널 09도 3자리로 읽는다. 예전에는 2자리로 잘라 정지가 통째로 빠지고 뒤 노트가 음악보다 빨라졌다
        foreach (var (name, stopLines, objects) in new[]
        {
            ("3자리", new[] { "#STOP001 96", "#00109:001000" }, 1),
            ("3자리 앞자리 0", new[] { "#STOP001 96", "#00109:000001" }, 1),
            ("2자리", new[] { "#STOP01 96", "#00109:0100" }, 1),
            ("3자리 WAV + 2자리 STOP 6자", new[] { "#STOP01 96", "#00109:000100" }, 1),
        })
        {
            var stopPath = Path.Combine(tmp, "stop_width.bms");
            File.WriteAllText(stopPath, string.Join('\n', new[] { "#BPM 120", "#WAV001 ShortNote.wav" }.Concat(stopLines).Append("#00211:001")));
            var stops = BmsConverter.Parse(stopPath).Objects.Where(o => o.Channel == "09").ToList();
            string key = stopLines[0].Split(' ')[0]["#STOP".Length..];
            if (stops.Count != objects || stops.Any(o => o.Value != key))
            {
                Console.WriteLine($"   [FAIL BmsStopWidth:{name}] {string.Join(",", stops.Select(o => o.Value))} (기대 {key} {objects}개)");
                failed++;
            }
        }

        // 122차: #LNOBJ는 같은 채널의 바로 앞 노트만 늘린다 — 사이에 WAV 이름 홀드가 있으면 그 앞 단노트를 홀드 너머로 늘리지 않고 짝 없는 끝으로 센다
        var lnObjAfterHoldPath = Path.Combine(tmp, "lnobj_after_hold.bms");
        File.WriteAllText(lnObjAfterHoldPath, string.Join('\n',
            "#BPM 120",
            "#WAV01 ShortNote.wav",
            "#WAV02 HoldStart.wav",
            "#WAV03 HoldEnd.wav",
            "#LNOBJ ZZ",
            "#00111:01020300",
            "#00211:ZZ"));
        var lnObjAfterHoldNotes = BmsConverter.Convert(BmsConverter.Parse(lnObjAfterHoldPath), null, new[] { "11" }, null)["notes"]!.AsArray();
        var firstEnd = lnObjAfterHoldNotes.Count > 0 ? lnObjAfterHoldNotes[0]!["endPosition"] : null;
        if (lnObjAfterHoldNotes.Count != 2 || firstEnd != null)
        {
            Console.WriteLine($"   [FAIL BmsLnObjAfterHold] notes={lnObjAfterHoldNotes.Count} (기대 2), 첫 노트 end={firstEnd?.ToJsonString() ?? "null"} (기대 null)");
            failed++;
        }
        return failed;
    }
}
