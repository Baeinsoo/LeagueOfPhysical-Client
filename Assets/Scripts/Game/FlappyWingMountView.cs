using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 치비 밑에 날개 탈것(새)을 붙이고, 치비를 새 등의 안장에 걸터앉힌다. 새는 그림일 뿐이다 —
    /// 판정은 시뮬의 공(지름 0.9 m)이 하고, 여기서는 위치를 하나도 바꾸지 않는다(회전·자리만 그림 안에서).
    /// <para>뿌리(visual)는 보간기가 매 프레임 덮어쓰므로 건드리지 않는다. 새는 뿌리의 자식, 기수는 뿌리 아래
    /// 모델 자식(<see cref="ChibiRig.ModelChildName"/>)만 옮긴다(<see cref="MountedHorseView"/>와 같은 방식).
    /// 다른 점은 새를 비동기로 불러온다는 것 — 새가 붙기 전에는 치비를 숨긴다. 못 불러오면 옛 새로, 그것도 안 되면 새 없이 보인다.</para>
    /// <para>코스튬도 여기서 입힌다(다른 모드의 *ChibiView가 하는 일) — 새보다 먼저 입혀야 기절색 목록에 코스튬이 같이 잡힌다.</para>
    /// </summary>
    public class FlappyWingMountView : ILateTickable, System.IDisposable
    {
        //  기수 자리 — 새 등의 안장 위에 걸터앉아 다리로 새를 끼고, 손에 쥔 고삐가 새 목으로 이어진다. 옆에서 볼 때
        //  몸통·팔·고삐가 보여야 "새를 탄" 것으로 읽힌다(엉덩이를 묻었더니 새와 얼굴만 붙은 한 몸처럼 보였다).
        //  새는 조금 줄이고 기수는 키워 둘이 비슷한 존재감. 꼬리깃이 위로 말려 머리 뒤를 감싸 둥근 모양을 돕는다.
        public const float BirdScale = 0.9f;
        public const float RiderScale = 0.8f;
        public const float LeanDegrees = 30f;     // 앞으로 숙임
        public const float SeatLift = 0.06f;      // 안장 자리보다 엉덩이를 올리는 높이(새 원래 크기 기준) — 몸통이 등 위로 드러나게
        private static readonly Vector3 ReinAnchor = new Vector3(0.30f, 0.20f, 0.10f);   // 고삐가 새에 닿는 자리(목 양옆, 새 기준)
        private const float ReinRadius = 0.0075f;
        private const float StandingHipHeight = 0.40f;   // 사람형 뼈대가 없는 몸이면 서 있는 치비의 엉덩이 높이로(원래 크기 기준)
        /// <summary>앉은 기수의 머리 꼭대기가 판정 공 꼭대기보다 높은 만큼(판에서 잰 값, 약). 기절 별·내 표시가 이 위를 피한다.</summary>
        public const float HeadTopAboveBall = 0.80f;
        private static readonly Quaternion BirdFacing = Quaternion.Euler(0f, -90f, 0f);   // 새 +x(앞) → 틀의 +z
        private static readonly Quaternion RaceFrame = Quaternion.Euler(0f, 90f, 0f);     // 틀의 +z → 월드 진행 방향 +x
        /// <summary>고른 새를 못 불러올 때 대신 태우는 새(이미 배포된 옛 플래피 새).</summary>
        private static readonly Vector3 DefaultSaddle = new Vector3(-0.12f, 0.40f, 0f);   // 안장 자리가 없는 새·새 없음
        public const string FallbackAddress = "Assets/Art/Characters/FlappyBird/Bird.prefab";
        private const float SpeedSharpness = 25f;

        private sealed class Seat
        {
            public GameObject Visual;
            public Transform Model;
            public Vector3 RestPosition;
            public Quaternion RestRotation;
            public Vector3 RestScale;
            public readonly List<string> Addresses = new List<string>();   // 불러 볼 차례: 고른 새, 옛 새
            public bool Settled;   // 새가 붙었거나, 다 실패해 새 없이 가기로 했다
            public Transform Bird;
            public Transform WingL, WingR;
            public Quaternion WingLRest, WingRRest;
            public Vector3 SaddleLocal = DefaultSaddle;
            public float PrevY;
            public bool HasPrevY;
            public float SmoothVy;
            public float Tilt;
            public float WingPhase;
            public HumanPoseHandler PoseHandler;   // 앉은 자세를 뼈에 덮어쓴다. 사람형 뼈대가 아니면 없다
            public HumanPose PoseBuffer;
            public Transform Hips;
            public Transform HandL, HandR;
            public Transform ReinL, ReinR;
        }

        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.World.IWorld world;
        private readonly EntityRenderClock renderClock;
        private readonly CosmeticCatalog catalog;
        private readonly AppearanceColorPalette palette;
        private readonly FlappyConfig config;
        private readonly IWingMountAssets assets;

        private readonly Dictionary<string, Seat> seats = new Dictionary<string, Seat>();
        private readonly List<string> scratch = new List<string>();
        private int livePoseHandlers;

        /// <summary>살아 있는 자세 핸들러 수(네이티브 자원) — 시험이 누수를 본다.</summary>
        public int LivePoseHandlers => livePoseHandlers;

        public FlappyWingMountView(ActorRegistry actorRegistry, GameFramework.World.EntityRegistry entityRegistry,
                                   GameFramework.World.IWorld world, EntityRenderClock renderClock,
                                   CosmeticCatalog catalog, AppearanceColorPalette palette, FlappyConfig config,
                                   IWingMountAssets assets)
        {
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.world = world;
            this.renderClock = renderClock;
            this.catalog = catalog;
            this.palette = palette;
            this.config = config;
            this.assets = assets;
        }

        public void LateTick() => LateTick(Time.deltaTime);

        /// <summary>시험용 — 에디터 시험에선 프레임 시간이 0이라 숙임·기울기가 다가가지 않는다.</summary>
        public void LateTick(float dt)
        {
            scratch.Clear();
            foreach (var pair in seats)
            {
                if (pair.Value.Visual == null)
                {
                    scratch.Add(pair.Key);   // 그림이 사라졌다 — 새는 그 자식이라 같이 사라졌다
                }
            }
            foreach (var id in scratch)
            {
                Release(seats[id]);
                seats.Remove(id);
            }

            foreach (var actor in actorRegistry.All)
            {
                if (actor == null)
                {
                    continue;
                }
                var visual = actor.visualGameObject;
                var entity = entityRegistry.Get(actor.entityId);
                if (visual == null || entity == null)
                {
                    continue;
                }

                if (seats.TryGetValue(actor.entityId, out var seat) == false || seat.Visual != visual)
                {
                    Release(seat);   // 몸이 통째로 바뀌었다 — 옛 몸의 자세 핸들러(네이티브)를 놓는다
                    seat = Dress(visual, entity);
                    seats[actor.entityId] = seat;
                }
                if (seat.Model == null)
                {
                    continue;
                }
                if (seat.Settled == false && TrySettle(seat, actor) == false)
                {
                    continue;
                }
                Pose(seat, entity, dt);
            }
        }

        private void Release(Seat seat)
        {
            if (seat?.PoseHandler != null)
            {
                seat.PoseHandler.Dispose();
                seat.PoseHandler = null;
                livePoseHandlers--;
            }
        }

        private Seat Dress(GameObject visual, GameFramework.World.Entity entity)
        {
            var model = visual.transform.Find(ChibiRig.ModelChildName);
            var seat = new Seat
            {
                Visual = visual,
                Model = model,
                RestPosition = model != null ? model.localPosition : Vector3.zero,
                RestRotation = model != null ? model.localRotation : Quaternion.identity,
                RestScale = model != null ? model.localScale : Vector3.one,
            };
            if (model == null)
            {
                Debug.LogWarning("[FlappyWingMountView] 모델 자식이 없는 몸이라 새에 못 태운다: " + visual.name);
                return seat;
            }

            //  코스튬·색·표정. 얼굴 그림이 몸에 든 치비라 얼굴 판 재질은 필요 없다(null).
            if (ChibiDresser.IsChibi(visual))
            {
                ChibiDresser.Dress(visual, null, entity.Get<PlayerLook>(), catalog, palette);
            }

            string chosen = WingMountResolver.AddressFor(entity.Get<PlayerLook>(), catalog);
            if (string.IsNullOrEmpty(chosen) == false)
            {
                seat.Addresses.Add(chosen);
            }
            if (chosen != FallbackAddress)
            {
                seat.Addresses.Add(FallbackAddress);
            }
            model.gameObject.SetActive(false);   // 새 없이 치비만 나는 장면을 보이지 않게
            return seat;
        }

        // 새가 붙었거나(또는 다 실패해 새 없이 가기로 했으면) true. 아직 불러오는 중이면 false(다음 프레임에 다시).
        private bool TrySettle(Seat seat, LOPActor actor)
        {
            while (seat.Addresses.Count > 0)
            {
                string address = seat.Addresses[0];
                var load = assets.Poll(address, out var prefab);
                if (load == MountLoad.Loading)
                {
                    return false;
                }
                if (load == MountLoad.Ready)
                {
                    Attach(seat, prefab);
                    break;
                }
                Debug.LogWarning("[FlappyWingMountView] 새를 못 불러왔다: " + address);
                seat.Addresses.RemoveAt(0);
            }

            seat.Settled = true;
            seat.Model.localScale = seat.RestScale * RiderScale;
            var animator = ChibiRig.AnimatorOf(seat.Visual);
            if (animator != null && animator.isHuman && animator.avatar != null)
            {
                seat.PoseHandler = new HumanPoseHandler(animator.avatar, animator.transform);
                livePoseHandlers++;
                seat.Hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                seat.HandL = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                seat.HandR = animator.GetBoneTransform(HumanBodyBones.RightHand);
            }
            seat.Model.gameObject.SetActive(true);
            // 새·코스튬 렌더러가 늘었다 — 기절색·깜빡임이 전부에 걸리게 다시 모은다.
            actor.GetComponent<StunAppearance>()?.InvalidateRenderers();
            return true;
        }

        private void Attach(Seat seat, GameObject prefab)
        {
            var bird = Object.Instantiate(prefab, seat.Visual.transform, false).transform;
            bird.name = "WingMount";
            bird.localPosition = new Vector3(0f, config.BodyRadius, 0f);
            bird.localScale = Vector3.one * BirdScale;
            seat.Bird = bird;
            seat.WingL = bird.Find("WingL");
            seat.WingR = bird.Find("WingR");
            seat.WingLRest = seat.WingL != null ? seat.WingL.localRotation : Quaternion.identity;
            seat.WingRRest = seat.WingR != null ? seat.WingR.localRotation : Quaternion.identity;
            var leather = bird.Find("SaddlePad")?.GetComponent<Renderer>()?.sharedMaterial;
            seat.ReinL = MakeRein(bird, leather);
            seat.ReinR = MakeRein(bird, leather);
            var saddle = bird.Find("Saddle");
            seat.SaddleLocal = saddle != null ? saddle.localPosition : DefaultSaddle;
        }

        private void Pose(Seat seat, GameFramework.World.Entity entity, float dt)
        {
            // 세로 속도는 그려진 뿌리의 높이 차로 잰다 — 내 몸·남의 몸이 같은 길(남의 몸은 시뮬 속도가 없다).
            float y = seat.Visual.transform.position.y;
            if (seat.HasPrevY && dt > 0f)
            {
                float raw = (y - seat.PrevY) / dt;
                seat.SmoothVy = Mathf.Lerp(seat.SmoothVy, raw, 1f - Mathf.Exp(-SpeedSharpness * dt));
            }
            seat.PrevY = y;
            seat.HasPrevY = true;

            // 기울기 — 머리 판정 원이 이 각도로 돈다(spec 2026-12-10 §1.1). 내 새는 시뮬 값을 그대로 그려 그림 = 판정이다.
            // 남의 새는 클라가 시뮬하지 않으므로 보이는 속도로 같은 식(목표·따라가기)을 돌린다 — 판정은 서버 것이라 그림만이다.
            var headShape = entity.Get<FlappyHeadShape>();
            if (headShape != null && entity.Has<GameFramework.World.Simulated>())
            {
                seat.Tilt = SimTiltAtRender(entity, headShape);
            }
            else
            {
                bool beforeStart = renderClock.TickFor(entity.Id) < world.GameplayStartTick;
                bool finished = entity.Get<FinishState>()?.Finished ?? false;
                // 출발 전·결승 뒤엔 새를 기울이지 않는다(시뮬도 같다).
                bool still = FlappyRiderPose.Upright(beforeStart, finished);
                float targetTilt = still ? 0f : FlappyRiderPose.TiltDegrees(seat.SmoothVy, config.FlapImpulse, config.MaxFallSpeed);
                seat.Tilt = FlappyTilt.Step(seat.Tilt, targetTilt, dt);
            }

            // 아래 계산은 "치비가 보는 쪽(+z)이 앞"인 틀에서 한다. 그 틀을 월드에서 진행 방향(+x)으로 돌리고, 뿌리의 회전을
            // 되돌려 뿌리 기준 값으로 쓴다 — 뿌리가 어느 쪽을 보든 새와 기수는 늘 진행 방향을 본다.
            var frame = Quaternion.Inverse(seat.Visual.transform.rotation) * RaceFrame;
            var pivot = new Vector3(0f, config.BodyRadius, 0f);
            var tilt = frame * Quaternion.Euler(-seat.Tilt, 0f, 0f);   // −x 회전 = 부리가 위로
            if (seat.Bird != null)
            {
                seat.Bird.localPosition = pivot;
                seat.Bird.localRotation = tilt * BirdFacing;
            }

            // 엉덩이를 축으로 앞(+z)으로 숙인다. 애니메이터가 뼈를 다 움직인 뒤(LateTick)라 앉은 자세를 덮어쓸 수 있다.
            var hip = pivot + tilt * BirdFacing * ((seat.SaddleLocal + new Vector3(0f, SeatLift, 0f)) * BirdScale);
            var body = tilt * Quaternion.Euler(LeanDegrees, 0f, 0f);
            var hipsLocal = new Vector3(0f, StandingHipHeight, 0f);
            if (seat.PoseHandler != null)
            {
                // 뼈 자세를 읽고 쓰는 동안만 모델을 기준 자리(원점, 회전 없음)에 둔다. 사람형 자세의 몸통 값은 모델의 자리·기울기를
                // 섞어 읽으므로, 기울인 채 읽고 쓰면 프레임마다 어긋남이 쌓여 달아나거나(판에서 수백만 m) 뒤로 젖혀졌다.
                seat.Model.localPosition = Vector3.zero;
                seat.Model.localRotation = Quaternion.identity;
                seat.PoseHandler.GetHumanPose(ref seat.PoseBuffer);
                RidePose.Apply(seat.PoseBuffer.muscles);
                seat.PoseHandler.SetHumanPose(ref seat.PoseBuffer);
                var measured = seat.Hips != null ? seat.Model.InverseTransformPoint(seat.Hips.position) : hipsLocal;
                if (float.IsFinite(measured.x) && float.IsFinite(measured.y) && float.IsFinite(measured.z))
                {
                    hipsLocal = measured;
                }
            }
            seat.Model.localRotation = body * seat.RestRotation;
            seat.Model.localPosition = hip - seat.Model.localRotation * Vector3.Scale(seat.Model.localScale, hipsLocal);
            if (seat.Bird != null)
            {
                StretchRein(seat.ReinL, seat.HandL, seat.Bird.TransformPoint(ReinAnchor));
                StretchRein(seat.ReinR, seat.HandR, seat.Bird.TransformPoint(new Vector3(ReinAnchor.x, ReinAnchor.y, -ReinAnchor.z)));
            }

            // 날개 — 오를 때 빠르게, 평소 느리게 퍼덕인다.
            seat.WingPhase += dt * (seat.SmoothVy > 1f ? 24f : 9f);
            float wing = Mathf.Sin(seat.WingPhase) * 28f;
            if (seat.WingL != null) seat.WingL.localRotation = seat.WingLRest * Quaternion.Euler(0f, 0f, wing);
            if (seat.WingR != null) seat.WingR.localRotation = seat.WingRRest * Quaternion.Euler(0f, 0f, wing);
        }

        // 내 새의 시뮬 기울기를 그리는 시각(위치 보간과 같은 한 틱 뒤)에서 두 틱 사이로 보간한다. 저장된 틱이 없으면 지금 값.
        private float SimTiltAtRender(GameFramework.World.Entity entity, FlappyHeadShape headShape)
        {
            if (world is FlappyWorld flappy)
            {
                double secondsPerTick = renderClock.SecondsPerTick;
                if (secondsPerTick > 0d)
                {
                    double renderTick = renderClock.TimeFor(entity.Id) / secondsPerTick - 1d;
                    long lower = (long)System.Math.Floor(renderTick);
                    if (flappy.TryGetSavedState(lower, entity.Id, out var a) && flappy.TryGetSavedState(lower + 1, entity.Id, out var b))
                    {
                        return Mathf.Lerp(a.HeadTilt, b.HeadTilt, (float)(renderTick - lower));
                    }
                }
            }
            return headShape.TiltDegrees;
        }

        // 고삐 한 가닥 — 새의 자식이라 새와 함께 사라지고 기절색도 같이 입는다. 손이 없는 몸이면 숨긴다.
        private static Transform MakeRein(Transform bird, Material leather)
        {
            var rein = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rein.name = "Rein";
            Object.DestroyImmediate(rein.GetComponent<Collider>());
            if (leather != null)
            {
                rein.GetComponent<Renderer>().sharedMaterial = leather;
            }
            rein.transform.SetParent(bird, false);
            return rein.transform;
        }

        // 원기둥(높이 2, 가운데 원점)을 손 → 새 목 사이로 늘린다. 아래 끝이 손에 닿는다.
        private static void StretchRein(Transform rein, Transform hand, Vector3 anchor)
        {
            if (rein == null)
            {
                return;
            }
            rein.gameObject.SetActive(hand != null);
            if (hand == null)
            {
                return;
            }
            var span = anchor - hand.position;
            float scale = rein.parent.lossyScale.x;
            rein.position = (hand.position + anchor) * 0.5f;
            rein.up = span.normalized;
            rein.localScale = new Vector3(ReinRadius * 2f, span.magnitude * 0.5f, ReinRadius * 2f) / scale;
        }

        public void Dispose()
        {
            foreach (var pair in seats)
            {
                Release(pair.Value);
                if (pair.Value.Bird == null)
                {
                    continue;
                }
                //  바로 지운다 — 다음 줄에서 에셋을 놓으면 미뤄진 Destroy 사이 한 프레임 동안 메시·재질이 빠진다.
                Object.DestroyImmediate(pair.Value.Bird.gameObject);
            }
            seats.Clear();
            assets.ReleaseAll();
        }

        /// <summary>새 등에 걸터앉은 자세 — 사람형 뼈대 근육값(-1~1, 0이 기본 자세). 앉기 애니메이션 클립이 없어 매 프레임 덮어쓴다.</summary>
        private static class RidePose
        {
            private static readonly (string Muscle, float Value)[] Values =
            {
                // 이 치비 뼈대는 허벅지 앞뒤 값이 음수일 때 앞으로 든다(양수면 뒤로 — 무릎 꿇은 자세가 된다).
                ("Left Upper Leg Front-Back", -1f), ("Right Upper Leg Front-Back", -1f),     // 허벅지를 앞으로 — 새를 걸터앉음
                ("Left Upper Leg In-Out", 1f), ("Right Upper Leg In-Out", 1f),               // 새 몸통을 끼고 벌림
                ("Left Lower Leg Stretch", -0.6f), ("Right Lower Leg Stretch", -0.6f),       // 무릎 접기
                ("Left Shoulder Down-Up", 0.3f), ("Right Shoulder Down-Up", 0.3f),
                ("Left Arm Down-Up", -0.3f), ("Right Arm Down-Up", -0.3f),
                ("Left Arm Front-Back", -0.7f), ("Right Arm Front-Back", -0.7f),             // 팔을 앞으로 — 고삐를 쥠
                ("Left Forearm Stretch", 0.4f), ("Right Forearm Stretch", 0.4f),
                ("Neck Nod Down-Up", 0.5f), ("Head Nod Down-Up", 0.5f),                      // 숙인 몸에서 고개를 들어 앞을 본다
            };
            private static int[] indices;

            public static void Apply(float[] muscles)
            {
                if (indices == null)
                {
                    indices = new int[Values.Length];
                    for (int i = 0; i < Values.Length; i++)
                    {
                        indices[i] = System.Array.IndexOf(HumanTrait.MuscleName, Values[i].Muscle);
                    }
                }
                for (int i = 0; i < Values.Length; i++)
                {
                    if (indices[i] >= 0 && indices[i] < muscles.Length)
                    {
                        muscles[indices[i]] = Values[i].Value;
                    }
                }
            }
        }
    }
}
