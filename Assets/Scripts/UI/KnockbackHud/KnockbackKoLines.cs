using System.Collections.Generic;

namespace LOP.UI
{
    /// <summary>
    /// 위 가운데 중계 자막의 줄들. 새 줄이 위, 많아야 세 줄.
    /// 같은 자리에 큰 글자("장외!")가 뜨는 동안은 숨고, 숨은 만큼 더 오래 보인다. Unity 비의존.
    /// </summary>
    public sealed class KnockbackKoLines
    {
        public const int Max = 3;

        private readonly List<(string text, float expireAt)> lines = new List<(string, float)>();
        private float hiddenUntil = float.NegativeInfinity;
        //  매 프레임 물으므로 줄이 바뀔 때만 다시 잇는다.
        private string joined;

        public void Add(string text, float now, float seconds)
        {
            lines.Insert(0, (text, (now < hiddenUntil ? hiddenUntil : now) + seconds));
            if (lines.Count > Max) lines.RemoveRange(Max, lines.Count - Max);
            joined = null;
        }

        public void Hide(float now, float seconds)
        {
            float until = now + seconds;
            float added = until - (now < hiddenUntil ? hiddenUntil : now);
            if (added <= 0f) return;
            for (int i = 0; i < lines.Count; i++) lines[i] = (lines[i].text, lines[i].expireAt + added);
            hiddenUntil = until;
        }

        public string TextAt(float now)
        {
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                if (now < lines[i].expireAt) continue;
                lines.RemoveAt(i);
                joined = null;
            }
            if (now < hiddenUntil) return "";
            return joined ??= string.Join("\n", lines.ConvertAll(l => l.text));
        }
    }
}
