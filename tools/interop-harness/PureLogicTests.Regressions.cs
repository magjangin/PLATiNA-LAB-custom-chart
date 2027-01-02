using System.Text;
using System.Text.Json.Nodes;
using PLATiNALAB.Mod;

internal static partial class PureLogicTests
{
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
}
