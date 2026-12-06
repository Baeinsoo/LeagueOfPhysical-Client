using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 연출 사건(<see cref="KnockbackFxSource"/>)을 소리·불꽃·고리·글자·흔들림·가장자리 빛·몸 반짝으로 잇는다.
    /// 무엇을 낼지는 <see cref="KnockbackJuiceRules"/>가 정하고, 여기는 넘겨주기만 한다.
    /// </summary>
    public sealed class KnockbackJuice : IStartable, ILateTickable, IDisposable
    {
        /// <summary>시안 flash: 그림이 잠깐 1.2배.</summary>
        public const float FlashScale = 1.2f;

        private readonly KnockbackFxSource source;
        private readonly KnockbackTheme theme;
        private readonly IKnockbackSound sound;
        private readonly KnockbackBurstFx burst;
        private readonly KnockbackPopWords words;
        private readonly KnockbackCameraShake shake;
        private readonly KnockbackScreenGlow glow;
        private readonly ActorRegistry actors;
        private readonly GameFramework.World.EntityRegistry registry;
        private readonly IPlayerContext player;
        private readonly CameraController cameraController;
        private readonly System.Random rng = new System.Random(7);
        private readonly Dictionary<string, (Transform t, Vector3 baseScale, float until)> flashes =
            new Dictionary<string, (Transform, Vector3, float)>();
        private readonly List<string> done = new List<string>();

        public KnockbackJuice(KnockbackFxSource source, KnockbackTheme theme, IKnockbackSound sound, KnockbackBurstFx burst,
                              KnockbackPopWords words, KnockbackCameraShake shake, KnockbackScreenGlow glow, ActorRegistry actors,
                              GameFramework.World.EntityRegistry registry, IPlayerContext player, CameraController cameraController)
        {
            this.cameraController = cameraController;
            this.source = source;
            this.theme = theme;
            this.sound = sound;
            this.burst = burst;
            this.words = words;
            this.shake = shake;
            this.glow = glow;
            this.actors = actors;
            this.registry = registry;
            this.player = player;
        }

        public void Start() => source.Fx += OnFx;

        /// <summary>듣는 자리와 사건의 수평 거리 — 내 몸이 있으면 내 몸, 탈락해 관전 중이면 카메라가 따라가는 몸, 둘 다 없으면 아주 멀다.</summary>
        public static float ListenerDistance(Vector3 at, Vector3? me, Vector3? cameraTarget)
        {
            var from = me ?? cameraTarget;
            return from is Vector3 f ? new Vector2(at.x - f.x, at.z - f.z).magnitude : 999f;
        }

        private float DistanceToMe(Vector3 at)
        {
            var t = player.entityId != null && registry.TryGet(player.entityId, out var e) ? e.Get<GameFramework.World.Transform>() : null;
            Vector3? me = t == null ? (Vector3?)null : new Vector3(t.Position.X, t.Position.Y, t.Position.Z);
            var target = cameraController != null && cameraController.Target != null ? cameraController.Target.position : (Vector3?)null;
            return ListenerDistance(at, me, target);
        }

        /// <summary>둘째 거리 재기(부딪힘 등)도 같은 듣는 자리를 쓴다.</summary>
        public float DistanceFromListener(Vector3 at) => DistanceToMe(at);

        private void OnFx(KnockbackFx fx) => Play(KnockbackJuiceRules.CuesFor(fx, theme.Kind, DistanceToMe(fx.Position), rng.Next()));

        public void Play(KnockbackCues c)
        {
            foreach (var (sfx, volume) in c.Sounds) if (volume > 0f) sound.Play(sfx, volume);
            foreach (var b in c.Bursts) burst.Burst(b.At, b.Count, b.Colors, b.Speed, b.Up, b.Size, b.Gravity, b.Life, b.Dir, b.FadeTo);
            foreach (var r in c.Rings) burst.Ring(r.At, r.R0, r.R1, r.Seconds, r.Color, r.Opacity);
            foreach (var p in c.Pops) words.Show(p.At, p.Text, p.Style, p.Seconds);
            if (c.Shake > 0f) shake.AddShake(c.Shake);
            if (c.Punch) shake.Punch();
            if (c.HurtGlow) glow.FlashHurt(Time.unscaledTime);
            if (c.FlashId != null && c.FlashSeconds > 0f) Flash(c.FlashId, c.FlashSeconds);
        }

        private void Flash(string id, float seconds)
        {
            if (!actors.TryGet(id, out var actor) || actor.visualGameObject == null) return;
            var t = actor.visualGameObject.transform;
            var baseScale = flashes.TryGetValue(id, out var f) && f.t == t ? f.baseScale : t.localScale;
            flashes[id] = (t, baseScale, Time.time + seconds);
            t.localScale = baseScale * FlashScale;
        }

        public void LateTick()
        {
            done.Clear();
            foreach (var pair in flashes)
            {
                if (Time.time < pair.Value.until) continue;
                if (pair.Value.t != null) pair.Value.t.localScale = pair.Value.baseScale;
                done.Add(pair.Key);
            }
            foreach (var id in done) flashes.Remove(id);
        }

        public void Dispose()
        {
            source.Fx -= OnFx;
            foreach (var f in flashes.Values) if (f.t != null) f.t.localScale = f.baseScale;
            flashes.Clear();
        }
    }
}
