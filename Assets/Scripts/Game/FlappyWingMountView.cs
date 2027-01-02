using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 치비 밑에 날개 탈것(새)을 붙이고 치비를 태운다 — 둥근 새면 등에 엎드려 손바닥으로 짚고(<see cref="FlappyRoundMountPose"/>),
    /// 뼈대 없는 옛 새(대체 새)면 등에 걸터앉는다. 새는 그림일 뿐이다 —
    /// 판정은 시뮬의 공(지름 0.9 m)이 하고, 여기서는 위치를 하나도 바꾸지 않는다(회전·자리만 그림 안에서).
    /// <para>뿌리(visual)는 보간기가 매 프레임 덮어쓰므로 건드리지 않는다. 새는 뿌리의 자식, 기수는 뿌리 아래
    /// 모델 자식(<see cref="ChibiRig.ModelChildName"/>)만 옮긴다(<see cref="MountedHorseView"/>와 같은 방식).
    /// 다른 점은 새를 비동기로 불러온다는 것 — 새가 붙기 전에는 치비를 숨긴다. 못 불러오면 옛 새로, 그것도 안 되면 새 없이 보인다.</para>
    /// <para>코스튬도 여기서 입힌다(다른 모드의 *ChibiView가 하는 일) — 새보다 먼저 입혀야 기절색 목록에 코스튬이 같이 잡힌다.</para>
    /// </summary>
    public class FlappyWingMountView : ILateTickable, System.IDisposable
    {
        //  옛 새(안장 있음) 자리 — 안장 위에 걸터앉아 다리로 새를 낀다. 둥근 새는 FlappyRoundMountPose가 정한다.
        public const float BirdScale = 0.9f;
        public const float RiderScale = 0.8f;
        public const float LeanDegrees = 30f;     // 앞으로 숙임
        public const float SeatLift = 0.06f;      // 안장 자리보다 엉덩이를 올리는 높이(새 원래 크기 기준) — 몸통이 등 위로 드러나게
        private const float StandingHipHeight = 0.40f;   // 사람형 뼈대가 없는 몸이면 서 있는 치비의 엉덩이 높이로(원래 크기 기준)
        /// <summary>엎드린 기수의 머리카락 꼭대기가 판정 공 꼭대기보다 높은 만큼(덮음 시험에서 잰 0.56 − 0.45). 기절 별이 이 높이를 돈다.</summary>
        public const float HeadTopAboveBall = 0.11f;
        /// <summary>대체 새에 걸터앉은 기수의 머리카락 꼭대기 — 엎드린 것보다 훨씬 높다(시험에서 잰 값).</summary>
        public const float SeatedHeadTopAboveBall = 0.73f;
        //  머리카락 꼭대기 후보(몸의 정수리 자리 HatAnchor 기준, 위 = +Y). 기울기마다 가장 높은 점이 달라서, 엎드림·걸터앉기
        //  ±25°에서 실제로 꼭대기였던 점들을 잰 값이다. 매 프레임 이 중 가장 높은 것을 쓴다 — 뼈를 따라가므로 기울기·뿌리 크기·
        //  외형 교체에도 그림과 맞는다. 정수리 자리 기준이라 몸마다 머리 뼈 길이가 달라도 된다(ChibiHeadSpots와 같은 이유).
        //  머리 모양이 다른 두 캐릭터는 점도 따로 둔다 — 합치면 낮은 쪽이 최대 4 cm 뜬다.
        private static readonly Vector3[] BoyCrownPoints =
        {
            new Vector3(-0.0488f, -0.0461f, 0.1107f),
            new Vector3(0.0383f, -0.0799f, -0.0959f),
            new Vector3(0.0957f, -0.0106f, 0.0518f),
            new Vector3(-0.1054f, -0.0338f, -0.0376f),
            new Vector3(-0.0177f, 0.0375f, -0.0136f),
            new Vector3(0.0963f, -0.0186f, -0.0342f),
            new Vector3(-0.0265f, -0.0442f, -0.1008f),
            new Vector3(0.0420f, -0.0473f, 0.1051f),
            new Vector3(-0.1222f, -0.0716f, 0.0059f),
            new Vector3(0.0273f, 0.0264f, 0.0297f),
            new Vector3(0.1224f, -0.0705f, 0.0109f),
            new Vector3(-0.0503f, 0.0062f, -0.0520f),
            new Vector3(0.0477f, 0.0202f, -0.0263f),
            new Vector3(-0.0679f, -0.0346f, 0.0818f),
            new Vector3(-0.0154f, -0.0302f, 0.1049f),
            new Vector3(-0.0451f, -0.0243f, 0.0942f),
            new Vector3(-0.0384f, 0.0301f, -0.0157f),
            new Vector3(0.0464f, 0.0253f, 0.0189f),
            new Vector3(-0.0658f, -0.0456f, 0.0973f),
            new Vector3(0.0550f, -0.0523f, -0.0787f),
            new Vector3(0.0275f, 0.0234f, -0.0320f),
            new Vector3(-0.0259f, -0.0401f, 0.1125f),
            new Vector3(0.0206f, -0.0331f, 0.1032f),
            new Vector3(-0.0298f, 0.0332f, -0.0225f),
            new Vector3(-0.0229f, 0.0366f, -0.0078f),
            new Vector3(0.0613f, -0.0684f, -0.0814f),
        };
        private static readonly Vector3[] GirlCrownPoints =
        {
            new Vector3(0.1173f, -0.0877f, 0.0218f),
            new Vector3(-0.1176f, -0.1244f, -0.0412f),
            new Vector3(0.0147f, 0.0275f, 0.0324f),
            new Vector3(0.0382f, -0.1172f, -0.0917f),
            new Vector3(-0.1022f, -0.1257f, 0.0535f),
            new Vector3(-0.0031f, -0.0731f, 0.1008f),
            new Vector3(0.0517f, 0.0097f, 0.0653f),
            new Vector3(-0.1055f, -0.0733f, 0.0213f),
            new Vector3(-0.0049f, -0.0387f, -0.0530f),
            new Vector3(0.1045f, -0.1257f, -0.0510f),
            new Vector3(-0.0181f, -0.1314f, -0.1019f),
            new Vector3(0.0533f, -0.0451f, -0.0394f),
            new Vector3(-0.0502f, -0.0560f, 0.0745f),
            new Vector3(-0.0071f, 0.0146f, 0.0084f),
            new Vector3(-0.0791f, -0.1298f, -0.0804f),
            new Vector3(0.0367f, 0.0203f, 0.0255f),
            new Vector3(0.0991f, -0.0948f, 0.0593f),
            new Vector3(0.0129f, 0.0229f, 0.0086f),
            new Vector3(0.1099f, -0.0775f, -0.0001f),
            new Vector3(0.0304f, -0.0641f, 0.0960f),
            new Vector3(-0.0496f, -0.0517f, -0.0394f),
            new Vector3(0.0266f, 0.0181f, 0.0565f),
            new Vector3(-0.0619f, -0.0364f, 0.0432f),
            new Vector3(-0.1208f, -0.1271f, 0.0195f),
            new Vector3(0.0095f, -0.0478f, -0.0608f),
            new Vector3(0.0335f, 0.0248f, 0.0395f),
            new Vector3(-0.0016f, 0.0221f, 0.0245f),
            new Vector3(0.0020f, 0.0197f, 0.0390f),
            new Vector3(-0.1077f, -0.1132f, -0.0469f),
            new Vector3(0.0929f, -0.1146f, -0.0580f),
            new Vector3(0.0504f, 0.0130f, 0.0435f),
            new Vector3(-0.0998f, -0.0805f, 0.0377f),
            new Vector3(0.0243f, 0.0263f, 0.0207f),
            new Vector3(0.0694f, -0.0800f, 0.0790f),
            new Vector3(-0.0061f, -0.0569f, 0.0939f),
            new Vector3(-0.1106f, -0.1344f, 0.0473f),
            new Vector3(0.0378f, 0.0200f, 0.0552f),
            new Vector3(0.0547f, -0.1024f, -0.0768f),
            new Vector3(0.0065f, 0.0262f, 0.0217f),
            new Vector3(-0.1108f, -0.1234f, -0.0510f),
            new Vector3(0.1157f, -0.0856f, 0.0069f),
            new Vector3(0.0404f, 0.0106f, 0.0659f),
        };
        public const string MountName = "WingMount";
        //  날개가 쉼 자세에서 벌어지는 최대 각. 위로는 조금만 — 더 올리면 날개 끝이 판정 원 밖으로 25% 넘게 나간다(10°에서 25%).
        internal const float WingUp = 8f;
        //  아래로 더 내리면 가까운 날개가 기수 얼굴을 가린다.
        internal const float WingDown = 11f;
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
            public bool Round;   // 뼈대 있는 둥근 새 — 엎드려 탄다
            public float PrevY;
            public bool HasPrevY;
            public float SmoothVy;
            public float Tilt;
            public float WingPhase;
            public HumanPoseHandler PoseHandler;   // 앉은 자세를 뼈에 덮어쓴다. 사람형 뼈대가 아니면 없다
            public HumanPose PoseBuffer;
            public Animator Animator;
            public Transform Hips;
            public FlappyMountHead Head;
            public Transform GirlHair;   // 켜져 있으면 소녀 — 머리 꼭대기 점을 고른다
            public Transform Bump;   // 바위에 맞아 솟은 혹
            public Transform Crown;   // 몸의 정수리 자리. 없는 몸이면 머리 높이를 자세별 고정값으로
        }

        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.World.IWorld world;
        private readonly EntityRenderClock renderClock;
        private readonly CosmeticCatalog catalog;
        private readonly AppearanceCatalog appearanceCatalog;
        private readonly FlappyConfig config;
        private readonly IWingMountAssets assets;
        private readonly FlappyCrashReactions crashes;
        private Material bumpMaterial;

        private readonly Dictionary<string, Seat> seats = new Dictionary<string, Seat>();
        private readonly List<string> scratch = new List<string>();
        private int livePoseHandlers;

        /// <summary>살아 있는 자세 핸들러 수(네이티브 자원) — 시험이 누수를 본다.</summary>
        public int LivePoseHandlers => livePoseHandlers;

        public FlappyWingMountView(ActorRegistry actorRegistry, GameFramework.World.EntityRegistry entityRegistry,
                                   GameFramework.World.IWorld world, EntityRenderClock renderClock,
                                   CosmeticCatalog catalog, AppearanceCatalog appearanceCatalog, FlappyConfig config,
                                   IWingMountAssets assets, FlappyCrashReactions crashes)
        {
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.world = world;
            this.renderClock = renderClock;
            this.catalog = catalog;
            this.appearanceCatalog = appearanceCatalog;
            this.config = config;
            this.assets = assets;
            this.crashes = crashes;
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
                ChibiDresser.Dress(visual, null, entity.Get<PlayerLook>(), catalog, appearanceCatalog);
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
                seat.Animator = animator;
                seat.Hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                seat.GirlHair = ChibiBodyStyles.PartOf(animator.gameObject, "Hair", ChibiBodyStyle.Girl);
                seat.Crown = headBone != null ? headBone.Find(ChibiHeadSpots.HatAnchorName) : null;
            }
            //  별·내 새 화살표가 기수 머리 꼭대기에 맞춘다 — 새를 둘 다 못 불러와도 걸터앉은 자세라 그 높이.
            if (seat.Visual.TryGetComponent<FlappyMountHead>(out var head) == false)
            {
                head = seat.Visual.AddComponent<FlappyMountHead>();
            }
            head.TopAboveBall = seat.Round ? HeadTopAboveBall : SeatedHeadTopAboveBall;
            seat.Head = head;
            seat.Model.gameObject.SetActive(true);
            // 새·코스튬 렌더러가 늘었다 — 기절색·깜빡임이 전부에 걸리게 다시 모은다.
            var appearance = actor.GetComponent<StunAppearance>();
            if (appearance != null)
            {
                // 둥근 새는 몸짓·표정·별로 기절을 보여 준다 — 잿빛을 덮으면 표정이 안 보인다.
                appearance.KeepColorsWhileStunned = seat.Round;
                appearance.InvalidateRenderers();
            }
            return true;
        }

        private void Attach(Seat seat, GameObject prefab)
        {
            var bird = Object.Instantiate(prefab, seat.Visual.transform, false).transform;
            bird.name = MountName;
            bird.localPosition = new Vector3(0f, config.BodyRadius, 0f);
            bird.localScale = Vector3.one * BirdScale;
            seat.Bird = bird;
            // 둥근 새는 뼈대가 있다(날개 뼈 = 렌더러 없는 WingL). 옛 플래피 새·안장 새는 메시뿐이라 옛 걸터앉기로 간다.
            seat.Round = Bone(bird, "WingL") != null;
            seat.WingL = Bone(bird, "WingL") ?? bird.Find("WingL");
            seat.WingR = Bone(bird, "WingR") ?? bird.Find("WingR");
            seat.WingLRest = seat.WingL != null ? seat.WingL.localRotation : Quaternion.identity;
            seat.WingRRest = seat.WingR != null ? seat.WingR.localRotation : Quaternion.identity;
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
            // 내 새는 시뮬 속도로 — 그린 높이는 보정 때 몇 cm씩 튀어 부리·날개 박자가 따라 튄다. 남의 새는 시뮬 속도가 없어 그린 높이로.
            float vy = entity.Has<GameFramework.World.Simulated>() ? SimVyAtRender(entity, seat.SmoothVy) : seat.SmoothVy;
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
                float targetTilt = still ? 0f : FlappyRiderPose.TiltDegrees(vy, config.FlapImpulse, config.MaxFallSpeed);
                seat.Tilt = FlappyTilt.Step(seat.Tilt, targetTilt, dt);
            }

            // 아래 계산은 "치비가 보는 쪽(+z)이 앞"인 틀에서 한다. 그 틀을 월드에서 진행 방향(+x)으로 돌리고, 뿌리의 회전을
            // 되돌려 뿌리 기준 값으로 쓴다 — 뿌리가 어느 쪽을 보든 새와 기수는 늘 진행 방향을 본다.
            var frame = Quaternion.Inverse(seat.Visual.transform.rotation) * RaceFrame;
            var pivot = new Vector3(0f, config.BodyRadius, 0f);
            if (seat.Round)
            {
                bool crashed = crashes.TryGet(entity.Id, out var kind, out var side, out float elapsed);
                var crash = crashed ? FlappyCrashPose.At(kind, side, elapsed, config.StunTime) : FlappyCrashPose.Rest;
                var center = seat.Visual.transform.TransformPoint(pivot);
                if (seat.Bird != null)
                {
                    FlappyRoundMountPose.PlaceBird(seat.Bird, center, seat.Tilt, crash);
                }
                FlappyRoundMountPose.PoseRider(seat.Model, seat.RestScale, seat.PoseHandler, ref seat.PoseBuffer,
                                               seat.Animator, center, seat.Tilt, crash);
                ShowBump(seat, crash.Bump);
                if (crashed)
                {
                    SetWings(seat, 0f);
                    return;   // 머리 높이는 부딪히기 전 값 그대로 — 별이 몸을 따라 널뛰지 않게
                }
                Flap(seat, vy, dt);
                UpdateHeadTop(seat);
                return;
            }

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
            Flap(seat, vy, dt);
            UpdateHeadTop(seat);
        }

        // 별·화살표는 "뿌리 + 공 지름"(뿌리 크기 안 곱함) 위에 이 값을 더해 찍는다 — 같은 기준으로 잰다.
        private void UpdateHeadTop(Seat seat)
        {
            if (seat.Head == null)
            {
                return;
            }
            if (seat.Crown == null)
            {
                seat.Head.TopAboveBall = seat.Round ? HeadTopAboveBall : SeatedHeadTopAboveBall;
                return;
            }
            float top = float.MinValue;
            bool girl = seat.GirlHair != null && seat.GirlHair.gameObject.activeSelf;
            foreach (var p in girl ? GirlCrownPoints : BoyCrownPoints)
            {
                top = Mathf.Max(top, seat.Crown.TransformPoint(p).y);
            }
            seat.Head.TopAboveBall = top - (seat.Visual.transform.position.y + 2f * config.BodyRadius);
        }

        // 날개 — 오를 때 빠르게, 평소 느리게 퍼덕인다.
        private static void Flap(Seat seat, float vy, float dt)
        {
            seat.WingPhase += dt * (vy > 1f ? 24f : 9f);
            float s = Mathf.Sin(seat.WingPhase);
            SetWings(seat, s > 0f ? s * WingUp : s * WingDown);
        }

        private static void SetWings(Seat seat, float wing)
        {
            if (seat.WingL != null) seat.WingL.localRotation = seat.WingLRest * Quaternion.Euler(0f, 0f, wing);
            if (seat.WingR != null) seat.WingR.localRotation = seat.WingRRest * Quaternion.Euler(0f, 0f, wing);
        }

        // 혹은 기수 머리 꼭대기에 솟는다. 처음 필요할 때 만든다.
        private void ShowBump(Seat seat, float size)
        {
            bool show = size > 0.01f && seat.Crown != null;
            if (show == false)
            {
                if (seat.Bump != null) seat.Bump.gameObject.SetActive(false);
                return;
            }
            if (seat.Bump == null)
            {
                seat.Bump = MakeBump(seat.Crown);
            }
            seat.Bump.gameObject.SetActive(true);
            seat.Bump.localPosition = new Vector3(0f, -0.01f + 0.03f * size, 0f);
            seat.Bump.localScale = new Vector3(0.18f, 0.24f, 0.18f) * size;
        }

        private Transform MakeBump(Transform crown)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "CrashBump";
            Object.DestroyImmediate(go.GetComponent<Collider>());   // 바로 지운다 — 한 프레임이라도 판정에 끼지 않게
            go.AddComponent<StunAppearanceIgnore>();
            if (bumpMaterial == null)
            {
                bumpMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "FlappyCrashBump", color = new Color(1f, 0.5f, 0.55f) };
            }
            go.GetComponent<Renderer>().sharedMaterial = bumpMaterial;
            go.transform.SetParent(crown, false);
            return go.transform;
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

        private float SimVyAtRender(GameFramework.World.Entity entity, float fallback) => SimVyAtRender(world, renderClock, entity, fallback);

        /// <summary>내 새의 시뮬 세로 속도를 그리는 시각(위치 보간과 같은 한 틱 뒤)에서 두 틱 사이로 보간한다. 저장된 틱이 없으면 최신 값.
        /// 표정(<see cref="FlappyMountFaceView"/>)도 같은 값을 쓴다.</summary>
        internal static float SimVyAtRender(GameFramework.World.IWorld world, EntityRenderClock renderClock, GameFramework.World.Entity entity, float fallback)
        {
            double secondsPerTick = renderClock.SecondsPerTick;
            if (secondsPerTick > 0d)
            {
                double renderTick = renderClock.TimeFor(entity.Id) / secondsPerTick - 1d;
                long lower = (long)System.Math.Floor(renderTick);
                if (world.TryGetSavedMotion(lower, entity.Id, out var a) && world.TryGetSavedMotion(lower + 1, entity.Id, out var b))
                {
                    return Mathf.Lerp(a.Velocity.Y, b.Velocity.Y, (float)(renderTick - lower));
                }
            }
            var velocity = entity.Get<GameFramework.World.Velocity>();
            return velocity != null ? velocity.Linear.Y : fallback;
        }

        // 둥근 새는 날개 메시와 뼈가 같은 이름이다. 메시를 돌리면 뼈대와 어긋나므로 렌더러 없는 쪽(뼈)을 찾는다.
        private static Transform Bone(Transform bird, string name)
        {
            foreach (var t in bird.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name && t.GetComponent<Renderer>() == null)
                {
                    return t;
                }
            }
            return null;
        }

        public void Dispose()
        {
            foreach (var pair in seats)
            {
                Release(pair.Value);
                if (pair.Value.Bump != null)
                {
                    Object.DestroyImmediate(pair.Value.Bump.gameObject);
                }
                if (pair.Value.Bird == null)
                {
                    continue;
                }
                //  바로 지운다 — 다음 줄에서 에셋을 놓으면 미뤄진 Destroy 사이 한 프레임 동안 메시·재질이 빠진다.
                Object.DestroyImmediate(pair.Value.Bird.gameObject);
            }
            seats.Clear();
            if (bumpMaterial != null)
            {
                Object.DestroyImmediate(bumpMaterial);
            }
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
