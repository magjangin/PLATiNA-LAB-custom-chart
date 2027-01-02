using System.Text.Json.Nodes;

namespace PLATiNALAB.Mod;

/// <summary>차트 구간 하나 (이름, 시작·끝 초).</summary>
internal sealed class ChartSection
{
    public string Name;
    public double Start;
    public double End;
}

/// <summary>
/// 커스텀 차트의 구간(sections)을 공식 곡과 같은 개수로 맞추는 계산 (게임 타입을 쓰지 않아 하네스에서 그대로 시험한다).
/// 결과 화면은 구간 패널 수만큼 구간이 있다고 보고 읽으므로 모자라면 예외로 멈춘다 (빌드 27621406 실측: 검은 화면).
/// 구간은 연출·구간별 집계에만 쓰이고 판정·박자에는 영향이 없다.
/// </summary>
internal static class SectionLayout
{
    /// <summary>공식 곡의 구간 수를 아직 모를 때 쓰는 값 (2026-12-23 실측 5개). 실제 값은 CustomSections가 기반 패턴에서 읽는다.</summary>
    public const int DefaultCount = 5;
    public const string DefaultName = "NOTES";

    /// <summary>root["sections"]를 count개 이상으로 만들고(가장 긴 구간부터 반으로 나눔), 초 단위 구간 목록을 돌려준다. endPosition이 정해진 뒤에 부른다.</summary>
    public static List<ChartSection> Normalize(JsonObject root, int count)
    {
        double end = BmsConverter.ReadDouble(root["endPosition"], 0);
        if (!double.IsFinite(end) || end <= 0) return null;

        var marks = new List<(double Pos, string Name)>();
        if (root["sections"] is JsonArray array)
            foreach (var node in array)
            {
                if (node is not JsonObject entry) continue;
                double pos = Math.Max(BmsConverter.ReadDouble(entry["startPosition"], double.NaN), 0);
                if (!double.IsFinite(pos) || pos >= end) continue;
                string name = entry["name"] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : DefaultName;
                marks.Add((pos, name));
            }
        marks.Sort(static (a, b) => a.Pos.CompareTo(b.Pos));
        for (int i = marks.Count - 1; i > 0; i--)
            if (marks[i].Pos <= marks[i - 1].Pos) marks.RemoveAt(i);
        if (marks.Count == 0) marks.Add((0, DefaultName));

        bool changed = false;
        while (marks.Count < count)
        {
            int longest = 0;
            double length = -1;
            for (int i = 0; i < marks.Count; i++)
            {
                double l = (i + 1 < marks.Count ? marks[i + 1].Pos : end) - marks[i].Pos;
                if (l > length + 1e-9) { length = l; longest = i; }
            }
            if (!(length > 0)) break;
            double startPos = marks[longest].Pos;
            double nextPos = longest + 1 < marks.Count ? marks[longest + 1].Pos : end;
            double middle = startPos + length / 2;
            double bar = Math.Round(middle); // 되도록 마디 경계에서 나눈다
            if (bar > startPos && bar < nextPos) middle = bar;
            // 부동소수점 정밀도 한계로 더 쪼갤 수 없으면 무한 루프를 막고 멈춘다
            if (!(middle > startPos && middle < nextPos)) break;
            marks.Insert(longest + 1, (middle, marks[longest].Name));
            changed = true;
        }
        if (changed)
        {
            var rebuilt = new JsonArray();
            foreach (var mark in marks) rebuilt.Add(new JsonObject { ["name"] = mark.Name, ["startPosition"] = mark.Pos });
            root["sections"] = rebuilt;
        }

        double bpm = BmsConverter.ReadDouble(root["initialBpm"], 120);
        var bpms = root["bpms"] as JsonObject;
        var bars = root["bars"] as JsonObject;
        var result = new List<ChartSection>(marks.Count);
        for (int i = 0; i < marks.Count; i++)
        {
            double start = i == 0 ? ChartTiming.SecondsBetween(0, marks[0].Pos, bpm, bpms, bars) : result[i - 1].End;
            double stop = start + ChartTiming.SecondsBetween(marks[i].Pos, i + 1 < marks.Count ? marks[i + 1].Pos : end, bpm, bpms, bars);
            result.Add(new ChartSection { Name = marks[i].Name, Start = start, End = stop });
        }
        return result;
    }

    /// <summary>아직 플레이하지 않아 차트를 읽지 않은 곡: 같은 길이로 나눈 자리표시 구간 (화면에는 비율만 쓰인다).</summary>
    public static List<ChartSection> Equal(int count)
    {
        if (count <= 0) return new List<ChartSection>();
        var result = new List<ChartSection>(count);
        for (int i = 0; i < count; i++) result.Add(new ChartSection { Name = DefaultName, Start = i, End = i + 1 });
        return result;
    }
}
