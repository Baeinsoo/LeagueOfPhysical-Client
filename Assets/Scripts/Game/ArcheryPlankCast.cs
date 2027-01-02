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
            bool set = board.IsSet;
            float plankStiffness = set ? feel.setPlankStiffness : feel.plankStiffness, plankDamping = set ? feel.setPlankDamping : feel.plankDamping;
            float bodyStiffness = set ? feel.setBodyStiffness : feel.bodyStiffness, bodyDamping = set ? feel.setBodyDamping : feel.bodyDamping;
            for (float left = dt; left > 0f; left -= MaxStep)
            {
                float h = Mathf.Min(left, MaxStep);
                a.Speed += ((goal - a.Spread) * plankStiffness - a.Speed * plankDamping) * h;
                a.Spread += a.Speed * h;
                a.BodySpeed += ((a.Spread - a.Body) * bodyStiffness - a.BodySpeed * bodyDamping) * h;
                a.Body += a.BodySpeed * h;
            }
            bool hush = board.Hush && board.StageTime > TurnAfter;
            bool duel = board.OnDuel && line.Fallen == false;
            float starAge = id == board.Star ? board.StarAge : -1f;
            //  세트 맵: 모두 과녁을 보고 선다. 떨어지는 사람과 크게 비추는 사람만 돌아본다.
            bool faces = set ? line.Fallen || duel || starAge >= 0f : (board.OnStage && board.StageTime > TurnAfter) || board.IsDecided;
            float yaw = faces == false ? 0f : duel ? 180f + TowardRival(index) * 65f : 180f;
            a.Yaw = Mathf.Lerp(a.Yaw, yaw, 1f - Mathf.Exp(-TurnPerSecond * dt));
            a.Pose = ArcheryPlankPoses.At(new ArcheryPlankMoment
            {
                Now = now, Phase = index, Spread = a.Spread, SpreadSpeed = a.BodySpeed, BodyLag = a.Spread - a.Body, Yaw = a.Yaw,
                SinceStep = line.SinceStep, FallAge = line.FallAge, Danger = line.Danger, Champion = champion, Pending = line.Pending,
                Smug = hush && line.InShow && line.Loss == 0, Dread = hush && line.Losing > 0,
                Safe = line.InShow && line.Loss == 0 && board.OnStage && hush == false && (set ? board.SumsShown : board.StageTime > DanceAfter),
                Sad = set && line.Pending && board.SumsShown && board.Brace <= 0f && float.IsInfinity(line.SinceStep),
                Waiting = set && line.InShow && board.OnStage && board.SumsShown == false,
                Hero = starAge >= 0f ? board.Hero : ArcherySetHero.None, HeroAge = starAge, Duel = duel,
                Brace = line.Pending ? board.Brace : 0f, Uneasy = set,
            });
        }

        //  바다 쪽(180도)을 보던 몸을 상대 쪽으로 튼다. 번호가 작은 사람이 과녁을 볼 때 왼쪽이다.
        private float TowardRival(int index)
        {
            var ids = board.Ids;
            for (int i = 0; i < ids.Count; i++)
            {
                if (i != index && board.IsOut(ids[i]) == false) { return i > index ? -1f : 1f; }
            }
            return 0f;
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
