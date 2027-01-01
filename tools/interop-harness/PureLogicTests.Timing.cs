using System.Globalization;
using System.Text.Json.Nodes;
using PLATiNALAB.Mod;

internal static partial class PureLogicTests
{
    /// <summary>
    /// 게임 PatternParser의 CalculateTimeSignatures·MeasureExpressionToMicro 본문(빌드 27621406)을 그대로 옮긴 시계.
    /// 정수로 잘라 더하는 자리까지 같아야 변환 결과가 게임에서 몇 ms나 어긋날지 알 수 있다.
    /// </summary>
    private sealed class GameClock
    {
        private readonly List<(int timing, double bpm, int top, int bottom, double offset)> _signatures = new();

        private static int OneBeat(double bpm, int bottom) => checked((int)(240000000.0 / (bottom * bpm)));

        public GameClock(JsonObject chart)
        {
            double bpm = BmsConverter.ReadDouble(chart["initialBpm"], 0);
            var bpms = chart["bpms"]!.AsObject().Select(kv => (key: double.Parse(kv.Key, CultureInfo.InvariantCulture), value: BmsConverter.ReadDouble(kv.Value, 0))).OrderBy(x => x.key).ToArray();
            var bars = chart["bars"]!.AsObject().Select(kv => (key: int.Parse(kv.Key, CultureInfo.InvariantCulture), top: (int)BmsConverter.ReadDouble(kv.Value!["numerator"], 0), bottom: (int)BmsConverter.ReadDouble(kv.Value["denominator"], 0))).OrderBy(x => x.key).ToArray();
            int measure = 0, timing = 0, top = 4, bottom = 4, b = 0, r = 0;
            while (b < bpms.Length || r < bars.Length)
            {
                double previous = 0;
                bool hasBar = r < bars.Length && bars[r].key == measure;
                if (measure == 0)
                {
                    if (hasBar) { (top, bottom) = (bars[r].top, bars[r].bottom); r++; }
                    _signatures.Add((0, bpm, top, bottom, 0));
                }
                else
                {
                    bool changed = false;
                    if (b < bpms.Length && bpms[b].key % 1.0 < 1e-4 && Math.Abs(measure - bpms[b].key) < 1e-4) { bpm = bpms[b++].value; changed = true; }
                    var (nextTop, nextBottom) = hasBar ? (bars[r].top, bars[r].bottom) : (4, 4);
                    if (hasBar) r++;
                    if (changed || top != nextTop || bottom != nextBottom)
                    {
                        (top, bottom) = (nextTop, nextBottom);
                        _signatures.Add((timing, bpm, top, bottom, 0));
                    }
                }
                while (b < bpms.Length && (int)Math.Floor(bpms[b].key) == measure)
                {
                    double beat = bpms[b].key % 1.0 * top;
                    timing = checked(timing + (int)((beat - previous) * OneBeat(bpm, bottom)));
                    bpm = bpms[b++].value;
                    _signatures.Add((timing, bpm, top, bottom, beat));
                    previous = beat;
                }
                timing = checked(timing + (previous != 0 ? (int)((top - previous) * OneBeat(bpm, bottom)) : OneBeat(bpm, bottom) * top));
                measure++;
            }
            if (_signatures.Count == 0) _signatures.Add((0, bpm, 4, 4, 0));
            else if (top != 4 || bottom != 4) _signatures.Add((timing, bpm, 4, 4, 0));
        }

        public int Micro(double position)
        {
            double passed = 0;
            int i = 0;
            for (; i + 1 < _signatures.Count; i++)
            {
                double measures = (_signatures[i + 1].timing - _signatures[i].timing) / (double)MeasureMicro(i);
                if (passed + measures > position) break;
                passed += measures;
            }
            return (int)(MeasureMicro(i) * (position - passed) + _signatures[i].timing);
        }

        private int MeasureMicro(int i) => checked(OneBeat(_signatures[i].bpm, _signatures[i].bottom) * _signatures[i].top);
    }

