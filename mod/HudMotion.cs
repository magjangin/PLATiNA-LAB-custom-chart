using System.Diagnostics;

namespace PLATiNALAB.Mod
{
    /// <summary>
    /// 판정바·키뷰어의 짧은 반응 계산. Unity를 쓰지 않는 순수 계산이라 단위 시험이 그대로 돌린다.
    /// 같은 내용의 파일이 GRC2·sxtg2·STARTRAIL·PLATiNA·PIU 레포에 있다(이름 공간만 다름). 한 곳만 고치지 말 것.
    /// 원칙: 누른 순간과 판정이 난 순간은 첫 프레임부터 100%로 보인다. 부드럽게 하는 것은 사라지는 쪽뿐이고,
    /// 판정 틱의 위치(오차 ms)는 자료이므로 절대 움직이지 않는다.
    /// </summary>
    internal static class HudMotion
    {
        /// <summary>새 판정 틱·글자가 흰빛에서 제 색으로 돌아오는 시간(초).</summary>
        internal const float PopSeconds = 0.12f;

        /// <summary>새 판정 틱이 막대 밖으로 더 나오는 길이(px, 한쪽). PopSeconds 동안 0으로 줄어든다.</summary>
        internal const float PopLength = 4f;

        /// <summary>흰빛을 섞는 최대 비율. 1이면 등급 색이 한순간 안 보인다.</summary>
        internal const float PopWhite = 0.75f;

        /// <summary>키를 뗀 뒤 남은 빛이 빠지는 시간(초). 16분 연타(200 BPM = 75ms)의 뗀 사이보다 길어도 구분되도록 뗀 순간 바로 어두워진다.</summary>
        internal const float ReleaseSeconds = 0.12f;

        /// <summary>키 밝기 단계. 단계가 바뀔 때만 색을 다시 칠하면 되도록 잘게 나누지 않는다(IL2CPP 호출 절약).</summary>
        internal const int KeySteps = 8;

        /// <summary>키를 뗀 순간의 단계.</summary>
        internal const int ReleaseStep = 5;

        /// <summary>앱 시작 기준이 아닌 단조 시계(초). 관리 코드라 매 프레임 불러도 IL2CPP 호출이 없다.</summary>
        internal static double Now()
        {
            return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        }

        /// <summary>판정이 난 뒤 age초의 강조 정도(1 → 0). 음수·NaN·시간이 지난 값은 0.</summary>
        internal static float Pop(float age)
        {
            if (!(age >= 0f) || age >= PopSeconds)
                return 0f;
            float rest = 1f - age / PopSeconds;
            return rest * rest;
        }

        /// <summary>색 성분 하나를 흰색 쪽으로 pop만큼 옮긴다.</summary>
        internal static float Whiten(float component, float pop)
        {
            return component + (1f - component) * pop * PopWhite;
        }

        /// <summary>키 색 성분: 단계 0이면 평소 색, KeySteps면 눌린 색.</summary>
        internal static float KeyMix(float normal, float pressed, int step)
        {
            if (step <= 0)
                return normal;
            return step >= KeySteps ? pressed : normal + (pressed - normal) * step / KeySteps;
        }

        /// <summary>키를 뗀 뒤 age초의 단계(ReleaseStep → 0).</summary>
        internal static int StepAfterRelease(double age)
        {
            if (!(age >= 0d) || age >= ReleaseSeconds)
                return 0;
            int step = ReleaseStep - (int)(age / ReleaseSeconds * ReleaseStep);
            return step < 0 ? 0 : step;
        }
    }

    /// <summary>키 한 칸의 밝기 단계. 누르는 동안 KeySteps, 떼면 잠깐 남았다가 0.</summary>
    internal struct KeyGlow
    {
        private bool _down;
        private bool _fading;
        private double _releasedAt;

        internal int Step(bool down, double now)
        {
            if (down)
            {
                _down = true;
                return HudMotion.KeySteps;
            }
            if (_down)
            {
                _down = false;
                _fading = true;
                _releasedAt = now;
            }
            if (!_fading)
                return 0;
            int step = HudMotion.StepAfterRelease(now - _releasedAt);
            if (step == 0)
                _fading = false;
            return step;
        }
    }
}
