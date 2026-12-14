using System.Globalization;

namespace LOP
{
    /// <summary>
    /// 에디터 지연 흉내(<c>LatencySimulation</c>) 값을 측정 판마다 바꾸는 설정 한 줄. 매크로 단계 <c>set_latency</c>가 쓰고,
    /// <see cref="LOPNetworkManager"/>가 에디터에서만 읽는다. 씬은 안 바꾼다(spec 2026-12-14 §5).
    /// 형식: <c>지연ms;흔들림초;흔들림속도;유실%;뒤섞기%</c>.
    /// </summary>
    public static class LatencyOverride
    {
        public const string EditorPrefsKey = "LOP.Debug.Latency";

        public struct Values
        {
            public float LatencyMs;
            public float Jitter;
            public float JitterSpeed;
            public float Loss;
            public float Scramble;
        }

        public static string Format(Values v)
        {
            var c = CultureInfo.InvariantCulture;
            return string.Join(";", v.LatencyMs.ToString(c), v.Jitter.ToString(c), v.JitterSpeed.ToString(c),
                v.Loss.ToString(c), v.Scramble.ToString(c));
        }

        public static bool TryParse(string text, out Values values)
        {
            values = default;
            if (string.IsNullOrEmpty(text)) return false;
            var parts = text.Split(';');
            if (parts.Length != 5) return false;
            var f = new float[5];
            for (int i = 0; i < 5; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out f[i])) return false;
            }
            values = new Values { LatencyMs = f[0], Jitter = f[1], JitterSpeed = f[2], Loss = f[3], Scramble = f[4] };
            return true;
        }
    }
}
