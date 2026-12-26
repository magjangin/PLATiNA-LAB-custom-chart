using System.Globalization;
using System.Text.Json.Nodes;

namespace PLATiNALAB.Mod;

/// <summary>
/// 차트의 위치(마디)와 시간의 관계. 게임의 PatternParser.CalculateTimeSignatures·MeasureExpressionToMicro
/// (빌드 27621406 본문 확인, 2026-12-24)와 같은 규칙이다.
///   · 위치의 정수부는 마디 번호, 소수부는 "그 마디 길이"에 대한 비율.
///   · bars[마디] = 분자/분모는 적힌 그 마디에만 적용되고 다음 마디는 4/4로 돌아간다 (BMS의 #mmm02와 같은 뜻).
///   · bpms[위치]는 다음 변속까지 이어진다. 한 마디 = 분자/분모 × 240/BPM초.
///   · 정지(STOP) 칸은 게임에 없다 → <see cref="AddStop"/>이 아주 느린 BPM의 짧은 구간으로 바꾼다.
/// 게임 타입을 쓰지 않아 하네스에서 그대로 시험하고, 무인 점검이 게임이 실제로 계산한 노트 시각과 대조한다 (SmokeTest).
/// </summary>
internal static class ChartTiming
{
    private const double MinBpm = 1e-4, MaxBpm = 100000;
    private const double MinMeter = 1.0 / 1024, MaxMeter = 1024;
    private const double MaxStopSeconds = 86400; // 24시간 상한 (초장시간 정지로 인한 측정 위치 폭주 방지)

    private readonly record struct Segment(double Pos, double Bpm, double Length)
    {
        public double SecondsPerMeasure => 240.0 / Bpm * Length;
    }

    /// <summary>
    /// startPos(마디 위치)에서 seconds초 뒤의 위치. BPM 변속과 박자 변경을 구간별로 반영한다.
    /// 예전에는 초기 BPM 하나로만 계산해서, 뒤쪽에서 BPM이 빨라지는 곡은 endPosition이 모자라 곡이 중간에 끝났다.
    /// </summary>
    internal static double PositionAfterSeconds(double startPos, double seconds, double initialBpm, JsonObject bpms, JsonObject bars = null)
    {
        if (double.IsNaN(startPos) || double.IsInfinity(startPos)) startPos = 1;
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;

        var segments = Segments(initialBpm, bpms, bars);
        int i = 0;
        while (i + 1 < segments.Count && segments[i + 1].Pos <= startPos) i++; // 시작 위치에서 이미 적용 중인 구간
        double pos = startPos, remaining = seconds;
        while (i + 1 < segments.Count)
        {
            double segmentSeconds = (segments[i + 1].Pos - pos) * segments[i].SecondsPerMeasure;
            if (segmentSeconds >= remaining) break;
            remaining -= segmentSeconds;
            pos = segments[++i].Pos;
        }
        double result = pos + remaining / segments[i].SecondsPerMeasure;
        return double.IsFinite(result) ? result : startPos;
    }

    /// <summary>두 위치(마디) 사이의 시간(초). PositionAfterSeconds의 반대 방향이며 같은 규칙을 쓴다.</summary>
    internal static double SecondsBetween(double from, double to, double initialBpm, JsonObject bpms, JsonObject bars = null)
    {
        if (!double.IsFinite(from) || !double.IsFinite(to) || to <= from) return 0;
        if (from < 0) from = 0;
        var segments = Segments(initialBpm, bpms, bars);
        double seconds = 0;
        for (int i = 0; i < segments.Count; i++)
        {
            double start = i == 0 ? from : Math.Max(from, segments[i].Pos);
            double stop = i + 1 < segments.Count ? Math.Min(to, segments[i + 1].Pos) : to;
            if (stop > start) seconds += (stop - start) * segments[i].SecondsPerMeasure;
        }
        return seconds;
    }

