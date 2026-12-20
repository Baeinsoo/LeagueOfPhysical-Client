using GameFramework;
using UnityEngine;
using VContainer;

namespace LOP
{
    /// <summary>
    /// 자세(낙하/다이브/패러세일)를 몸의 기울기로 보여 준다. 속도만 바뀌면 화면에서는 아무 일도
    /// 일어나지 않는 것처럼 보이므로, 실루엣이 달라져야 무슨 자세인지 읽힌다.
    ///
    /// <b>뿌리가 아니라 치비 Model 자식을 기울인다:</b> 뿌리는 매 프레임 보간기가 월드 자세째로 덮어쓰고,
    /// 이름표·폭풍 효과·순위 HUD가 뿌리 위치를 읽는다. 뿌리를 옮기면 그것들이 자세마다 0.7~1.4m씩 튄다.
    /// Model은 아무도 안 덮으므로 쉬는 자세 위에 매 프레임 기울기를 새로 얹으면 된다(카드 러시·플래피와 같은 방식).
    /// Model 자식이 없는 몸(치비가 아닌 옛 몸)은 기울이지 않는다.
    /// </summary>
    [DefaultExecutionOrder(3050)]   // 보간기(0) 뒤, 월드공간 UI(3100) 앞
    public class PostureTiltView : MonoBehaviour, ICleanup
    {
        // 기울기가 붙는 속도(초당 도). 자세는 즉시 바뀌어도 몸은 따라가는 데 시간이 걸리는 게
        // 자연스럽고, 입력이 튈 때 몸이 덜덜거리는 것도 막는다. 낙하(90°)↔다이브(165°)가 0.15초쯤.
        private const float PitchDegreesPerSecond = 500f;

        [Inject] private GameFramework.World.EntityRegistry entityRegistry;

        private string entityId;
        private LOPEntityView view;

        private Transform model;
        private Vector3 restPosition;
        private Quaternion restRotation;
        private Vector3 restScale;

        /// <summary>지금 몸에 얹은 기울기(도). 뿌리의 자식으로 몸에 붙는 것(패러세일 글라이더)이 같은 각을 따라간다.</summary>
        public float CurrentPitch { get; internal set; }

        /// <summary>쓰러짐 장면이 매 프레임 넣는 Model 위치 덧셈(부모 공간). Model 자세는 이 뷰만 쓰므로 순서를 다툴 일이 없다.</summary>
        public Vector3 DownedOffset { get; set; }

        /// <summary>쓰러짐 장면이 넣는 Model 크기 곱(쉬는 크기 기준).</summary>
        public Vector3 DownedScale { get; set; } = Vector3.one;

        /// <summary>Model에 지금 실제로 걸려 있는 <see cref="DownedScale"/> — 몸을 잴 때 걷어 내는 값.</summary>
        public Vector3 AppliedDownedScale { get; private set; } = Vector3.one;

        /// <summary><see cref="AppliedModel"/>의 쉬는 자세(기울기·연출 배율을 걷어 낸 것) — 쓰러질 때 키를 이 자세로 잰다.</summary>
        public (Vector3 position, Quaternion rotation, Vector3 scale) RestPose => (restPosition, restRotation, restScale);

        /// <summary>그 배율을 건 Model — 그림이 바뀐 직후엔 지금 Model과 다르다.</summary>
        public Transform AppliedModel { get; private set; }

        /// <summary>
        /// 쓰러짐 장면의 그림 시간(진행률). 몸은 이 시간이 *앞으로 간 만큼만* 똑바로 돈다 — 쾅 컷에서 그림이 멈추면 몸도 멈추고,
        /// 서버 보정으로 장면이 뒤로 가도 다시 기울지 않는다. 장면이 안 넣으면 0에 머물러 몸도 그 자리에 있는다.
        /// </summary>
        public float DownedScene { get; set; }

        /// <summary>이 그림 시간부터는 천천히 일어선다 — 장면이 원인별로 넣는다. 기본은 끝까지 빠르게.</summary>
        public float DownedSlowFrom { get; set; } = float.PositiveInfinity;

        /// <summary>쓰러짐 장면이 넣는 Model 회전(부모 공간, 기울기 앞에 곱한다) — 종잇장이 넘어지는 것 등.</summary>
        public Quaternion DownedRotation { get; set; } = Quaternion.identity;

        public void SetEntityId(string entityId)
        {
            this.entityId = entityId;
        }

        public void Cleanup()
        {
            freeze.Release();
            RestoreModel();
            entityId = null;
            CurrentPitch = 0f;
            DownedOffset = Vector3.zero;
            DownedScale = Vector3.one;
            DownedRotation = Quaternion.identity;
            DownedScene = 0f;
            DownedSlowFrom = float.PositiveInfinity;
            lastDownedScene = 0f;
        }

