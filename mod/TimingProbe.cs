using System.Globalization;
using System.Text.Json.Nodes;

namespace PLATiNALAB.Mod;

/// <summary>
/// 박자 계산 시험 차트: 변속(08)·박자 변경(02)·정지(09)·롱노트가 섞인 BMS와 그 노트들의 정확한 시각.
/// 하네스는 변환 결과를, 무인 점검은 게임의 PatternParser가 실제로 계산한 노트 시각을 이 값과 비교한다.
/// 게임 업데이트로 위치·박자의 뜻이 바뀌면 빌드와 훅은 멀쩡한데 노트만 어긋나므로, 그것을 바로 알아채기 위한 것이다.
/// </summary>
internal static class TimingProbe
{
    /// <summary>온음표 = 120BPM에서 2초, 240BPM에서 1초. 정지 96/192 = 온음표의 절반.</summary>
    private static readonly string[] Lines =
    {
        "#BPM 120", "#BPM01 240", "#STOP01 96",
        "#WAV01 ShortNote.wav", "#WAV02 LongNote 홀드 시작.wav", "#WAV03 LongNote 홀드 끝.wav",
        "#00011:01",                          // 0초
        "#00102:0.75", "#00111:010001",       // 3/4 마디: 2.0초, 3.0초
        "#00208:0001", "#00211:00000101",     // 마디 가운데에서 240BPM: 4.5초, 4.75초
        "#00309:0001", "#00311:00000101",     // 가운데에서 0.5초 정지: 5.5초(멈추기 전), 6.25초
        "#00402:0.5", "#00411:0101",          // 2/4 마디: 6.5초, 6.75초
        "#00511:01",                          // 7.0초
        "#00412:02", "#00512:0003",           // 박자가 바뀌는 곳을 지나는 롱노트: 6.5초 ~ 7.5초
    };

    /// <summary>첫 노트를 0으로 본 노트 시각(밀리초, 오름차순). 롱노트는 시작, 1/16마디(62.5ms) 간격의 틱 16개, 끝.</summary>
    internal static List<double> ExpectedMs()
    {
        var list = new List<double> { 0, 2000, 3000, 4500, 4750, 5500, 6250, 6500, 6750, 7000, 6500, 7500 };
        for (int i = 0; i < 16; i++) list.Add(6500 + i * 62.5);
        list.Sort();
        return list;
    }

    internal static JsonObject Chart() =>
        BmsConverter.Convert(BmsConverter.ParseLines(Lines, "TimingProbe.bms"), null, new[] { "11", "12" }, null);

    /// <summary>잰 노트 시각이 기대와 다르면 이유 한 줄, 같으면 null. 게임이 마이크로초로 잘라 계산하므로 1ms까지는 같은 것으로 본다.</summary>
    internal static string Compare(List<double> actualMs)
    {
        var expected = ExpectedMs();
        if (actualMs == null || actualMs.Count != expected.Count) return $"노트 시각이 {actualMs?.Count ?? 0}개 (기대 {expected.Count}개)";
        var sorted = new List<double>(actualMs);
        sorted.Sort();
        double first = sorted[0];
        for (int i = 0; i < expected.Count; i++)
            if (Math.Abs(sorted[i] - first - expected[i]) > 1)
                return string.Format(CultureInfo.InvariantCulture, "{0}번째 노트가 {1:0.0}ms (기대 {2:0.0}ms)", i + 1, sorted[i] - first, expected[i]);
        return null;
    }
}
