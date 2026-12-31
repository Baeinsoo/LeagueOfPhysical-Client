using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 절벽 양궁 — 모두의 지금 자세를 한 곳에서 굴린다. 발판은 고무줄처럼 튕기며 벌어지고, 결과를 볼 때 몸이 바다 쪽으로 돈다.
    /// 몸(<see cref="ArcheryShootOffReactionView"/>)·발판과 팔다리(<see cref="ArcheryPlankView"/>)·표정(<see cref="ArcheryChibiView"/>)이 같은 값을 읽는다.
    /// </summary>
    public sealed class ArcheryPlankCast
    {
        private const float MaxStep = 1f / 200f;
        private const float TurnPerSecond = 14f;
        /// <summary>카메라가 물러나기 시작하고 이만큼 뒤에 돌아선다.</summary>
        private const float TurnAfter = 0.3f;
        /// <summary>발판이 벌어지기 시작하는 때(안 잃은 사람이 춤추기 시작하는 때).</summary>
        private const float DanceAfter = 0.6f;

        private sealed class Actor
        {
            public float Spread, Speed, Body, BodySpeed, Yaw;
            public ArcheryPlankPose Pose;
        }

        private readonly ArcheryPlankBoard board;
        private readonly ArcheryFeelSettings feel;
        private readonly Dictionary<string, Actor> actors = new Dictionary<string, Actor>();
        private float lastNow = float.NaN;

        public ArcheryPlankCast(ArcheryPlankBoard board, ArcheryFeelSettings feel)
        {
            this.board = board;
            this.feel = feel;
        }

        /// <summary>한 프레임에 여러 번 불러도 한 번만 움직인다.</summary>
        public void Refresh(float now)
        {
            if (now == lastNow)
            {
                return;
            }
            float dt = float.IsNaN(lastNow) ? 0f : Mathf.Min(now - lastNow, 0.1f);
            lastNow = now;
            board.Refresh(now);
            var ids = board.Ids;
            for (int i = 0; i < ids.Count; i++)
            {
                if (board.TryGet(ids[i], out var line)) { Step(ids[i], i, line, now, dt); }
            }
        }

        private void Step(string id, int index, in ArcheryPlankLine line, float now, float dt)
        {
            bool champion = id == board.Champion;
            float goal = champion ? 0f : (board.StartSteps - line.Count) / (float)Mathf.Max(1, board.StartSteps);
            if (actors.TryGetValue(id, out var a) == false)
            {
                actors[id] = a = new Actor { Spread = goal, Body = goal };
            }
            for (float left = dt; left > 0f; left -= MaxStep)
            {
                float h = Mathf.Min(left, MaxStep);
                a.Speed += ((goal - a.Spread) * feel.plankStiffness - a.Speed * feel.plankDamping) * h;
                a.Spread += a.Speed * h;
                a.BodySpeed += ((a.Spread - a.Body) * feel.bodyStiffness - a.BodySpeed * feel.bodyDamping) * h;
                a.Body += a.BodySpeed * h;
            }
            bool hush = board.Hush && board.StageTime > TurnAfter;
            bool faces = (board.OnStage && board.StageTime > TurnAfter) || board.IsDecided;
            a.Yaw = Mathf.Lerp(a.Yaw, faces ? 180f : 0f, 1f - Mathf.Exp(-TurnPerSecond * dt));
            a.Pose = ArcheryPlankPoses.At(new ArcheryPlankMoment
            {
                Now = now, Phase = index, Spread = a.Spread, SpreadSpeed = a.BodySpeed, BodyLag = a.Spread - a.Body, Yaw = a.Yaw,
                SinceStep = line.SinceStep, FallAge = line.FallAge, Danger = line.Danger, Champion = champion, Pending = line.Pending,
                Smug = hush && line.InShow && line.Loss == 0, Dread = hush && line.Losing > 0,
                Safe = line.InShow && line.Loss == 0 && board.OnStage && hush == false && board.StageTime > DanceAfter,
            });
        }

        public bool TryGet(string id, out ArcheryPlankPose pose)
        {
            pose = default;
            if (id == null || actors.TryGetValue(id, out var a) == false)
            {
                return false;
            }
            pose = a.Pose;
            return true;
        }
    }
}
