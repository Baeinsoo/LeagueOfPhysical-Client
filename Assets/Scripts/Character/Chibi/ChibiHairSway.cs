using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 머리카락 끝(정수리 뭉치·뒷머리)이 머리를 용수철처럼 조금 늦게 따라온다. 달리면 뒤로, 떨어지면 위로 눕는다.
    /// 그림만 바꾼다. 몸 자리가 정해진 뒤(보간기 3100)에 돈다.
    /// </summary>
    [DefaultExecutionOrder(3200)]
    public sealed class ChibiHairSway : MonoBehaviour
    {
        private const float StepSeconds = 1f / 240f;
        private const float LongestTick = 0.1f;
        private const float Damping = 0.32f;
        //  몸이 가는 빠르기 중 바람으로 느끼는 몫. 1이면 걷기만 해도 끝까지 눕는다.
        private const float WindShare = 0.25f;
        //  한 번에 이보다 멀리·빨리 옮겨지면 순간 이동으로 보고 제자리에서 다시 시작한다(모델 단위, 1 = 약 3 m).
        private const float TeleportDistance = 0.7f;
        private const float TeleportSpeed = 40f;

        private sealed class Tuft
        {
            public Transform Bone;
            public Quaternion Rest;
            public Vector3 Direction;   // 머리 뼈 기준
            public float Length;
            public float Frequency;
            public float MaxDegrees;
            public Vector3 Tip, Velocity, Target;
            public Vector3 Root;        // 뿌리가 지금까지 온 길(모델 단위) — 월드 자리를 배율로 나누면 몸이 눌릴 때 멀리 간 것으로 보인다
            public Vector3 BoneAt;      // 지난번 뿌리 자리(월드)
        }

        private readonly List<Tuft> tufts = new List<Tuft>();
        private Transform head;
        private Transform model;
        private bool started;

        /// <summary>흔들 뼈가 있는 몸이면 붙인다(이미 있으면 그대로).</summary>
        public static void AttachTo(GameObject visual)
        {
            if (visual.GetComponent<ChibiHairSway>() != null) return;
            var animator = ChibiRig.AnimatorOf(visual);
            var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            var upright = head != null ? head.Find(ChibiHeadSpots.HatAnchorName) : null;
            if (upright == null || head.Find("HairTop_Boy") == null) return;

            var sway = visual.AddComponent<ChibiHairSway>();
            sway.head = head;
            sway.model = animator.transform;
            var up = Vector3.up;
            sway.Add("HairTop_Boy", upright, up, 0.06f, 3.2f, 26f);
            sway.Add("HairTop_Girl", upright, up, 0.06f, 3.2f, 26f);
            sway.Add("HairLow_Girl", upright, new Vector3(0f, -0.8f, -0.55f).normalized, 0.10f, 3.6f, 11f);
        }

        //  방향은 정수리 자리(기본 자세에서 위 = +Y, 앞 = +Z)로 잰다 — 뼈 축은 모델마다 다르다.
        private void Add(string bone, Transform upright, Vector3 direction, float length, float frequency, float maxDegrees)
        {
            var t = head.Find(bone);
            if (t == null) return;
            tufts.Add(new Tuft
            {
                Bone = t, Rest = t.localRotation, Direction = upright.localRotation * direction,
                Length = length, Frequency = frequency, MaxDegrees = maxDegrees,
            });
        }

        private void OnEnable() => started = false;

        private void LateUpdate() => Tick(Time.deltaTime);

        public void Tick(float dt)
        {
            float scale = model != null ? model.lossyScale.y : 0f;
            if (scale <= 0f) return;
            foreach (var t in tufts)
            {
                t.Bone.localRotation = t.Rest;
                var boneAt = t.Bone.position;
                if (started) t.Root += (boneAt - t.BoneAt) / scale;
                t.BoneAt = boneAt;
                var target = t.Root + head.rotation * t.Direction * t.Length;
                float moved = Vector3.Distance(target, t.Target);
                if (!started || moved > Mathf.Max(TeleportDistance, TeleportSpeed * dt))
                {
                    t.Root = Vector3.zero;
                    t.Tip = t.Target = head.rotation * t.Direction * t.Length;
                    t.Velocity = Vector3.zero;
                    continue;
                }
                if (dt > 0f) Follow(t, target, Mathf.Min(dt, LongestTick));
                t.Target = target;
                Bend(t);
            }
            started = true;
        }

        private static void Follow(Tuft t, Vector3 target, float dt)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / StepSeconds));
            float h = dt / steps;
            float w = 2f * Mathf.PI * t.Frequency;
            var from = t.Target;
            var carried = (target - from) / dt * (1f - WindShare);
            for (int i = 1; i <= steps; i++)
            {
                var goal = Vector3.Lerp(from, target, i / (float)steps);
                t.Velocity += ((goal - t.Tip) * (w * w) - (t.Velocity - carried) * (2f * Damping * w)) * h;
                t.Tip += t.Velocity * h;
            }
        }

        private void Bend(Tuft t)
        {
            var straight = head.rotation * t.Direction;
            var toTip = t.Tip - t.Root;
            float angle = Vector3.Angle(straight, toTip);
            if (angle < 0.01f || toTip.sqrMagnitude < 1e-8f) return;
            //  큰 각은 한계로 부드럽게 눌러 담는다.
            float bent = t.MaxDegrees * (float)System.Math.Tanh(angle / t.MaxDegrees);
            var turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(straight, toTip.normalized), bent / angle);
            t.Bone.rotation = turn * t.Bone.rotation;
        }
    }
}
