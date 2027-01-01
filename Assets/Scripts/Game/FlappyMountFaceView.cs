using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 탈것 표정(spec 2026-12-18 §4.3). 새마다 <see cref="FlappyMountFaceRules"/>로 표정을 골라 새의 얼굴 부품 묶음(<c>Face&lt;표정&gt;_</c>)
    /// 하나만 켜고, 아래 부리 뼈를 벌리고, 기수 치비 표정을 바꾼다. <see cref="FlappyWingMountView"/>가 새를 붙이고 자세를 잡은 뒤에 돈다.
    /// 판정·시뮬과 무관한 그림이다. 얼굴 묶음이 없는 새(옛 대체 새)는 치비 표정만 바꾼다.
    /// </summary>
    public class FlappyMountFaceView : ILateTickable, System.IDisposable
    {
        private const float JawFollowSeconds = 0.06f;
        private const float RemoteVySharpness = 20f;

        private sealed class Bird
        {
            public Transform Visual;
            public Transform Mount;
            public MountFaceState State;
            public readonly Dictionary<MountFace, List<GameObject>> Faces = new Dictionary<MountFace, List<GameObject>>();
            public bool HasFace;
            public MountFace Shown = (MountFace)(-1);
            public Transform Jaw;
            public Quaternion JawRest;
            public float JawDeg, JawTwist;
            public ChibiFace Chibi;
            public ChibiExpression ChibiShown = (ChibiExpression)(-1);
            public float LastY, RenderVy;
            public bool HasLast;
        }

        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.World.IWorld world;
        private readonly EntityRenderClock renderClock;
        private readonly IFlappyBirdLooks looks;
        private readonly FlappyConfig config;
        private readonly FlappyMapRulesField rules;
        private readonly FlappyCrashReactions crashes;

        private readonly Dictionary<string, Bird> birds = new Dictionary<string, Bird>();
        private readonly List<FlappyBirdLook> scratch = new List<FlappyBirdLook>();
        private readonly HashSet<string> seen = new HashSet<string>();
        private readonly List<string> gone = new List<string>();
        private int maxRacers;

        public FlappyMountFaceView(GameFramework.World.EntityRegistry entityRegistry, GameFramework.World.IWorld world,
                                   EntityRenderClock renderClock, IFlappyBirdLooks looks, FlappyConfig config, FlappyMapRulesField rules,
                                   FlappyCrashReactions crashes)
        {
            this.entityRegistry = entityRegistry;
            this.world = world;
            this.renderClock = renderClock;
            this.looks = looks;
            this.config = config;
            this.rules = rules;
            this.crashes = crashes;
        }

        public void LateTick() => LateTick(Time.deltaTime);

        /// <summary>시험용 — 에디터 시험에선 프레임 시간이 0이다.</summary>
        public void LateTick(float dt)
        {
            looks.Fill(scratch);
            // 판의 인원 = 지금까지 본 가장 많은 새 수 — 나간 사람이 사라져도 등수 기준이 줄지 않게.
            maxRacers = Mathf.Max(maxRacers, scratch.Count);
            int racers = maxRacers;
            seen.Clear();
            foreach (var look in scratch)
            {
                var entity = entityRegistry.Get(look.Id);
                if (entity == null || look.Visual == null)
                {
                    continue;
                }
                seen.Add(look.Id);
                if (birds.TryGetValue(look.Id, out var bird) == false || bird.Visual != look.Visual)
                {
                    bird = new Bird { Visual = look.Visual, State = new MountFaceState(look.Id.GetHashCode()) };
                    birds[look.Id] = bird;
                }
                if (bird.Mount == null)
                {
                    Attach(bird);
                }

                float renderVy = TrackRenderVy(bird, dt);
                float vy = look.Mine ? FlappyWingMountView.SimVyAtRender(world, renderClock, entity, renderVy) : renderVy;
                var finish = entity.Get<FinishState>();
                var input = new MountFaceInput
                {
                    Stunned = look.Stunned,
                    ExtraShock = crashes.TryGet(look.Id, out var kind, out _) ? ExtraShockOf(kind) : 0f,
                    Dashing = (entity.Get<FlappyDash>()?.DashRemaining ?? 0f) > 0f,
                    BeforeStart = renderClock.TickFor(entity.Id) < world.GameplayStartTick,
                    Finished = finish != null && finish.Finished,
                    DiveOn = rules.DiveCharge,
                    Placement = entity.Get<FinishPlacement>()?.Value ?? 0,
                    Racers = racers,
                    Vy = vy,
                    Dt = dt,
                    MaxFallSpeed = config.MaxFallSpeed,
                    FlapImpulse = config.FlapImpulse,
                    DiveMinFallRatio = rules.DiveMinFallRatio,
                };
                var face = FlappyMountFaceRules.Step(bird.State, input);
                Show(bird, face, dt);
            }

            gone.Clear();
            foreach (var id in birds.Keys)
            {
                if (seen.Contains(id) == false) gone.Add(id);
            }
            foreach (var id in gone) birds.Remove(id);
        }

        // 펄럭이거나 통통 튀는 동안은 계속 놀란 얼굴이다.
        private static float ExtraShockOf(FlappyCrashKind kind)
            => kind == FlappyCrashKind.Cart ? 0.57f : kind == FlappyCrashKind.Lift ? 0.47f : 0f;

        // 그림 뿌리의 세로 속도. 스냅 교정·외삽 되돌림으로 한 프레임에 튀면(최고 낙하의 1.5배 넘게) 속도로 치지 않는다(FlappyDiveFx와 같다).
        private float TrackRenderVy(Bird bird, float dt)
        {
            float y = bird.Visual.position.y;
            if (bird.HasLast && dt > 0f)
            {
                float raw = (y - bird.LastY) / dt;
                if (Mathf.Abs(raw) <= config.MaxFallSpeed * 1.5f)
                {
                    bird.RenderVy = Mathf.Lerp(bird.RenderVy, raw, Mathf.Min(1f, dt * RemoteVySharpness));
                }
            }
            bird.LastY = y;
            bird.HasLast = true;
            return bird.RenderVy;
        }

        private void Attach(Bird bird)
        {
            bird.Chibi = bird.Visual.GetComponent<ChibiFace>();
            var mount = bird.Visual.Find(FlappyWingMountView.MountName);
            if (mount == null)
            {
                return;   // 아직 새가 안 붙었다 — 치비 표정만, 다음 프레임에 다시 찾는다
            }
            bird.Mount = mount;
            foreach (var r in mount.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name;
                int bar = n.IndexOf('_');
                if (n.StartsWith("Face") == false || bar < 0 || System.Enum.TryParse<MountFace>(n.Substring(4, bar - 4), out var face) == false)
                {
                    continue;
                }
                if (bird.Faces.TryGetValue(face, out var list) == false)
                {
                    bird.Faces[face] = list = new List<GameObject>();
                }
                list.Add(r.gameObject);
                bird.HasFace = true;
            }
            foreach (var t in mount.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "BeakLower" && t.GetComponent<Renderer>() == null)
                {
                    bird.Jaw = t;
                    bird.JawRest = t.localRotation;
                }
            }
        }

        private void Show(Bird bird, in MountFaceLook look, float dt)
        {
            if (bird.HasFace && look.Face != bird.Shown)
            {
                foreach (var pair in bird.Faces)
                {
                    bool on = pair.Key == look.Face;
                    foreach (var go in pair.Value) go.SetActive(on);
                }
                bird.Shown = look.Face;
            }
            if (bird.Jaw != null)
            {
                float k = dt > 0f ? 1f - Mathf.Exp(-dt / JawFollowSeconds) : 1f;
                bird.JawDeg = Mathf.Lerp(bird.JawDeg, look.JawDeg, k);
                bird.JawTwist = Mathf.Lerp(bird.JawTwist, look.JawTwistDeg, k);
                bird.Jaw.localRotation = JawRotation(bird.JawRest, bird.JawDeg, bird.JawTwist);
            }
            if (bird.Chibi == null)
            {
                bird.Chibi = bird.Visual.GetComponent<ChibiFace>();
            }
            if (bird.Chibi != null && look.Chibi != bird.ChibiShown)
            {
                bird.Chibi.SetReaction(look.Chibi);
                bird.ChibiShown = look.Chibi;
            }
        }

        /// <summary>아래 부리 뼈 회전: 로컬 +Y = 부리 끝 방향, −X 둘레로 돌리면 끝이 아래로 내려간다(모델에서 잰 축). 덮음 시험도 같은 식을 쓴다.</summary>
        internal static Quaternion JawRotation(Quaternion rest, float openDeg, float twistDeg)
            => rest * Quaternion.AngleAxis(twistDeg, Vector3.up) * Quaternion.AngleAxis(-openDeg, Vector3.right);

        public void Dispose()
        {
            birds.Clear();
        }
    }
}