    private static int TestChartTiming()
    {
        int failed = 0;
        void Fail(string text) { Console.WriteLine($"   [FAIL ChartTiming] {text}"); failed++; }

        // 무인 점검이 게임에 넣어 보는 차트를 옮겨 적은 게임 시계로도 확인한다 (노트 시작·틱·끝)
        var probe = TimingProbe.Chart();
        var clock = new GameClock(probe);
        var times = new List<double>();
        foreach (var note in probe["notes"]!.AsArray())
        {
            times.Add(clock.Micro(BmsConverter.ReadDouble(note!["startPosition"], -1)) / 1000.0);
            if (note["ticks"] is JsonArray ticks) foreach (var tick in ticks) times.Add(clock.Micro(BmsConverter.ReadDouble(tick, -1)) / 1000.0);
            if (note["endPosition"] is { } end) times.Add(clock.Micro(BmsConverter.ReadDouble(end, -1)) / 1000.0);
        }
        if (TimingProbe.Compare(times) is { } problem) Fail($"시험 차트: {problem}");
        if (TimingProbe.Compare(new List<double>()) == null) Fail("시험 차트: 빈 목록이 통과함");
        times[^1] += 5;
        if (TimingProbe.Compare(times) == null) Fail("시험 차트: 5ms 어긋난 노트가 통과함");

        foreach (var (ratio, numerator, denominator) in new[] { (0.75, 3, 4), (0.5, 2, 4), (1.25, 5, 4), (0.875, 7, 8), (2.0, 8, 4), (0.03125, 1, 32), (0.6666667, 2, 3), (1.0 / 192, 1, 192) })
            if (ChartTiming.MeterFraction(ratio, 150) != (numerator, denominator))
                Fail($"마디 길이 {ratio} → {ChartTiming.MeterFraction(ratio, 150)} (기대 {numerator}/{denominator})");

        // 게임이 읽다가 멈추는 값(음수 위치, 0 이하 BPM·박자) 제거
        var broken = JsonNode.Parse("""{"bpms":{"-1":120,"2":0,"3":-5,"x":100,"4":150},"bars":{"-2":{"numerator":3,"denominator":4},"1":{"numerator":0,"denominator":4},"2":{"numerator":3},"3":{"numerator":3,"denominator":4}}}""")!.AsObject();
        int removed = ChartTiming.RemoveUnusable(broken);
        if (removed != 7 || broken["bpms"]!.AsObject().Count != 1 || broken["bars"]!.AsObject().Count != 1) Fail($"못 쓰는 값 제거 {removed}개: {broken.ToJsonString()}");
        if (ChartTiming.RemoveUnusable(new JsonObject()) != 0) Fail("bpms·bars 없는 차트에서 제거가 일어남");

        // 무작위 BMS: 정확한 시각(변속 → 노트 → 정지 순서) 대 게임 시계, 그리고 ChartTiming 자신의 계산
        // 차트는 늘 같은 순서로 만들고(같은 씨앗 = 같은 400개), 서로 기대지 않는 시각 대조만 나란히 한다.
        var random = new Random(20261224);
        var rounds = new List<(List<string> Lines, List<double> Expected, JsonObject Chart)>();
        for (int round = 0; round < 400; round++)
        {
            var (lines, expected) = RandomBms(random);
            rounds.Add((lines, expected, BmsConverter.Convert(BmsConverter.ParseLines(lines, "random.bms"), null, new[] { "11", "12", "13", "14" }, null)));
        }
        var results = new RoundResult[rounds.Count];
        Parallel.For(0, rounds.Count, round => results[round] = CompareClocks(rounds[round].Chart, rounds[round].Expected));

        double worstGame = 0, worstOwn = 0;
        for (int round = 0; round < results.Length; round++)
        {
            var r = results[round];
            if (r.NoteCount != rounds[round].Expected.Count) { Fail($"무작위 {round}: 노트 {r.NoteCount}개 (기대 {rounds[round].Expected.Count})"); break; }
            worstGame = Math.Max(worstGame, r.Game);
            worstOwn = Math.Max(worstOwn, r.Own);
            if (r.Game > 2 || r.Own > 2 || r.Back > 0.01)
            {
                Fail($"무작위 {round}: 게임 시계 {r.Game:0.000}ms, 모드 계산 {r.Own:0.000}ms, 되돌리기 {r.Back:0.000}ms 어긋남\n{string.Join('\n', rounds[round].Lines)}\n{rounds[round].Chart.ToJsonString()}");
                break;
            }
        }
        if (failed == 0) Console.WriteLine($"   무작위 BMS 400개: 게임 시계 최대 {worstGame:0.000}ms, 모드 계산 최대 {worstOwn:0.000}ms 차이");
        return failed;
    }

    /// <summary>한 차트에서 정답 시각과 가장 크게 어긋난 값(ms).</summary>
    private readonly record struct RoundResult(int NoteCount, double Game, double Own, double Back);