    /// <summary>BPM이나 마디 길이가 바뀌는 곳에서 끊은 구간 목록 (위치순, 첫 구간은 위치 0부터).</summary>
    private static List<Segment> Segments(double initialBpm, JsonObject bpms, JsonObject bars)
    {
        var first = new Segment(0, double.IsFinite(initialBpm) && initialBpm >= 0.1 && initialBpm <= MaxBpm ? initialBpm : 120, 1);
        var result = new List<Segment> { first };
        if ((bpms == null || bpms.Count == 0) && (bars == null || bars.Count == 0)) return result;

        // 값 0 = 그대로 둠. 같은 위치에서는 "4/4로 돌아감" → 나머지(적힌 순서) 순으로 적용한다.
        var marks = new List<(double pos, int order, double bpm, double length)>();
        if (bpms != null)
            foreach (var kv in bpms)
            {
                // 값의 내부 형식(int/double/JsonElement)과 무관하게 읽는다 (ReadDouble 설명 참고)
                double b = BmsConverter.ReadDouble(kv.Value, 0);
                if (BmsConverter.TryDouble(kv.Key, out var p) && p >= 0 && b is >= MinBpm and <= MaxBpm) marks.Add((p, marks.Count + 1, b, 0));
            }
        if (bars != null)
            foreach (var kv in bars)
                if (TryReadBar(kv.Key, kv.Value, out int measure, out double length))
                {
                    marks.Add((measure, marks.Count + 1, 0, length));
                    marks.Add((measure + 1.0, 0, 0, 1));
                }
        marks.Sort(static (a, b) => a.pos != b.pos ? a.pos.CompareTo(b.pos) : a.order.CompareTo(b.order));
        foreach (var mark in marks)
        {
            var last = result[^1];
            var next = new Segment(mark.pos, mark.bpm > 0 ? mark.bpm : last.Bpm, mark.length > 0 ? mark.length : last.Length);
            if (mark.pos <= last.Pos) result[^1] = next with { Pos = last.Pos };
            else result.Add(next);
        }
        return result;
    }

