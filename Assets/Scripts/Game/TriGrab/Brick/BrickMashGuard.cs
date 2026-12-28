using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 큰 장독을 마구 치던 손이 다음 문제의 답으로 새지 않게 막는다. 깨진 직후와, 그 뒤로도 쉬지 않고 이어진 누르기는 답이 아니다.
    /// </summary>
    public sealed class BrickMashGuard
    {
        /// <summary>큰 장독을 마지막으로 친 뒤 이만큼은 무조건 연타로 본다 — 새 글자를 읽고 누르기엔 너무 이르다.</summary>
        public const float SureSeconds = 0.4f;
        /// <summary>그 뒤로는 앞 누르기에서 이만큼 쉬었으면 일부러 누른 답이다. 천천히 연타하던 사람은 그 박자의 1.5배까지 기다린다.</summary>
        public const float QuietSeconds = 0.22f, QuietMost = 0.4f;
        /// <summary>이만큼 지나면 더 봐주지 않는다 — 계속 막 치면 벌을 받게.</summary>
        public const float MaxSeconds = 1.2f;

        private bool mashing;
        private float lastPress, lastBig, quiet = QuietSeconds;

        /// <summary>방금 누른 것이 남은 연타인가. 누를 때마다 부른다. <paramref name="big"/>은 지금 앞에 큰 장독이 있는가.</summary>
        public bool Press(float time, bool big)
        {
            float since = time - lastBig;
            if (big)
            {
                if (mashing) quiet = Mathf.Clamp((time - lastBig) * 1.5f, QuietSeconds, QuietMost);
                mashing = true;
                lastBig = time;
            }
            else if (since >= MaxSeconds || since >= SureSeconds && time - lastPress >= quiet) mashing = false;
            lastPress = time;
            return mashing && !big;
        }
    }
}