    private static RoundResult CompareClocks(JsonObject chart, List<double> expected)
    {
        var starts = chart["notes"]!.AsArray().Select(n => BmsConverter.ReadDouble(n!["startPosition"], -1)).OrderBy(x => x).ToArray();
        if (starts.Length != expected.Count) return new RoundResult(starts.Length, 0, 0, 0);
        double worstGame = 0, worstOwn = 0, worstBack = 0;
        var game = new GameClock(chart);
        double bpm = BmsConverter.ReadDouble(chart["initialBpm"], 0);
        var bpms = chart["bpms"]!.AsObject();
        var bars = chart["bars"]!.AsObject();
        int zero = game.Micro(1);
        for (int i = 0; i < starts.Length; i++)
        {
            worstGame = Math.Max(worstGame, Math.Abs((game.Micro(starts[i]) - zero) / 1000.0 - expected[i]));
            double own = ChartTiming.SecondsBetween(1, starts[i], bpm, bpms, bars);
            worstOwn = Math.Max(worstOwn, Math.Abs(own * 1000 - expected[i]));
            // 되돌린 위치의 시각이 같으면 된다 (정지 구간 안에서는 위치가 아니라 시각이 기준)
            double back = ChartTiming.SecondsBetween(1, ChartTiming.PositionAfterSeconds(1, own, bpm, bpms, bars), bpm, bpms, bars);
            worstBack = Math.Max(worstBack, Math.Abs(back - own) * 1000);
        }
        return new RoundResult(starts.Length, worstGame, worstOwn, worstBack);
    }

    /// <summary>변속·박자 변경·정지가 섞인 BMS와 노트의 정확한 시각(ms, 000마디 시작 = 0, 오름차순).</summary>
    private static (List<string> lines, List<double> expected) RandomBms(Random random)
    {
        double bpm = random.Next(60, 260);
        var lines = new List<string> { $"#BPM {bpm}", "#WAV01 ShortNote.wav" };
        double[] bpmTable = { 0, 97.5, 133.33, 180, 222.2, 300 };
        int[] stopTable = { 0, 6, 24, 48, 96, 192, 384 };
        double[] meters = { 0.25, 0.5, 0.75, 0.875, 1.25, 1.5, 2, 0.9375, 1.0 / 3, 0.6666667 };
        for (int i = 1; i < bpmTable.Length; i++) lines.Add(FormattableString.Invariant($"#BPM0{i} {bpmTable[i]}"));
        for (int i = 1; i < stopTable.Length; i++) lines.Add($"#STOP0{i} {stopTable[i]}");

        var expected = new List<double>();
        double time = 0;
        int[] grids = { 4, 8, 12, 16, 24, 32, 48, 192 };
        for (int measure = 0; measure < 40; measure++)
        {
            double length = 1;
            if (random.Next(4) == 0)
            {
                length = meters[random.Next(meters.Length)];
                lines.Add(FormattableString.Invariant($"#{measure:000}02:{length}"));
            }
            int grid = grids[random.Next(grids.Length)];
            var slots = new string[4][];
            for (int lane = 0; lane < 4; lane++) slots[lane] = Enumerable.Repeat("00", grid).ToArray();
            var hexBpm = Enumerable.Repeat("00", grid).ToArray();
            var refBpm = Enumerable.Repeat("00", grid).ToArray();
            var stop = Enumerable.Repeat("00", grid).ToArray();
            for (int slot = 0; slot < grid; slot++)
            {
                if (random.Next(grid) == 0)
                {
                    int hex = random.Next(60, 256);
                    hexBpm[slot] = hex.ToString("X2");
                    bpm = hex;
                }
                if (random.Next(grid) == 0)
                {
                    int id = random.Next(1, bpmTable.Length);
                    refBpm[slot] = $"0{id}";
                    bpm = bpmTable[id]; // 같은 자리면 08이 03보다 뒤
                }
                for (int lane = 0; lane < 4; lane++)
                    if (random.Next(6) == 0)
                    {
                        slots[lane][slot] = "01";
                        expected.Add(time * 1000);
                    }
                if (random.Next(grid * 2) == 0)
                {
                    int id = random.Next(1, stopTable.Length);
                    stop[slot] = $"0{id}";
                    time += stopTable[id] / 192.0 * 240 / bpm;
                }
                time += length / grid * 240 / bpm;
            }
            void Add(string channel, string[] data) { if (data.Any(x => x != "00")) lines.Add($"#{measure:000}{channel}:{string.Concat(data)}"); }
            Add("03", hexBpm);
            Add("08", refBpm);
            Add("09", stop);
            for (int lane = 0; lane < 4; lane++) Add($"1{lane + 1}", slots[lane]);
        }
        expected.Sort();
        return (lines, expected);
    }
}