    private static bool TryReadBar(string key, JsonNode value, out int measure, out double length)
    {
        length = 0;
        if (!int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out measure) || measure < 0 || value is not JsonObject bar) return false;
        double numerator = BmsConverter.ReadDouble(bar["numerator"], 0), denominator = BmsConverter.ReadDouble(bar["denominator"], 0);
        if (numerator < 1 || denominator < 1) return false;
        length = numerator / denominator;
        return double.IsFinite(length) && length >= MinMeter && length <= MaxMeter;
    }

    // 흔한 박자부터 본다. 게임은 1/분모 박 하나를 마이크로초 정수로 잘라 쓰므로(240,000,000 ÷ (분모 × BPM)) 분모가 커질수록 오차도 커진다.
    private static readonly int[] CommonDenominators = { 4, 8, 16, 32, 64, 3, 6, 12, 24, 48, 96, 192 };
    private const int MaxDenominator = 1024;

    /// <summary>BMS 마디 길이(4/4 = 1)를 게임의 bars 값으로. 게임이 실제로 쓸 마디 시간과 가장 가까운 분수를 고른다.</summary>
    internal static (int numerator, int denominator) MeterFraction(double ratio, double bpm)
    {
        if (!double.IsFinite(ratio) || ratio <= 0) return (4, 4);
        double whole = 240_000_000.0 / (double.IsFinite(bpm) && bpm > 0 ? bpm : 120); // 온음표(4박) 길이, 마이크로초
        var best = (numerator: 4, denominator: 4);
        double bestError = double.MaxValue;
        for (int i = 0; i < CommonDenominators.Length + MaxDenominator; i++)
        {
            int d = i < CommonDenominators.Length ? CommonDenominators[i] : i - CommonDenominators.Length + 1;
            int n = (int)Math.Clamp(Math.Round(ratio * d), 1, int.MaxValue / 2);
            double error = Math.Abs(n * Math.Floor(whole / d) - ratio * whole);
            if (error >= bestError) continue;
            best = (n, d);
            bestError = error;
            if (error <= 100) break; // 0.1ms 안쪽이면 충분하다
        }
        return best;
    }

    /// <summary>
    /// BMS STOP: 위치 at에서 seconds초 동안 멈췄다가 이어 간다. 게임 차트 형식에 정지 칸이 없으므로 at 바로 뒤에
    /// 아주 느린 BPM의 짧은 구간을 넣는다 — 노트 화면도 그동안 멈춰 보인다. at의 노트는 멈추기 전에 판정되고 뒤의 노트는 그만큼 늦어진다.
    /// 구간을 at보다 조금 뒤(lead)에서 시작하는 것은, 게임이 앞 구간들의 길이를 마이크로초로 잘라 더하므로
    /// at의 노트가 저속 구간 안쪽으로 밀리면 그 작은 오차가 수백 배로 커지기 때문이다.
    /// </summary>
    /// <param name="next">at 뒤에서 가장 가까운 노트·변속·마디 경계 (그 앞에서 구간이 끝나야 한다)</param>
    /// <returns>오차 없이 넣었으면 true. 정지가 너무 길거나 바로 뒤에 노트가 붙어 있으면 false (넣기는 한다).</returns>
    internal static bool AddStop(JsonObject bpms, double at, double next, double seconds, double bpm, double measureLength)
    {
        if (bpms == null || !double.IsFinite(at) || at < 0 || !double.IsFinite(next)
            || !double.IsFinite(seconds) || seconds <= 0 || seconds > MaxStopSeconds
            || !double.IsFinite(bpm) || bpm < MinBpm || bpm > MaxBpm
            || !double.IsFinite(measureLength) || measureLength <= 0)
            return false;
        double gap = Math.Max(next - at, 1e-6);
        double lead = Math.Min(1 / 2048.0, gap / 8);
        double slow = Math.Min(Math.Max(1 / 768.0, seconds / 1000), gap / 2);
        // 게임은 한 마디 길이를 32비트 정수 마이크로초로 센다(약 2147초). 그 안에 들도록 저속 구간의 최소 길이를 정한다.
        double shortest = seconds / 2000;
        bool exact = slow >= shortest;
        if (!exact) slow = shortest;
        double travel = slow * measureLength * 240.0 / bpm; // 구간을 원래 속도로 지나는 데 걸릴 시간
        double slowBpm = slow * measureLength * 240.0 / (seconds + travel);
        if (!double.IsFinite(slowBpm) || slowBpm < MinBpm || slowBpm > MaxBpm) return false;
        bpms[Key(at + lead)] = slowBpm;
        bpms[Key(at + lead + slow)] = bpm;
        return exact;
    }

    internal static string Key(double position) => position.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// 게임이 읽다가 멈추는 값을 지운다: 게임은 마디를 하나씩 세면서 bpms·bars를 순서대로 소비하므로 위치가 음수면 끝나지 않고,
    /// 분자·분모·BPM이 0 이하면 마디 길이가 0이라 마디선을 끝없이 만든다. 손으로 고친 JSON 차트용 (BMS 변환 결과에는 생기지 않는다).
    /// </summary>
    /// <returns>지운 항목 수</returns>
    internal static int RemoveUnusable(JsonObject root)
    {
        int removed = 0;
        if (root["bpms"] is JsonObject bpms)
            removed += Remove(bpms, static kv => BmsConverter.TryDouble(kv.Key, out var p) && p >= 0 && BmsConverter.ReadDouble(kv.Value, 0) is >= MinBpm and <= MaxBpm);
        if (root["bars"] is JsonObject bars)
            removed += Remove(bars, static kv => TryReadBar(kv.Key, kv.Value, out _, out _));
        return removed;

        static int Remove(JsonObject map, Func<KeyValuePair<string, JsonNode>, bool> usable)
        {
            var bad = new List<string>();
            foreach (var kv in map) if (!usable(kv)) bad.Add(kv.Key);
            foreach (var key in bad) map.Remove(key);
            return bad.Count;
        }
    }
}
