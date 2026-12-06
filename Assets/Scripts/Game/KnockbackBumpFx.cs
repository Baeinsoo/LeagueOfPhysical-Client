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
        /// <summary>이보다 빠른 한 프레임은 보정 순간 이동이다 — 속도로 보지 않고 기록을 비운다.</summary>
        public const float TeleportSpeed = 60f;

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
        private readonly Dictionary<string, Track> tracks = new Dictionary<string, Track>();

        public KnockbackBumpFx(KnockbackFxSource source, KnockbackJuice juice, KnockbackTheme theme, ActorRegistry actors,
                               GameFramework.World.EntityRegistry registry, IPlayerContext player, EntityRenderClock renderClock)
        {
            this.source = source;
            this.juice = juice;
            this.theme = theme;
            this.actors = actors;
            this.registry = registry;
            this.player = player;
            this.renderClock = renderClock;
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
            if (speed > TeleportSpeed)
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

        public void LateTick()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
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
                //  그려진 몸과 같은 시각으로 — 남의 몸은 보간 시계(조금 과거), 내 몸은 예측 틱.
                bool flying = body != null && renderClock.TickFor(actor.entityId) < body.KnockbackEndTick;
                if (!Step(t, Time.time, v.magnitude, flying)) continue;
                var fx = new KnockbackFx(KnockbackFxKind.Bump, p, actor.entityId, mine: actor.entityId == player.entityId);
                juice.Play(KnockbackJuiceRules.CuesFor(fx, theme.Kind, juice.DistanceFromListener(p)));
            }
        }

        public void Dispose() => source.Fx -= OnFx;
    }
}
