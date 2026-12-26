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

        /// <summary>누른 첫 순간의 키 밝기 단계. 홀드 유지 단계(KeySteps)보다 한 단계 더 선명하게 뜬다.</summary>
        internal const int TapSteps = 10;

        /// <summary>누른 첫 순간의 하이라이트가 홀드 단계(KeySteps)로 가라앉는 시간(초).</summary>
        internal const float TapSeconds = 0.05f;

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

        /// <summary>키 색 성분: 단계 0이면 평소 색, KeySteps면 눌린 색, TapSteps면 눌린 색에 흰빛 강조.</summary>
        internal static float KeyMix(float normal, float pressed, int step)
        {
            if (step <= 0)
                return normal;
            if (step <= KeySteps)
                return normal + (pressed - normal) * step / KeySteps;
            int tap = step > TapSteps ? TapSteps : step;
            float accent = (tap - KeySteps) / (float)(TapSteps - KeySteps) * 0.35f;
            return pressed + (1f - pressed) * accent;
        }

        /// <summary>키를 누른 뒤 heldAge초의 단계(TapSteps → KeySteps). 음수·NaN·시간이 지난 값은 KeySteps.</summary>
        internal static int StepWhileHeld(double heldAge)
        {
            if (!(heldAge >= 0d) || heldAge >= TapSeconds)
                return KeySteps;
            int step = KeySteps + (int)((1d - heldAge / TapSeconds) * (TapSteps - KeySteps));
            return step > TapSteps ? TapSteps : (step < KeySteps ? KeySteps : step);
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

    /// <summary>
    /// 최근 판정이 빠른 쪽인지 늦은 쪽인지(오차 평균)를 따라가는 표시. 평균은 요약값이라 부드럽게 움직여도 되지만 판정 틱은 그대로 둔다.
    /// 판정이 끊기면 잠시 뒤 서서히 사라지고, 다시 나타날 때는 새 평균 자리에서 시작한다.
    /// </summary>
    internal struct OffsetTrend
    {
        /// <summary>판정이 이보다 적으면 평균이 출렁여서 보여 주지 않는다.</summary>
        internal const int MinHits = 4;

        /// <summary>새 판정이 평균에서 차지하는 비중(대략 최근 16개를 본다).</summary>
        internal const float Weight = 0.12f;

        /// <summary>평균까지의 거리를 63% 따라가는 시간(초). 프레임 수와 관계없이 같은 빠르기다.</summary>
        internal const float FollowSeconds = 0.1f;

        /// <summary>마지막 판정 뒤 그대로 보이는 시간과, 그 뒤 사라지는 데 걸리는 시간(초).</summary>
        internal const float HoldSeconds = 1.5f, FadeSeconds = 0.4f;

        /// <summary>표시의 길이와 두께, 막대와의 간격, 밝은 배경에서도 보이게 두르는 어두운 테두리(px).</summary>
        internal const float MarkLength = 7f, MarkWidth = 4f, MarkGap = 4f, MarkEdge = 1f;

        private int _hits;
        private bool _visible;
        private float _mean;
        private float _mad;
        private float _shown;
        private double _lastHitAt;
        private double _lastStepAt;

        /// <summary>최근 판정 오차의 흔들림이 적을수록 1에 가깝다(0..1). MinHits 미만이면 0.</summary>
        internal float Tightness => _hits < MinHits ? 0f : System.Math.Max(0f, 1f - _mad / 25f);

        internal void Add(float offsetMs, double now)
        {
            if (float.IsNaN(offsetMs) || float.IsInfinity(offsetMs))
                return;
            if (_hits < 1000)
                _hits++;
            float share = 1f / _hits;
            _mean += (offsetMs - _mean) * (share > Weight ? share : Weight);
            float dev = System.Math.Abs(offsetMs - _mean);
            _mad += (dev - _mad) * (share > Weight ? share : Weight);
            _lastHitAt = now;
        }

        /// <summary>이번 프레임의 위치(ms)와 진하기(1 → 0). 0이면 그리지 않는다.</summary>
        internal float Step(double now, out float offsetMs)
        {
            offsetMs = _shown;
            double idle = now - _lastHitAt;
            if (_hits < MinHits || idle >= HoldSeconds + FadeSeconds)
            {
                _visible = false;
                return 0f;
            }
            double elapsed = now - _lastStepAt;
            if (!_visible)
                _shown = _mean;
            else if (elapsed > 0d)
                _shown += (_mean - _shown) * (float)(1d - System.Math.Exp(-elapsed / FollowSeconds));
            _visible = true;
            _lastStepAt = now;
            offsetMs = _shown;
            return idle <= HoldSeconds ? 1f : (float)(1d - (idle - HoldSeconds) / FadeSeconds);
        }

        internal void Reset()
        {
            _hits = 0;
            _visible = false;
            _mean = 0f;
            _mad = 0f;
            _shown = 0f;
            _lastHitAt = 0d;
            _lastStepAt = 0d;
        }
    }

    /// <summary>
    /// 정확한 판정이 이어질수록 0ms 기준선 둘레가 은은하게 밝아지는 빛. 기준선과 틱은 그대로 두고 그 뒤에만 깐다.
    /// 빗나간 판정이 나면 바로 줄어들고, 판정이 끊기면 잠시 뒤 서서히 사라진다. 번쩍이지 않는다(노트를 읽는 데 방해가 되므로).
    /// </summary>
    internal struct SteadyGlow
    {
        /// <summary>정확한 판정 하나가 밝기에 더하는 양. 24개가 이어지면 가장 밝다.</summary>
        internal const float Gain = 1f / 24f;

        /// <summary>빗나간 판정 하나 뒤에 남는 밝기의 비율.</summary>
        internal const float Keep = 0.35f;

        /// <summary>이 밝기까지는 보이지 않는다. 두세 개 맞은 것만으로 켜지지 않게 한다.</summary>
        internal const float Threshold = 0.25f;

        /// <summary>가장 밝을 때의 진하기와 빛의 폭(px).</summary>
        internal const float MaxAlpha = 0.5f, Width = 10f;

        /// <summary>밝기를 63% 따라가는 시간(초).</summary>
        internal const float FollowSeconds = 0.15f;

        private bool _visible;
        private float _level;
        private float _shown;
        private double _lastHitAt;
        private double _lastStepAt;

        internal void Add(bool exact, double now)
        {
            _level = exact ? System.Math.Min(1f, _level + Gain) : _level * Keep;
            _lastHitAt = now;
        }

        /// <summary>이번 프레임의 진하기(0 → MaxAlpha). 0이면 그리지 않는다.</summary>
        internal float Step(double now)
        {
            double idle = now - _lastHitAt;
            if (idle >= OffsetTrend.HoldSeconds + OffsetTrend.FadeSeconds)
            {
                _visible = false;
                return 0f;
            }
            double elapsed = now - _lastStepAt;
            if (!_visible)
                _shown = 0f;
            else if (elapsed > 0d)
                _shown += (_level - _shown) * (float)(1d - System.Math.Exp(-elapsed / FollowSeconds));
            _visible = true;
            _lastStepAt = now;
            if (_shown <= Threshold)
                return 0f;
            float fade = idle <= OffsetTrend.HoldSeconds ? 1f : (float)(1d - (idle - OffsetTrend.HoldSeconds) / OffsetTrend.FadeSeconds);
            return (_shown - Threshold) / (1f - Threshold) * MaxAlpha * fade;
        }

        internal void Reset()
        {
            _visible = false;
            _level = 0f;
            _shown = 0f;
            _lastHitAt = 0d;
            _lastStepAt = 0d;
        }
    }

    /// <summary>키 한 칸의 밝기 단계. 누르는 동안 KeySteps, 떼면 잠깐 남았다가 0.</summary>
    internal struct KeyGlow
    {
        private bool _down;
        private bool _fading;
        private double _pressedAt;
        private double _releasedAt;

        internal int Step(bool down, double now)
        {
            if (down)
            {
                if (!_down)
                {
                    _down = true;
                    _fading = false;
                    _pressedAt = now;
                }
                return HudMotion.StepWhileHeld(now - _pressedAt);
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

        internal void Reset()
        {
            _down = false;
            _fading = false;
            _pressedAt = 0d;
            _releasedAt = 0d;
        }
    }
}