        private void LateUpdate()
        {
            if (entityId == null)
            {
                return;
            }

            if (view == null)
            {
                view = GetComponent<LOPEntityView>();
            }

            var worldEntity = entityRegistry.Get(entityId);
            var posture = worldEntity?.Get<Posture>();
            if (posture == null)
            {
                return;   // 자세 개념이 없는 게임 모드 — Model은 다른 모드 연출(플래피·넉백 등) 몫이니 손대지 않는다
            }

            GameObject visual = view != null ? view.visualGameObject : null;
            Transform current = visual != null ? visual.transform.Find(ChibiRig.ModelChildName) : null;
            if (current != model)
            {
                RestoreModel();
                model = current;
                if (model != null)
                {
                    restPosition = model.localPosition;
                    restRotation = model.localRotation;
                    restScale = model.localScale;
                }
            }
            if (model == null)
            {
                return;
            }

            // 기울기는 *자세 중인* 몸의 연출이다 — 걷거나 그냥 떨어지는 중이면 똑바로 선다(SkydivePoseTilt).
            //  쓰러져 있는 동안은 기울이지 않는다 — 납작한 몸이 비스듬히 박히면 이상하다(SkydiveDownedView가 그 위에 장면을 얹는다).
            bool downed = worldEntity.Has<SkydiveDowned>();
            //  남의 몸이 치명 속도로 닿아 서버 반죽을 기다리는 동안은 닿은 자세 그대로 동작을 멈춘다 — 걷기 동작으로 일어서면 "섰다가 쓰러짐"이 된다(스펙 §8.6).
            bool held = downed == false && worldEntity.Has<SkydiveLandingHold>();
            float targetPitch = downed ? 0f : SkydivePoseTilt.TargetPitch(
                worldEntity.Get<MotionState>()?.Value ?? SkydiveMotionState.Walking, posture.Gliding, posture.Axis);
            if (downed)
            {
                CurrentPitch = DownedPitch(CurrentPitch, lastDownedScene, DownedScene, DownedSlowFrom);
                lastDownedScene = DownedScene;
            }
            else
            {
                CurrentPitch = StepPitch(CurrentPitch, targetPitch, held, Time.deltaTime);
                lastDownedScene = 0f;
            }
            freeze.Set(ChibiRig.AnimatorOf(visual), held);

            SkydivePoseTilt.ModelPose(CurrentPitch, restPosition, restRotation, out var position, out var rotation);
            model.SetLocalPositionAndRotation(position + DownedOffset, DownedRotation * rotation);
            Vector3 squash = SquashWhileTurning(DownedScale, CurrentPitch, downed);
            model.localScale = Vector3.Scale(restScale, squash);
            AppliedDownedScale = squash;
            AppliedModel = model;
        }

        private readonly AnimatorFreeze freeze = new AnimatorFreeze();
        private float lastDownedScene;

        /// <summary>
        /// 쓰러짐 장면의 눌림을 몸이 똑바로 선 만큼만 건다 — 눌림은 몸 그림 축으로 걸려서, 기운 몸을 누르면 엉뚱한 쪽으로 늘어난다.
        /// 90도 이상 기울면 안 누르고, 똑바로 서면 장면 그대로. 쓰러지지 않은 몸의 눌림(엉덩방아)은 건드리지 않는다.
        /// </summary>
        internal static Vector3 SquashWhileTurning(Vector3 downedScale, float pitch, bool downed)
            => downed ? Vector3.Lerp(Vector3.one, downedScale, 1f - Mathf.Clamp01(Mathf.Abs(pitch) / 90f)) : downedScale;

        /// <summary>쓰러진 몸이 그림 시간 1(≈1초)에 도는 각 — 다이브(165도)도 0.1초 안에, 눌리는 순간과 겹치게.</summary>
        private const float DownedPitchDegreesPerScene = 2000f;

        /// <summary>천천히 일어설 때의 빠르기 — 셔터 컷 뒤 75도가 약 0.1초.</summary>
        private const float SlowRiseDegreesPerScene = 500f;

        /// <summary>
        /// 쓰러지면 닿은 자세에서 돌며 똑바로 — 한 번에 서면 "떨어짐 → 섬 → 납작"이 보인다. 반죽 장면은 선 몸 기준으로 눌린다.
        /// 그림 시간이 앞으로 간 만큼만 돌고, 뒤로 가면(서버 보정·원인 바뀜) 되감지 않는다.
        /// <paramref name="slowFrom"/> 앞뒤를 나눠 잰다 — 한 프레임이 그 경계를 넘어도 앞부분은 빠르게 돈다.
        /// </summary>
        internal static float DownedPitch(float current, float lastScene, float scene, float slowFrom = float.PositiveInfinity)
        {
            float fast = Mathf.Max(0f, Mathf.Min(scene, slowFrom) - Mathf.Min(lastScene, slowFrom));
            float slow = scene > slowFrom ? Mathf.Max(0f, scene - Mathf.Max(lastScene, slowFrom)) : 0f;   // 경계 없음(무한)에서 무한−무한을 만들지 않게
            return Mathf.MoveTowards(current, 0f, DownedPitchDegreesPerScene * fast + SlowRiseDegreesPerScene * slow);
        }

        internal static float StepPitch(float current, float target, bool held, float deltaTime)
        {
            //  반죽을 기다리며 멈춘 동안은 닿은 자세 그대로 — 다이브 자세여도 머리끝만 땅에 0.2m 들어간다(두 클라 측정).
            if (held)
            {
                return current;
            }
            return Mathf.MoveTowards(current, target, PitchDegreesPerSecond * deltaTime);
        }

        /// <summary>멈춘 동안 애니메이터를 세운다 — 원래 빠르기를 기억해 풀 때 되돌린다.</summary>
        internal sealed class AnimatorFreeze
        {
            private Animator frozen;
            private float speed;

            public void Set(Animator animator, bool hold)
            {
                if (frozen != null && (hold == false || frozen != animator))
                {
                    Release();
                }
                if (hold && animator != null && frozen == null)
                {
                    frozen = animator;
                    speed = animator.speed;
                    animator.speed = 0f;
                }
            }

            public void Release()
            {
                if (frozen != null)
                {
                    frozen.speed = speed;
                }
                frozen = null;
            }
        }

        //  풀에 돌아가거나 몸이 바뀌면 Model을 쉬는 자세로 되돌린다 — 다른 모드에서 기운 채 재사용되지 않게.
        private void RestoreModel()
        {
            if (model != null)
            {
                model.SetLocalPositionAndRotation(restPosition, restRotation);
                model.localScale = restScale;
            }
            AppliedDownedScale = Vector3.one;
            AppliedModel = null;
            model = null;
        }
    }
}
