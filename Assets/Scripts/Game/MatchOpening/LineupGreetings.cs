using System;
using UnityEngine;

namespace LOP
{
    /// <summary>소개 때 하는 인사 하나.</summary>
    [Serializable]
    public sealed class LineupGreeting
    {
        public AnimationClip clip;

        /// <summary>동작의 몇 초 지점부터 쓸지 — 준비 동작을 건너뛴다.</summary>
        public float startAt;

        public float speed = 1f;

        /// <summary>차례가 오기 몇 초 전에 시작할지. 웅크리는 앞부분이 있는 동작은 미리 시작한다.</summary>
        public float lead = 0.1f;

        /// <summary>인사하는 시간(초). 지나면 서 있는 자세로 돌아간다.</summary>
        public float seconds = 1.5f;

        /// <summary>활짝 웃는 얼굴을 함께 할지.</summary>
        public bool cheer;

        private const float BlendIn = 0.15f;
        private const float BlendOut = 0.25f;

        /// <summary>서 있는 자세 위에 인사를 섞는 정도(0~1).</summary>
        public float WeightAt(double secondsInTurn)
        {
            float t = (float)secondsInTurn + lead;
            return Mathf.Clamp01(Mathf.Min(t / BlendIn, (seconds - t) / BlendOut));
        }

        public double ClipTimeAt(double secondsInTurn)
            => Math.Min(clip != null ? clip.length : 0d, startAt + Math.Max(0d, secondsInTurn + lead) * speed);
    }

    /// <summary>
    /// 소개 인사 목록. 누가 어떤 인사를 하는지는 여기 한 곳에서 정한다 — 지금은 줄 순서대로 돌아가며 쓰고,
    /// 옆 사람과 겹치지 않는다.
    /// </summary>
    public sealed class LineupGreetings : ScriptableObject
    {
        public const string ResourcePath = "MatchOpening/LineupGreetings";

        public LineupGreeting[] greetings = Array.Empty<LineupGreeting>();

        public LineupGreeting For(LineupPlayer player, int index)
            => greetings.Length == 0 ? null : greetings[index % greetings.Length];
    }
}
