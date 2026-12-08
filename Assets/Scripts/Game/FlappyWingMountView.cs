using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 치비 밑에 날개 탈것(새)을 붙이고, 치비를 경마 기수처럼 새 등에 엎드리게 앉힌다. 새는 그림일 뿐이다 —
    /// 판정은 시뮬의 공(지름 0.9 m)이 하고, 여기서는 위치를 하나도 바꾸지 않는다(회전·자리만 그림 안에서).
    /// <para>뿌리(visual)는 보간기가 매 프레임 덮어쓰므로 건드리지 않는다. 새는 뿌리의 자식, 기수는 뿌리 아래
    /// 모델 자식(<see cref="ChibiRig.ModelChildName"/>)만 옮긴다(<see cref="MountedHorseView"/>와 같은 방식).
    /// 다른 점은 새를 어드레서블로 비동기 로드한다는 것 — 새가 붙기 전에는 치비를 숨긴다.</para>
    /// </summary>
    public class FlappyWingMountView : ILateTickable, System.IDisposable
    {
        //  기수 자리(시안 D — 머리만 공 위로 조금 나온다). 치비는 키 1.5 m에 머리가 절반이라 그대로는 새보다 크다 —
        //  절반으로 줄이고, 엉덩이를 안장 아래로 묻어 다리·몸통이 새 몸통에 가리게 한다.
        public const float RiderScale = 0.5f;
        public const float HipHeight = 0.40f;     // 치비 발에서 엉덩이까지(원래 크기 기준, 실측)
        public const float HipDrop = 0.08f;       // 안장 자리에서 엉덩이를 더 내리는 만큼
        public const float LeanDegrees = 22f;     // 엎드림(앞으로 숙임)
        private static readonly Quaternion BirdFacing = Quaternion.Euler(0f, -90f, 0f);   // 새 +x(앞) → 틀의 +z
        private static readonly Quaternion RaceFrame = Quaternion.Euler(0f, 90f, 0f);     // 틀의 +z → 진행 방향 +x
        private const float TiltSharpness = 18f;
        private const float LeanSharpness = 8f;
        private const float SpeedSharpness = 25f;

        private sealed class Seat
        {
            public GameObject Visual;
            public Transform Model;
            public Vector3 RestPosition;
            public Quaternion RestRotation;
            public Vector3 RestScale;
            public string Address;
            public Transform Bird;
            public Transform WingL, WingR;
            public Quaternion WingLRest, WingRRest;
            public Vector3 SaddleLocal;
            public float PrevY;
            public bool HasPrevY;
            public float SmoothVy;
            public float Tilt;
            public float Lean;
            public float WingPhase;
        }

        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.World.IWorld world;
        private readonly EntityRenderClock renderClock;
        private readonly CosmeticCatalog catalog;
        private readonly FlappyConfig config;

        private readonly Dictionary<string, Seat> seats = new Dictionary<string, Seat>();
        private readonly Dictionary<string, AsyncOperationHandle<GameObject>> loads = new Dictionary<string, AsyncOperationHandle<GameObject>>();
        private readonly List<string> scratch = new List<string>();

        public FlappyWingMountView(ActorRegistry actorRegistry, GameFramework.World.EntityRegistry entityRegistry,
                                   GameFramework.World.IWorld world, EntityRenderClock renderClock,
                                   CosmeticCatalog catalog, FlappyConfig config)
        {
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.world = world;
            this.renderClock = renderClock;
            this.catalog = catalog;
            this.config = config;
        }

        public void LateTick()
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
                seats.Remove(id);
            }

            float dt = Time.deltaTime;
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
                    seat = Dress(visual, entity);
                    seats[actor.entityId] = seat;
                }
                if (seat.Model == null)
                {
                    continue;
                }
                if (seat.Bird == null && TryAttach(seat, actor) == false)
                {
                    continue;
                }
                Pose(seat, entity, dt);
            }
        }

        private Seat Dress(GameObject visual, GameFramework.World.Entity entity)
        {
            var model = visual.transform.Find(ChibiRig.ModelChildName);
            if (model == null)
            {
                Debug.LogWarning("[FlappyWingMountView] 모델 자식이 없는 몸이라 새에 못 태운다: " + visual.name);
            }
            var seat = new Seat
            {
                Visual = visual,
                Model = model,
                RestPosition = model != null ? model.localPosition : Vector3.zero,
                RestRotation = model != null ? model.localRotation : Quaternion.identity,
                RestScale = model != null ? model.localScale : Vector3.one,
                Address = WingMountResolver.AddressFor(entity.Get<PlayerLook>(), catalog),
            };
            if (model == null)
            {
                return seat;
            }
            if (string.IsNullOrEmpty(seat.Address))
            {
                Debug.LogWarning("[FlappyWingMountView] 날개 탈것 칸이 표에 없다 — 새 없이 그린다");
                return seat;
            }
            model.gameObject.SetActive(false);   // 새 없이 치비만 나는 장면을 보이지 않게
            if (loads.ContainsKey(seat.Address) == false)
            {
                loads[seat.Address] = Addressables.LoadAssetAsync<GameObject>(seat.Address);
            }
            return seat;
        }

        // 로드가 끝났으면 새를 붙인다. 아직이면 false(다음 프레임에 다시). 실패하면 새 없이 치비를 보인다.
        private bool TryAttach(Seat seat, LOPActor actor)
        {
            if (string.IsNullOrEmpty(seat.Address))
            {
                return false;
            }
            var handle = loads[seat.Address];
            if (handle.IsDone == false)
            {
                return false;
            }
            if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
            {
                Debug.LogWarning("[FlappyWingMountView] 새를 못 불러왔다: " + seat.Address);
                seat.Model.gameObject.SetActive(true);
                seat.Address = null;
                return false;
            }

            var bird = Object.Instantiate(handle.Result, seat.Visual.transform, false).transform;
            bird.name = "WingMount";
            bird.localPosition = new Vector3(0f, config.BodyRadius, 0f);
            seat.Bird = bird;
            seat.WingL = bird.Find("WingL");
            seat.WingR = bird.Find("WingR");
            seat.WingLRest = seat.WingL != null ? seat.WingL.localRotation : Quaternion.identity;
            seat.WingRRest = seat.WingR != null ? seat.WingR.localRotation : Quaternion.identity;
            var saddle = bird.Find("Saddle");
            seat.SaddleLocal = saddle != null ? saddle.localPosition : new Vector3(-0.12f, 0.40f, 0f);

            seat.Model.localScale = seat.RestScale * RiderScale;
            seat.Model.gameObject.SetActive(true);
            // 새 렌더러가 늘었다 — 기절색·깜빡임이 새에도 걸리게 다시 모은다.
            actor.GetComponent<StunAppearance>()?.InvalidateRenderers();
            return true;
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

            bool beforeStart = renderClock.TickFor(entity.Id) < world.GameplayStartTick;
            bool finished = entity.Get<FinishState>()?.Finished ?? false;
            bool upright = FlappyRiderPose.Upright(beforeStart, finished);
            float targetTilt = upright ? 0f : FlappyRiderPose.TiltDegrees(seat.SmoothVy, config.FlapImpulse, config.MaxFallSpeed);
            float targetLean = upright ? 0f : LeanDegrees;
            seat.Tilt = Mathf.Lerp(seat.Tilt, targetTilt, 1f - Mathf.Exp(-TiltSharpness * dt));
            seat.Lean = Mathf.Lerp(seat.Lean, targetLean, 1f - Mathf.Exp(-LeanSharpness * dt));

            // 아래 계산은 "치비가 보는 쪽(뿌리 +z)이 앞"인 틀에서 한다. 레이스 중엔 뿌리가 돌지 않으므로(+z = 화면 안쪽)
            // 틀째 y로 90° 돌려 진행 방향(+x)을 보게 한다. 시상식처럼 다른 코드가 뿌리를 돌려 두면 치비가 보는 쪽을 따른다.
            var frame = Mathf.Abs(Mathf.DeltaAngle(seat.Visual.transform.eulerAngles.y, 0f)) < 1f ? RaceFrame : Quaternion.identity;
            var pivot = new Vector3(0f, config.BodyRadius, 0f);
            var tilt = frame * Quaternion.Euler(-seat.Tilt, 0f, 0f);   // −x 회전 = 부리가 위로
            seat.Bird.localPosition = pivot;
            seat.Bird.localRotation = tilt * BirdFacing;

            // 엉덩이를 축으로 앞(+z)으로 숙인다.
            var hip = pivot + tilt * BirdFacing * (seat.SaddleLocal + new Vector3(0f, -HipDrop, 0f));
            var body = tilt * Quaternion.Euler(seat.Lean, 0f, 0f);
            seat.Model.localPosition = hip + body * new Vector3(0f, -HipHeight * RiderScale, 0f);
            seat.Model.localRotation = body * seat.RestRotation;

            // 날개 — 오를 때 빠르게, 평소 느리게 퍼덕인다.
            seat.WingPhase += dt * (seat.SmoothVy > 1f ? 24f : 9f);
            float wing = Mathf.Sin(seat.WingPhase) * 28f;
            if (seat.WingL != null) seat.WingL.localRotation = seat.WingLRest * Quaternion.Euler(0f, 0f, wing);
            if (seat.WingR != null) seat.WingR.localRotation = seat.WingRRest * Quaternion.Euler(0f, 0f, wing);
        }

        public void Dispose()
        {
            foreach (var pair in seats)
            {
                if (pair.Value.Bird != null)
                {
                    Object.Destroy(pair.Value.Bird.gameObject);
                }
            }
            seats.Clear();
            foreach (var handle in loads.Values)
            {
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
            }
            loads.Clear();
        }
    }
}
