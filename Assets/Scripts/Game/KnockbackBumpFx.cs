using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 날아가던 몸이 기둥·몸에 부딪힌 순간(시안 L597·L605). 서버가 따로 알리지 않으므로 그려진 몸의 속도가
    /// 0.1초 안에 4 m/s 넘게 줄고, 그 몸이 방금 맞은 게 아니면 부딪힘으로 본다. 몸마다 0.25초에 한 번.
    /// </summary>
    public sealed class KnockbackBumpFx : IStartable, ILateTickable, IDisposable
    {
        public const float DropSpeed = 4f;
        public const float Window = 0.1f;
        public const float Cooldown = 0.25f;
        /// <summary>맞은 직후 이만큼은 속도가 바뀌어도 부딪힘이 아니다(맞아서 바뀐 것).</summary>
        public const float HitGrace = 0.15f;
        /// <summary>
        /// 한 프레임 속도가 직전보다 이만큼 배·이만큼 더 튀면 보정 순간 이동이다 — 속도로 보지 않고 기록을 비운다.
        /// 절대 속도로 자르지 않는다: 위험도가 높으면 실제로 60 m/s 넘게 날아간다. 날아가는 몸은 갑자기 빨라지지 않는다(맞은 순간은 HitGrace가 막는다).
        /// </summary>
        public const float SnapFactor = 2f;
        public const float SnapExtra = 10f;

        internal sealed class Track
        {
            public Vector3 LastPosition;
            public bool HasLast;
            public readonly List<(float time, float speed)> Speeds = new List<(float, float)>();
            public float CooldownUntil = -1f;
            public float HitAt = -10f;
        }

        private readonly KnockbackFxSource source;
        private readonly KnockbackJuice juice;
        private readonly KnockbackTheme theme;
        private readonly ActorRegistry actors;
        private readonly GameFramework.World.EntityRegistry registry;
        private readonly IPlayerContext player;
        private readonly EntityRenderClock renderClock;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly Dictionary<string, Track> tracks = new Dictionary<string, Track>();

        public KnockbackBumpFx(KnockbackFxSource source, KnockbackJuice juice, KnockbackTheme theme, ActorRegistry actors,
                               GameFramework.World.EntityRegistry registry, IPlayerContext player, EntityRenderClock renderClock,
                               GameFramework.Runner.IRunner runner)
        {
            this.source = source;
            this.juice = juice;
            this.theme = theme;
            this.actors = actors;
            this.registry = registry;
            this.player = player;
            this.renderClock = renderClock;
            this.runner = runner;
        }

        public void Start() => source.Fx += OnFx;

        private void OnFx(KnockbackFx fx)
        {
            if (fx.Kind != KnockbackFxKind.Hit && fx.Kind != KnockbackFxKind.Blast) return;
            if (fx.TargetId != null) TrackOf(fx.TargetId).HitAt = Time.time;
            //  폭탄은 여럿을 한꺼번에 날린다 — 근처 몸 전부 맞은 것으로 둔다.
            if (fx.Kind == KnockbackFxKind.Blast) foreach (var t in tracks.Values) t.HitAt = Time.time;
        }

        private Track TrackOf(string id)
        {
            if (!tracks.TryGetValue(id, out var t)) tracks[id] = t = new Track();
            return t;
        }

        /// <summary>이번 프레임 속도를 넣고 부딪힘이면 참.</summary>
        internal static bool Step(Track t, float now, float speed, bool flying)
        {
            if (t.Speeds.Count > 0 && speed > t.Speeds[t.Speeds.Count - 1].speed * SnapFactor + SnapExtra)
            {
                t.Speeds.Clear();
                return false;
            }
            t.Speeds.Add((now, speed));
            while (t.Speeds.Count > 0 && now - t.Speeds[0].time > Window) t.Speeds.RemoveAt(0);
            if (!flying || now < t.CooldownUntil || now - t.HitAt < HitGrace) return false;
            float peak = 0f;
            foreach (var s in t.Speeds) peak = Mathf.Max(peak, s.speed);
            if (peak - speed < DropSpeed) return false;
            t.CooldownUntil = now + Cooldown;
            t.Speeds.Clear();
            return true;
        }

        /// <summary>
        /// 그려진 몸과 같은 시각의 틱. 내 몸은 한 틱 뒤 화면 시각(tickUpdater.tick은 아직 계산 안 한 틱),
        /// 남의 몸은 보간 시계가 정한 틱.
        /// </summary>
        public static long FlyingCheckTick(bool mine, double elapsed, double interval, long remoteTick)
            => mine && interval > 0d ? (long)System.Math.Floor((elapsed - interval) / interval) : remoteTick;

        public void LateTick()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || runner?.tickUpdater == null) return;
            foreach (var actor in actors.All)
            {
                var model = actor.visualGameObject;
                if (model == null) continue;
                var t = TrackOf(actor.entityId);
                var p = model.transform.position;
                if (!t.HasLast)
                {
                    t.LastPosition = p;
                    t.HasLast = true;
                    continue;
                }
                var v = new Vector2(p.x - t.LastPosition.x, p.z - t.LastPosition.z) / dt;
                t.LastPosition = p;
                var body = registry.TryGet(actor.entityId, out var e) ? e.Get<KnockbackBody>() : null;
                bool mine = actor.entityId == player.entityId;
                long drawnTick = FlyingCheckTick(mine, runner.tickUpdater.elapsedTime, runner.tickUpdater.interval,
                                                 mine ? 0 : renderClock.TickFor(actor.entityId));
                bool flying = body != null && drawnTick < body.KnockbackEndTick;
                if (!Step(t, Time.time, v.magnitude, flying)) continue;
                var fx = new KnockbackFx(KnockbackFxKind.Bump, p, actor.entityId, mine: actor.entityId == player.entityId);
                juice.Play(KnockbackJuiceRules.CuesFor(fx, theme.Kind, juice.DistanceFromListener(p)));
            }
        }

        public void Dispose() => source.Fx -= OnFx;
    }
}
