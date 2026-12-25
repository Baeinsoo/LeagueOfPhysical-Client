using System.Collections.Generic;
using LOP.TriGrab.Palm;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 손바닥 수련 연출의 시간·모양 식(웹 시안 v6 그대로). 시안은 앞이 -z인 오른손 좌표라, 그 좌표로 계산하고
    /// 놓을 때만 <see cref="Pos"/>·<see cref="Rot"/>로 유니티 좌표(앞이 +z)로 뒤집는다 — 수치를 하나씩 옮겨 적다 생기는 부호 실수를 막는다.
    /// </summary>
    public static class PalmMotion
    {
        public const float Step = 3.1f;
        public const float FirstPupilAt = 2.2f;
        public const float LaneGap = 4.9f;
        public const float PupilScale = 1.72f;

        public const float HitSeconds = 0.2f;
        /// <summary>볼을 꼬집고 있는 시간. 이 뒤에 제자가 비켜난다.</summary>
        public const float PinchHold = 0.22f;
        public const float PinchSeconds = 0.32f;
        /// <summary>긴 멈춤: 연속 뺨이 끝나고 볼 당기기가 시작되는 때, 당기는 길이.</summary>
        public const float PullStart = 0.95f;
        public const float PullSeconds = 0.5f;
        public const float SlapEvery = 0.13f;
        public const float AsideSeconds = 0.74f;

        public static float MissSeconds(bool longStun) =>
            (longStun ? PalmConfig.LongStunTicks : PalmConfig.StunTicks) * PalmConfig.TickSeconds;

        public static Vector3 Pos(Vector3 v) => new Vector3(v.x, v.y, -v.z);
        public static Quaternion Rot(Quaternion q) => new Quaternion(-q.x, -q.y, q.z, q.w);

        /// <summary>시안의 기본 회전 순서(x → y → z 축, 라디안).</summary>
        public static Quaternion Turn(float x, float y, float z) =>
            Quaternion.AngleAxis(x * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis(y * Mathf.Rad2Deg, Vector3.up)
            * Quaternion.AngleAxis(z * Mathf.Rad2Deg, Vector3.forward);

        /// <summary>끝에서 느려지는 0→1.</summary>
        public static float Out(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }

        /// <summary>당겼다 놓은 볼의 출렁임.</summary>
        public static float Boing(float t) => Mathf.Exp(-t * 7f) * Mathf.Cos(t * 34f);

        public static float Pull(float t) => 0.25f + 0.42f * Out(t / 0.5f) + 0.1f * Mathf.Sin(t * 16f);

        /// <summary>연속 뺨에서 지금 때리는 쪽. 1 또는 -1.</summary>
        public static int SlapSide(float missAge) => Mathf.FloorToInt(missAge / SlapEvery) % 2 == 1 ? 1 : -1;

        public static float CameraBack(float aspect) => aspect < 1.5f ? 1f + (1.5f - aspect) * 1.25f : 1f;
    }

    public enum PalmFxKind { Clap, Pinch, Miss, LongMiss, Finish }

    /// <summary>선수 한 명에게 방금 일어난 일. 그림·소리·HUD가 같은 사건을 본다.</summary>
    public readonly struct PalmFxEvent
    {
        public readonly string EntityId;
        public readonly bool Mine;
        public readonly PalmFxKind Kind;
        /// <summary>화면에서 오른쪽 1, 왼쪽 -1.</summary>
        public readonly int Side;
        public readonly int Streak;
        /// <summary>이 쓸기를 받은 제자 번호.</summary>
        public readonly int Pupil;

        public PalmFxEvent(string entityId, bool mine, PalmFxKind kind, int side, int streak, int pupil)
        {
            EntityId = entityId; Mine = mine; Kind = kind; Side = side; Streak = streak; Pupil = pupil;
        }
    }

    /// <summary>
    /// 선수마다 쓸기 수가 늘었는지 봐서 사건을 만든다. 처음 본 선수는 적어만 둔다(재접속 때 지난 일이 터지지 않게).
    /// 틱이 아니라 수를 보는 까닭: 늦게 닿은 쓸기는 서버가 도착 틱으로 고쳐 적어, 틱으로 보면 같은 쓸기가 두 번 터진다.
    /// </summary>
    public sealed class PalmFxTracker
    {
        private readonly Dictionary<string, (int swipes, bool done)> seen = new Dictionary<string, (int, bool)>();

        public void Observe(PalmPlayer p, bool mine, List<PalmFxEvent> into)
        {
            int swipes = p.Hits + p.Miss;
            bool known = seen.TryGetValue(p.EntityId, out var last);
            seen[p.EntityId] = (swipes, p.Done);
            if (!known || swipes <= last.swipes || p.LastDir < 0) return;

            int side = p.LastDir == PalmDir.Up ? (p.Idx % 2 == 0 ? 1 : -1) : p.LastDir == PalmDir.Right ? 1 : -1;
            var kind = p.LastOk ? (p.LastDir == PalmDir.Up ? PalmFxKind.Pinch : PalmFxKind.Clap)
                : p.LongStun ? PalmFxKind.LongMiss : PalmFxKind.Miss;
            into.Add(new PalmFxEvent(p.EntityId, mine, kind, side, p.Streak, p.LastOk ? p.Idx - 1 : p.Idx));
            if (p.Done && !last.done) into.Add(new PalmFxEvent(p.EntityId, mine, PalmFxKind.Finish, side, p.Streak, p.Idx - 1));
        }
    }
}
