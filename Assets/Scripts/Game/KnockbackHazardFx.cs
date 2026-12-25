using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 위험 칸 연출. 위에 선 몸 발밑에 0.45초마다 불꽃(모두), 내 몸이면 지글 소리·"찌릿!/앗뜨!"·가장자리 빛·몸 떨림(오락실).
    /// 위험 칸 가장자리의 작은 불꽃은 시안 빈도의 절반(사용자 12-06 "덜 튀게"). 그려진 몸 자리만 보고 판정은 하지 않는다.
    /// </summary>
    public sealed class KnockbackHazardFx : ILateTickable, IDisposable
    {
        public const float Interval = 0.45f;
        /// <summary>한 프레임에 살펴보는 칸 수(시안 5).</summary>
        public const int TilePicksPerFrame = 5;
        /// <summary>시안 dt×16의 절반.</summary>
        public const float TileSparkRate = 8f;
        public const float Jitter = 0.06f;
        /// <summary>"찌릿!" 글자 자리: 몸 옆으로 이만큼. 머리 위에 두면 위험도 숫자를 가린다.</summary>
        public const float WordSide = 1.9f;
        public const float WordHeight = 0.8f;
        /// <summary>좌우로 이 속도(m/s)를 넘으면 움직이는 것으로 본다.</summary>
        private const float WordMoveSpeed = 1f;

        private readonly KnockbackWorld world;
        private readonly KnockbackTheme theme;
        private readonly KnockbackJuice juice;
        private readonly KnockbackBurstFx burst;
        private readonly KnockbackScreenGlow glow;
        private readonly ActorRegistry actors;
        private readonly KnockbackClientState state;
        private readonly IPlayerContext player;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly Dictionary<string, float> clocks = new Dictionary<string, float>();
        private readonly System.Random rng = new System.Random(3);
        private Transform jittered;
        private Vector3 jitterBase;
        private float lastX;
        private float wordSide = 1f;

        public KnockbackHazardFx(KnockbackWorld world, KnockbackTheme theme, KnockbackJuice juice, KnockbackBurstFx burst,
                                 KnockbackScreenGlow glow, ActorRegistry actors, KnockbackClientState state, IPlayerContext player,
                                 GameFramework.Runner.IRunner runner)
        {
            this.world = world;
            this.theme = theme;
            this.juice = juice;
            this.burst = burst;
            this.glow = glow;
            this.actors = actors;
            this.state = state;
            this.player = player;
            this.runner = runner;
        }

        /// <summary>위에 있는 동안 시간이 쌓여 0.45초를 넘을 때마다 한 번(시안 p.hs). 내려오면 처음부터.</summary>
        public static bool Step(ref float clock, bool onHazard, float dt)
        {
            if (!onHazard)
            {
                clock = 0f;
                return false;
            }
            clock += dt;
            if (clock <= Interval) return false;
            clock = 0f;
            return true;
        }

        /// <summary>몸 하나가 0.45초 박자에 낼 연출. 소리·글자는 내 몸만, 발밑 불꽃은 모두(spec §5). side는 글자를 띄울 쪽(-1 왼쪽, 1 오른쪽).</summary>
        public static KnockbackCues CuesFor(bool mine, Vector3 at, KnockbackThemeKind kind, float side)
        {
            var c = new KnockbackCues();
            var look = KnockbackJuiceLook.For(kind);
            bool lava = kind == KnockbackThemeKind.Lava;
            c.Bursts.Add(lava
                ? new BurstSpec(at + Vector3.up * 0.15f, 3, look.Hazard, 1f, 2.5f, 0.14f, -1f, 0.7f)
                : new BurstSpec(at + Vector3.up * 0.3f, 6, look.Hazard, 3.5f, 2f, 0.07f, 0f, 0.2f));
            if (!mine) return c;
            c.Sounds.Add((KnockbackSfx.Sizzle, 1f));
            if (look.HotWord != null) c.Pops.Add(new PopSpec(at + new Vector3(side * WordSide, WordHeight, 0f), look.HotWord, KnockbackPopStyle.Hot, 0.6f));
            return c;
        }

        /// <summary>글자를 띄울 쪽: 움직이면 뒤쪽(글자는 제자리에 남아 가는 쪽이면 머리 위 숫자와 겹친다), 서 있으면 번갈아.</summary>
        public static float WordSideFor(float speedX, float previous)
            => Mathf.Abs(speedX) > WordMoveSpeed ? -Mathf.Sign(speedX) : -previous;

        /// <summary>한 번 살펴본 위험 칸에서 이번 프레임 불꽃이 튈 확률.</summary>
        public static float TileSparkChance(float dt) => Mathf.Clamp01(dt * TileSparkRate);

        public void LateTick()
        {
            float dt = Time.deltaTime;
            //  화면에 그린 시각(한 틱 뒤)의 정수 틱 — tickUpdater.tick은 아직 오지 않은 틱이다.
            var ticker = runner.tickUpdater;
            if (ticker == null) return;   // 방에 붙기 전 — 틱이 아직 없다
            double interval = ticker.interval;
            if (interval <= 0d) return;
            long tick = (long)System.Math.Floor((ticker.elapsedTime - interval) / interval);
            var floor = world.Floor;
            if (floor == null || !floor.HazardEdge) return;
            string me = player.entityId;
            bool meOn = false;
            foreach (var actor in actors.All)
            {
                var model = actor.visualGameObject;
                if (model == null || state.IsEliminated(actor.entityId)) continue;
                var at = model.transform.position;
                bool on = at.y > -0.5f && floor.InHazard(at.x, at.z, tick);
                bool mine = actor.entityId == me;
                float speedX = 0f;
                if (mine)
                {
                    meOn = on;
                    if (dt > 0f) speedX = (at.x - lastX) / dt;
                    lastX = at.x;
                }
                clocks.TryGetValue(actor.entityId, out float clock);
                bool fire = Step(ref clock, on, dt);
                clocks[actor.entityId] = clock;
                if (fire && mine) wordSide = WordSideFor(speedX, wordSide);
                if (fire) juice.Play(CuesFor(mine, new Vector3(at.x, 0f, at.z), theme.Kind, wordSide));
                //  그림 뿌리는 보간기가 매 프레임 옮기므로 그 아래 모델 자식을 떤다.
                if (mine) Shiver(model.transform.Find(ChibiRig.ModelChildName), on && theme.Kind == KnockbackThemeKind.Arcade);
            }
            glow.OnHazard = meOn;
            TileSparks(floor, tick, dt);
        }

        private void TileSparks(KnockbackFloor floor, long tick, float dt)
        {
            var tiles = floor.Tiles;
            if (tiles.Count == 0) return;
            float chance = TileSparkChance(dt);
            var colors = KnockbackJuiceLook.For(theme.Kind).Hazard;
            for (int n = 0; n < TilePicksPerFrame; n++)
            {
                var (x, z) = tiles[rng.Next(tiles.Count)];
                if (!floor.IsTileHazard(x, z, tick) || rng.NextDouble() >= chance) continue;
                var c = floor.TileCenter(x, z);
                float s = floor.TileSize;
                float sx = c.x + (rng.NextDouble() < 0.5 ? -1f : 1f) * s * 0.48f;
                float sz = c.z + ((float)rng.NextDouble() - 0.5f) * s;
                burst.Burst(new Vector3(sx, 0.08f, sz), 4, colors, 3.5f, 1.8f, 0.07f, 0f, 0.2f);
            }
        }

        //  그림만 떤다(몸 위치·판정은 그대로). 위험 칸에서 내려오면 제자리.
        private void Shiver(Transform model, bool on)
        {
            if (model == null) return;
            if (jittered != model)
            {
                if (jittered != null) jittered.localPosition = jitterBase;
                jittered = model;
                jitterBase = model.localPosition;
            }
            model.localPosition = on
                ? jitterBase + new Vector3(((float)rng.NextDouble() - 0.5f) * 2f * Jitter, 0f, ((float)rng.NextDouble() - 0.5f) * 2f * Jitter)
                : jitterBase;
        }

        public void Dispose()
        {
            if (jittered != null) jittered.localPosition = jitterBase;
            glow.OnHazard = false;
        }
    }
}
