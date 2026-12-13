using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 달리기 연출(그림만): 실제로 그려지는 속도에 맞춰 다리 빠르기를 바꾸고, 기본 걷기 속도보다 빠를 때만
    /// 상체를 앞으로 숙이며 발밑 먼지와 몸 뒤 바람 점을 남긴다. 속도 아이템은 단계마다 +6%라 다리만으로는 잘 안 보인다.
    /// 남의 속도 아이템 단계는 클라에 오지 않으므로 단계 대신 속도 비율로 판단한다 — 내 몸은 월드 속도, 남의 몸은 그려진 이동.
    /// 날아가는 중에는 손대지 않는다(<see cref="KnockbackFlightFxView"/> 몫).
    /// </summary>
    public class KnockbackRunFxView : IStartable, System.IDisposable
    {
        /// <summary>애니메이터의 달리기 상태 빠르기 배수(기본 1).</summary>
        public const string RunSpeedParameter = "RunSpeed";
        public const float MinRunRate = 0.5f;
        public const float MaxRunRate = 1.6f;
        /// <summary>이보다 덜 빠르면 흔들림으로 보고 연출을 안 낸다.</summary>
        public const float FastFrom = 1.02f;
        /// <summary>속도 3단계(+18%)에서 가장 진하다.</summary>
        public const float FastFull = 1.18f;
        public const float MaxLeanDegrees = 12f;
        private const float MinLeanDegrees = 4f;
        private const float SmoothSeconds = 0.15f;
        private const float DustInterval = 0.16f;
        private const float WindInterval = 0.07f;
        private static readonly Color[] DustColors = { new Color(0.93f, 0.88f, 0.78f), new Color(0.85f, 0.8f, 0.7f) };
        private static readonly Color[] WindColors = { new Color(1f, 1f, 1f, 0.9f) };

        /// <summary>다리 빠르기 = 속도 ÷ 기본 걷기 속도. 기본 속도를 모르면 그대로 1.</summary>
        public static float RunRate(float speed, float baseSpeed)
            => baseSpeed <= 0f ? 1f : Mathf.Clamp(speed / baseSpeed, MinRunRate, MaxRunRate);

        /// <summary>기본보다 빠른 정도 0~1. 1단계(+6%)에서 약하게, 3단계(+18%)에서 가장 진하다.</summary>
        public static float Fastness(float ratio) => Mathf.Clamp01((ratio - FastFrom) / (FastFull - FastFrom));

        /// <summary>빠를 때만 앞으로 숙인다(4°~12°).</summary>
        public static float LeanDegrees(float fastness)
            => fastness <= 0f ? 0f : Mathf.Lerp(MinLeanDegrees, MaxLeanDegrees, fastness);

        /// <summary>그려진 이동으로 잰 속도는 프레임마다 흔들린다 — 0.15초에 걸쳐 따라간다.</summary>
        public static float Smooth(float current, float target, float dt)
            => Mathf.Lerp(current, target, 1f - Mathf.Exp(-Mathf.Max(0f, dt) / SmoothSeconds));

        /// <summary>
        /// 숙이기 전의 척추 자세. 화면 밖이면 애니메이터가 뼈를 안 써서(CullUpdateTransforms) 지난번 숙인 자세가 그대로 남는다 —
        /// 그 위에 또 숙이면 매 프레임 쌓인다. 남은 것이 지난번 쓴 것과 같으면 그 전 애니 자세로 본다.
        /// </summary>
        public static Quaternion SpineBase(Quaternion current, Quaternion lastWritten, Quaternion lastPose)
            => current == lastWritten ? lastPose : current;

        /// <summary>날아가는 중인가. 남의 몸은 뒤처진 시각으로 그려져서, 끝 틱만 보면 맞기 전 걷던 모습도 날림으로 친다.</summary>
        public static bool IsFlying(bool mine, double drawnTick, KnockbackBody body, KnockbackConfig config)
        {
            long start = mine ? long.MinValue
                : body.KnockbackEndTick - config.Ticks(config.StunBase + body.DamagePercent * config.StunScale);
            return KnockbackFlightFxView.IsFlyingAt(drawnTick, body.KnockbackEndTick, start);
        }

        private class Entry
        {
            public Animator animator;
            public bool hasParameter;
            public Transform spine;
            public Quaternion spineWritten;
            public Quaternion spinePose;
            public bool spineTouched;
            public Transform visual;
            public float ratio = 1f;
            public float lean;
            public float dustTimer;
            public float windTimer;
            public Vector3 lastDrawn;
            public bool hasDrawn;
        }

        private readonly ActorRegistry actors;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly IPlayerContext playerContext;
        private readonly EntityRenderClock renderClock;
        private readonly KnockbackConfig config;
        private readonly KnockbackBurstFx burst;
        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private readonly List<string> gone = new List<string>();
        private KnockbackLateUpdateDriver driver;

        public KnockbackRunFxView(ActorRegistry actors, GameFramework.World.EntityRegistry entityRegistry,
            GameFramework.Runner.IRunner runner, IPlayerContext playerContext, EntityRenderClock renderClock,
            KnockbackConfig config, KnockbackBurstFx burst)
        {
            this.actors = actors;
            this.entityRegistry = entityRegistry;
            this.runner = runner;
            this.playerContext = playerContext;
            this.renderClock = renderClock;
            this.config = config;
            this.burst = burst;
        }

        public void Start()
        {
            // 애니메이터가 뼈를 움직인 뒤(LateUpdate)에 숙여야 덮이지 않는다.
            driver = KnockbackLateUpdateDriver.Create("KnockbackRunFxDriver", Place);
        }

        private void Place()
        {
            var tickUpdater = runner?.tickUpdater;
            if (tickUpdater == null || tickUpdater.interval <= 0d) return;
            double interval = tickUpdater.interval;
            double myRenderTick = (tickUpdater.elapsedTime - interval) / interval;
            float dt = Time.unscaledDeltaTime;
            string me = playerContext.entityId;

            foreach (var actor in actors.Values)
            {
                var visual = actor.visualGameObject;
                var entity = entityRegistry.Get(actor.entityId);
                var body = entity?.Get<KnockbackBody>();
                if (visual == null || body == null) continue;

                if (!entries.TryGetValue(actor.entityId, out var entry))
                {
                    entry = new Entry();
                    entries[actor.entityId] = entry;
                }
                if (entry.visual != visual.transform)
                {
                    entry.visual = visual.transform;
                    entry.animator = ChibiRig.AnimatorOf(visual);
                    entry.hasParameter = HasFloat(entry.animator, RunSpeedParameter);
                    entry.spine = entry.animator != null && entry.animator.isHuman ? entry.animator.GetBoneTransform(HumanBodyBones.Spine) : null;
                    entry.hasDrawn = false;
                    entry.spineTouched = false;
                }

                bool mine = actor.entityId == me;
                var drawn = visual.transform.position;
                Vector3 velocity = Vector3.zero;
                if (mine)
                {
                    var v = entity.Get<GameFramework.World.Velocity>();
                    if (v != null) velocity = new Vector3(v.Linear.X, 0f, v.Linear.Z);
                }
                else if (entry.hasDrawn && dt > 1e-5f)
                {
                    var delta = drawn - entry.lastDrawn;
                    velocity = new Vector3(delta.x, 0f, delta.z) / dt;
                }
                entry.lastDrawn = drawn;
                entry.hasDrawn = true;

                double drawnTick = mine ? myRenderTick : renderClock.TimeFor(actor.entityId) / interval;
                bool flying = IsFlying(mine, drawnTick, body, config);
                bool grounded = entity.Get<GameFramework.World.GroundState>()?.IsGrounded ?? true;
                bool running = !flying && grounded && velocity.sqrMagnitude > 0.25f;

                float target = running ? velocity.magnitude / Mathf.Max(0.01f, config.MoveSpeed) : 1f;
                entry.ratio = Smooth(entry.ratio, target, dt);
                if (entry.hasParameter)
                {
                    entry.animator.SetFloat(RunSpeedParameter, flying ? 1f : RunRate(entry.ratio * config.MoveSpeed, config.MoveSpeed));
                }

                float fast = running ? Fastness(entry.ratio) : 0f;
                entry.lean = Mathf.MoveTowards(entry.lean, LeanDegrees(fast), 60f * dt);
                if (entry.spine != null && (entry.lean > 0f || entry.spineTouched))
                {
                    var pose = entry.spineTouched ? SpineBase(entry.spine.localRotation, entry.spineWritten, entry.spinePose) : entry.spine.localRotation;
                    entry.spine.localRotation = pose;
                    entry.spine.rotation = Quaternion.AngleAxis(entry.lean, visual.transform.right) * entry.spine.rotation;
                    entry.spinePose = pose;
                    entry.spineWritten = entry.spine.localRotation;
                    entry.spineTouched = entry.lean > 0f;
                }
                if (fast <= 0f) continue;

                var back = new Vector2(-velocity.x, -velocity.z).normalized;
                entry.dustTimer -= dt;
                if (entry.dustTimer <= 0f)
                {
                    entry.dustTimer = DustInterval / Mathf.Lerp(0.6f, 1.6f, fast);
                    burst.Burst(new Vector3(drawn.x, drawn.y + 0.08f, drawn.z), fast > 0.5f ? 2 : 1, DustColors,
                        1.2f, 1.2f, 0.16f + 0.08f * fast, 6f, 0.35f, back * 0.5f);
                }
                entry.windTimer -= dt;
                if (entry.windTimer <= 0f && fast > 0.3f)
                {
                    entry.windTimer = WindInterval / fast;
                    var side = new Vector3(-back.y, 0f, back.x) * Random.Range(-0.35f, 0.35f);
                    burst.Burst(new Vector3(drawn.x, drawn.y + 0.7f + Random.Range(0f, 0.6f), drawn.z) + side, 1, WindColors,
                        5f, 0f, 0.06f, 0f, 0.18f, back);
                }
            }

            gone.Clear();
            foreach (var pair in entries)
            {
                if (!actors.Contains(pair.Key)) gone.Add(pair.Key);
            }
            for (int i = 0; i < gone.Count; i++) entries.Remove(gone[i]);
        }

        private static bool HasFloat(Animator animator, string name)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return false;
            foreach (var p in animator.parameters)
            {
                if (p.name == name && p.type == AnimatorControllerParameterType.Float) return true;
            }
            return false;
        }

        public void Dispose()
        {
            entries.Clear();
            if (driver != null) Object.Destroy(driver.gameObject);
        }
    }
}
