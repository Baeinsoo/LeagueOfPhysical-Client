using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 쏠 때의 펀치 동작(그림만). 몸은 걷는 쪽을 보지만 탄은 아무 쪽으로나 나가므로, 쏘는 쪽으로 몸을 돌려 오른 주먹을 뻗는다.
    /// </summary>
    public class KnockbackThrowFxView : IStartable, IDisposable
    {
        private const float PunchOutSeconds = 0.04f;
        private const float PunchHoldSeconds = 0.1f;
        private const float PunchBackSeconds = 0.12f;
        private const float TurnOutSeconds = 0.05f;
        //  연사 간격(0.26초)보다 길어야 연사하는 동안 몸이 왔다 갔다 하지 않는다.
        private const float TurnHoldSeconds = 0.45f;
        private const float TurnBackSeconds = 0.2f;

        /// <summary>팔을 뻗은 정도를 한 프레임 나아가게 한다. <paramref name="age"/>는 쏜 뒤 지난 시간.</summary>
        public static float NextPunch(float weight, float age, float dt)
            => Next(weight, age, dt, PunchOutSeconds, PunchHoldSeconds, PunchBackSeconds);

        /// <summary>몸을 돌린 정도를 한 프레임 나아가게 한다.</summary>
        public static float NextTurn(float weight, float age, float dt)
            => Next(weight, age, dt, TurnOutSeconds, TurnHoldSeconds, TurnBackSeconds);

        private static float Next(float weight, float age, float dt, float outSeconds, float holdSeconds, float backSeconds)
            => age < holdSeconds
                ? Mathf.MoveTowards(weight, 1f, dt / outSeconds)
                : Mathf.MoveTowards(weight, 0f, dt / backSeconds);

        /// <summary>지난 각도에서 가까운 쪽으로 이어지는 각도 — 정반대 근처에서 부호가 바뀌어도 몸이 휙 돌지 않는다.</summary>
        public static float Unwrap(float last, float next) => last + Mathf.DeltaAngle(last, next);

        private class Entry
        {
            public GameObject visual;
            public KnockbackThrowPose pose;
            public Vector3 aim;
            public float age;
            public float turn;
            public float punch;
            public float yaw;
        }

        private readonly KnockbackFxSource source;
        private readonly ActorRegistry actors;
        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private readonly List<string> done = new List<string>();
        private KnockbackLateUpdateDriver driver;

        public KnockbackThrowFxView(KnockbackFxSource source, ActorRegistry actors)
        {
            this.source = source;
            this.actors = actors;
        }

        public void Start()
        {
            source.Fx += OnFx;
            driver = KnockbackLateUpdateDriver.Create("KnockbackThrowFxDriver", Place);
        }

        private void OnFx(KnockbackFx fx)
        {
            if (fx.Kind != KnockbackFxKind.ShotFired || fx.ActorId == null || fx.Direction.sqrMagnitude < 1e-6f) return;
            if (!entries.TryGetValue(fx.ActorId, out var entry)) entries[fx.ActorId] = entry = new Entry();
            entry.aim = new Vector3(fx.Direction.x, 0f, fx.Direction.y).normalized;
            entry.age = 0f;
        }

        private void Place()
        {
            float dt = Time.deltaTime;
            done.Clear();
            foreach (var pair in entries)
            {
                var entry = pair.Value;
                if (!actors.TryGet(pair.Key, out var actor) || actor.visualGameObject == null)
                {
                    done.Add(pair.Key);
                    continue;
                }
                if (entry.visual != actor.visualGameObject)
                {
                    entry.visual = actor.visualGameObject;
                    entry.pose = new KnockbackThrowPose(ChibiRig.AnimatorOf(entry.visual));
                }

                entry.turn = NextTurn(entry.turn, entry.age, dt);
                entry.punch = NextPunch(entry.punch, entry.age, dt);
                entry.age += dt;
                var body = entry.visual.transform;
                float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(body.forward, Vector3.up), entry.aim, Vector3.up);
                entry.yaw = Unwrap(entry.yaw, yaw);
                entry.pose.Apply(entry.yaw, entry.aim, entry.turn, entry.punch);
                if (entry.turn <= 0f && entry.punch <= 0f && entry.age > TurnHoldSeconds) done.Add(pair.Key);
            }
            foreach (var id in done) entries.Remove(id);
        }

        public void Dispose()
        {
            source.Fx -= OnFx;
            entries.Clear();
            if (driver != null) UnityEngine.Object.Destroy(driver.gameObject);
        }
    }
}
