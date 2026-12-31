using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 절벽 양궁에서 모두의 몸통에 지금 자세(벌어진 발판·춤·추락)를 얹는다. 카메라는 내 보이는 몸을 따라가므로
    /// 내가 움직인 양(<see cref="LocalOffset"/>)를 <see cref="ArcheryShootOffCameraRig"/>가 카메라 중심에서 빼서
    /// 시야는 출렁이지 않는다. 루트(판정 자리)는 건드리지 않고 보이는 몸통(visual)만 움직인다. 자리는 진짜다 — 각자 실제 자리에 선다(<see cref="ArcheryShootOffSeats"/>).
    /// <para>보간기(<see cref="PredictedEntityInterpolator"/>)가 매 프레임 <c>LateUpdate</c>에서 몸통의
    /// <b>월드</b> 위치를 덮어쓰고, 이름표(<see cref="CharacterNameplate"/>)는 그 자리를 읽는다. 그래서 그
    /// 사이에서 얹는다 — 도는 시각은 <see cref="ArcheryShootOffReactionDriver"/>가 잡는다.</para>
    /// </summary>
    public class ArcheryShootOffReactionView : IStartable, System.IDisposable
    {
        private readonly ArcheryCourse course;
        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly IPlayerContext playerContext;
        private readonly ArcheryPlankCast cast;

        private readonly HashSet<string> present = new HashSet<string>();
        private readonly List<string> gone = new List<string>();

        //  지난 프레임에 몸통을 어디에·어떤 회전으로 두었나. 보간기가 이번 프레임에 안 썼으면(샘플이
        //  아직 없을 때) 그대로 남아 있어, 또 얹으면 프레임마다 쌓인다 — 지난번 값을 걷어 내고 다시 얹는다.
        private readonly Dictionary<string, (Transform visual, Vector3 written, Vector3 offset,
                                             Quaternion writtenRotation, Quaternion tilt)> applied =
            new Dictionary<string, (Transform, Vector3, Vector3, Quaternion, Quaternion)>();

        private ArcheryShootOffReactionDriver driver;

        /// <summary>이번 프레임에 내 몸을 제자리에서 옮긴 양(m). 카메라가 이만큼을 빼서 시야를 붙들어 둔다.</summary>
        public Vector3 LocalOffset { get; private set; }

        public ArcheryShootOffReactionView(ArcheryCourse course, ActorRegistry actorRegistry,
                                           GameFramework.World.EntityRegistry entityRegistry,
                                           IPlayerContext playerContext, ArcheryPlankCast cast)
        {
            this.course = course;
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.playerContext = playerContext;
            this.cast = cast;
        }

        public void Start()
        {
            driver = new GameObject(nameof(ArcheryShootOffReactionDriver)).AddComponent<ArcheryShootOffReactionDriver>();
            driver.View = this;
        }

        public void Dispose()
        {
            if (driver != null)
            {
                driver.View = null;
                Object.Destroy(driver.gameObject);
                driver = null;
            }
        }

        /// <summary>그 사람이 서는 자리(발밑). 몸이 떨어지거나 튀어도 그대로다.</summary>
        public bool TryGetSeat(string id, out Vector3 seat)
        {
            bool known = applied.TryGetValue(id, out var last);
            seat = known ? last.written - last.offset : default;
            return known;
        }

        /// <summary>보간기 뒤·이름표 앞에서 매 프레임 한 번.</summary>
        public void Apply()
        {
            if (course.IsShootOff == false)
            {
                return;
            }

            float now = Time.time;
            cast.Refresh(now);
            string me = playerContext.entityId;

            present.Clear();
            LocalOffset = Vector3.zero;
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Has<ArcheryScore>() == false)
                {
                    continue;
                }
                present.Add(entity.Id);
                Vector3 offset = Place(entity.Id);
                if (entity.Id == me)
                {
                    LocalOffset = offset;
                }
            }

            //  나간 사람의 기록은 들고 있을 이유가 없다.
            gone.Clear();
            foreach (var key in applied.Keys)
            {
                if (present.Contains(key) == false)
                {
                    gone.Add(key);
                }
            }
            foreach (var key in gone)
            {
                applied.Remove(key);
            }
        }

        //  지금 자세의 높이와 방향을 보이는 몸통에 얹는다. 옮긴 양을 돌려준다.
        private Vector3 Place(string id)
        {
            if (actorRegistry.TryGet(id, out var actor) == false || actor == null || actor.visualGameObject == null)
            {
                applied.Remove(id);
                return Vector3.zero;
            }

            var visual = actor.visualGameObject.transform;
            Vector3 basePosition = visual.position;
            Quaternion baseRotation = visual.rotation;
            if (applied.TryGetValue(id, out var last) && last.visual == visual)
            {
                if (basePosition == last.written)
                {
                    basePosition -= last.offset;   // 보간기가 이번엔 안 썼다 — 지난번 값을 걷어 낸다
                }
                if (baseRotation == last.writtenRotation)
                {
                    baseRotation *= Quaternion.Inverse(last.tilt);
                }
            }

            cast.TryGet(id, out var pose);
            Vector3 offset = Vector3.up * pose.Lift;
            //  겨누느라 돌아간 몸은 무시하고 과녁을 똑바로 보게 세운다 — 비뚤면 발이 발판에서 벗어난다.
            Quaternion wanted = Quaternion.LookRotation(LaneForward()) * Quaternion.Euler(0f, pose.Yaw, pose.Roll);
            Quaternion tilt = Quaternion.Inverse(baseRotation) * wanted;

            Vector3 written = basePosition + offset;
            Quaternion writtenRotation = baseRotation * tilt;
            visual.position = written;
            visual.rotation = writtenRotation;
            applied[id] = (visual, written, offset, writtenRotation, tilt);
            return offset;
        }

        private Vector3 LaneForward()
        {
            Vector3 forward = course.SharedLane?.Forward ?? Vector3.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
        }
    }
}
