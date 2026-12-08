using System;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 카운트다운 동안 경기장 전체를 멀리서 보여 주다가 출발 즈음 내 몸 뒤로 당겨 들어온다(시안 L677·L682).
    /// 출발 2.4초 전까지는 멀리(높이 36·뒤 24 = 평소의 약 2배 거리, 경기장 가운데를 본다), 그다음 초당 1.6 비율로 다가가고,
    /// 출발 뒤엔 초당 5로 마저 붙은 뒤 카메라를 원래대로 돌려준다. 넉백 맵(이 스코프)에서만 돈다.
    /// </summary>
    public sealed class KnockbackIntroCamera : ITickable, IDisposable
    {
        /// <summary>출발 전 멀리 본 거리(시안 높이 36·뒤 24). 평소 거리와 따로 둔다 — 평소 줌을 당겨도 출발 전 전경은 그대로.</summary>
        public static readonly float FarDistance = Mathf.Sqrt(36f * 36f + 24f * 24f);
        public const double FarUntilSeconds = 2.4;
        public const float CountdownRate = 1.6f;
        public const float PlayRate = 5f;
        public const float Done = 0.01f;

        private readonly CameraController camera;
        private readonly MatchStartState start;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly GameFramework.World.EntityRegistry registry;
        private readonly IPlayerContext player;
        private float blend;
        private bool engaged, finished;

        public KnockbackIntroCamera(CameraController camera, MatchStartState start, GameFramework.Runner.IRunner runner,
                                    GameFramework.World.EntityRegistry registry, IPlayerContext player)
        {
            this.camera = camera;
            this.start = start;
            this.runner = runner;
            this.registry = registry;
            this.player = player;
        }

        /// <summary>출발까지 남은 초 → 목표(1 = 멀리, 0 = 평소).</summary>
        public static float TargetBlend(double secondsToStart) => secondsToStart > FarUntilSeconds ? 1f : 0f;

        /// <summary>시안 lerp(min(1, dt × 비율)).</summary>
        public static float Step(float blend, float target, float dt, bool started)
            => Mathf.Lerp(blend, target, Mathf.Min(1f, dt * (started ? PlayRate : CountdownRate)));

        /// <summary>섞임 정도별 카메라 거리. 0이면 null(카메라를 놓아 준다).</summary>
        public static float? DistanceFor(float blend, float normal)
            => blend <= Done ? (float?)null : Mathf.Lerp(normal, Mathf.Max(normal, FarDistance), blend);

        public void Tick()
        {
            if (finished || camera == null) return;
            long startTick = start.StartTick.CurrentValue;
            var ticker = runner.tickUpdater;
            if (startTick == long.MaxValue || ticker == null) return;
            double secondsToStart = startTick * ticker.interval - ticker.elapsedTime;
            bool started = secondsToStart <= 0;
            if (!engaged)
            {
                //  판 중간에 들어왔으면 당기지 않는다.
                if (started) { finished = true; return; }
                engaged = true;
                blend = TargetBlend(secondsToStart);
            }
            blend = Step(blend, TargetBlend(secondsToStart), Time.deltaTime, started);
            var d = DistanceFor(blend, camera.Distance);
            if (d == null && started)
            {
                Release();
                return;
            }
            camera.DistanceOverride = d;
            var t = player.entityId != null && registry.TryGet(player.entityId, out var e) ? e.Get<GameFramework.World.Transform>() : null;
            //  멀리 볼 땐 경기장 가운데(0, 0)를 본다.
            camera.PivotOffset = t == null ? Vector3.zero : new Vector3(-t.Position.X, 0f, -t.Position.Z) * blend;
        }

        private void Release()
        {
            finished = true;
            camera.DistanceOverride = null;
            camera.PivotOffset = Vector3.zero;
        }

        public void Dispose()
        {
            if (engaged && !finished && camera != null) Release();
        }
    }
}
