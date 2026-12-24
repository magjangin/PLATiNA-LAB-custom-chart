using System.Globalization;

namespace PLATiNALAB.Mod;

/// <summary>무인 점검이 인게임에서 잰 값. 게임 타입을 쓰지 않아 하네스가 그대로 검증한다.</summary>
internal sealed class SmokeSample
{
    /// <summary>로그에 적는 이름 (예: "1회차", "다시 하기", "공식 곡").</summary>
    public string Name;
    public int NoteCount;
    /// <summary>약 1초 간격으로 읽은 곡 시계(밀리초). 음수면 못 읽음.</summary>
    public double ClockBeforeMs = -1, ClockAfterMs = -1;
    public bool MusicPlaying;
    /// <summary>곡 폴더에 영상이 있고 게임 설정에서 BGA가 켜져 있는가.</summary>
    public bool VideoExpected;
    public bool VideoUrlOk, VideoPlaying;
    public int PerfectHigh, Perfect, Great, Good, Miss;
    public int Judged => PerfectHigh + Perfect + Great + Good + Miss;
}

/// <summary>무인 점검의 합격·불합격 판정. 어느 단계가 깨졌는지 한 줄로 읽히게 이유를 모은다.</summary>
internal static class SmokeVerdict
{
    internal const double MinClockAdvanceMs = 500;

    internal static List<string> Problems(SmokeSample s)
    {
        var list = new List<string>();
        if (s == null)
        {
            list.Add("측정값 없음");
            return list;
        }
        if (s.NoteCount <= 0) list.Add("차트에 노트가 없음");
        if (!(s.ClockBeforeMs >= 0 && s.ClockAfterMs - s.ClockBeforeMs >= MinClockAdvanceMs)) list.Add("곡이 흐르지 않음");
        if (!s.MusicPlaying) list.Add("음악이 재생되지 않음");
        if (s.VideoExpected && !s.VideoUrlOk) list.Add("BGA가 곡 폴더 영상이 아님");
        else if (s.VideoExpected && !s.VideoPlaying) list.Add("BGA가 멈춰 있음");
        if (s.NoteCount > 0 && s.Judged == 0) list.Add("판정이 한 번도 나지 않음");
        // 오토 플레이는 노트 시각을 그대로 넘기므로 오차가 0이다. GOOD·MISS가 나오면 차트 시각이나 입력 경로가 어긋난 것이다
        if (s.Good + s.Miss > 0) list.Add($"오토 플레이인데 GOOD/MISS {s.Good + s.Miss}개");
        return list;
    }

    internal static string Describe(SmokeSample s)
    {
        if (s == null) return "측정값 없음";
        string video = !s.VideoExpected ? "없음" : s.VideoUrlOk && s.VideoPlaying ? "재생 중" : "이상";
        return string.Format(CultureInfo.InvariantCulture,
            "{0}: 노트 {1}개 · 곡 {2:0.0}→{3:0.0}초 · 음악 {4} · BGA {5} · 판정 PH{6}/P{7}/GR{8}/GD{9}/M{10}",
            s.Name, s.NoteCount, s.ClockBeforeMs / 1000, s.ClockAfterMs / 1000, s.MusicPlaying ? "재생 중" : "멈춤", video,
            s.PerfectHigh, s.Perfect, s.Great, s.Good, s.Miss);
    }
}
