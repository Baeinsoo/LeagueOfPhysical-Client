namespace LOP
{
    /// <summary>
    /// 큰 장독을 마구 치던 손이 다음 문제의 답으로 새지 않게 막는다. 큰 장독이 깨진 뒤 손이 잠깐 멈출 때까지 누른 것은 답이 아니다.
    /// </summary>
    public sealed class BrickMashGuard
    {
        /// <summary>이만큼 안 누르면 연타가 끝난 것으로 본다. 새 글자를 읽고 누르는 데는 이보다 오래 걸려 일부러 친 답은 안 막힌다.</summary>
        public const float QuietSeconds = 0.3f;
        /// <summary>큰 장독을 마지막으로 친 뒤 이만큼 지나면 더 봐주지 않는다 — 계속 막 치면 벌을 받게.</summary>
        public const float MaxSeconds = 1.2f;

        private bool mashing;
        private float lastPress, lastBig;

        /// <summary>방금 누른 것이 남은 연타인가.</summary>
        public bool Blocks { get; private set; }

        /// <summary>누를 때마다 부른다. <paramref name="big"/>은 지금 앞에 큰 장독이 있는가.</summary>
        public void Press(float time, bool big)
        {
            if (big) lastBig = time;
            else if (time - lastPress >= QuietSeconds || time - lastBig >= MaxSeconds) mashing = false;
            mashing |= big;
            lastPress = time;
            Blocks = mashing && !big;
        }
    }
}
