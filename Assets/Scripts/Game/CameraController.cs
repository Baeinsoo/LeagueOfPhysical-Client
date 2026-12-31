using UnityEngine;

namespace LOP
{
    [DefaultExecutionOrder(3000)]
    public class CameraController : MonoBehaviour, LOP.UI.IAimCamera
    {
        [Header("References")]
        [SerializeField] private Camera mainCamera;

        [Header("Rotation")]
        [SerializeField] private float rotationAcceleration = 1000f;
        [SerializeField] private float rotationDamping = 10f;
        [SerializeField] private float rotationMaxSpeed = 500f;

        [Header("Zoom")]
        [SerializeField] private float zoomAcceleration = 1000f;
        [SerializeField] private float zoomDamping = 10f;
        [SerializeField] private float zoomMaxSpeed = 100f;

        [Header("Pivot")]
        // 카메라가 도는 중심을 대상보다 이만큼 위로 올린다(m). 0이면 대상의 발밑을 돈다.
        // 활쏘기처럼 보는 방향이 곧 겨눈 선인 게임은 이 중심이 눈높이여야 한다.
        [SerializeField] private float pivotHeight = 0f;

        // 켜면 대상이 보고 있는 쪽을 그대로 이어받아 시작한다. 끄면 씬에 놓인 카메라 방향에서
        // 시작한다(걸어다니는 모드는 곧 돌리게 되므로 상관없다). 활쏘기처럼 세워 둔 방향이
        // 곧 "겨누고 시작할 곳"인 게임은 켜야 한다 — 안 그러면 사대 반대편을 보고 시작한다.
        [SerializeField] private bool alignYawToTarget = false;

        [Header("Follow")]
        // 끄면 대상이 생겨도 카메라가 씬에 놓인 자리에 그대로 있다. 경기장 전체를 늘 같은
        // 시점으로 봐야 하는 모드(Dodge)용이다. 기본은 켜짐 — 다른 모드는 모두 따라간다.
        [SerializeField] private bool followTarget = true;

        [Header("Limits")]
        [SerializeField] private float minPitch = -20f;
        [SerializeField] private float maxPitch = 80f;
        // 중심에서 뒤로 얼마나 떨어질지(m). 음수면 중심보다 **앞**에 선다 — 눈에서 조금 앞으로
        // 나와도 겨눈 선 위에 그대로 있으므로, 자기 몸에 시야가 가리지 않으면서 조준은 정직하다.
        [SerializeField] private float minDistance = 2f;
        [SerializeField] private float maxDistance = 20f;
        // 0보다 크면 대상을 잡을 때 이 거리로 선다. 0이면 씬에 놓인 카메라와 대상 사이 거리를 쓴다 —
        // 그러면 대상이 어디서 태어났는지에 따라 줌이 달라진다(넉백은 출발 자리가 원 둘레라 판마다 달랐다).
        [SerializeField] private float fixedFollowDistance = 0f;

        public Camera MainCamera => mainCamera;
        public Transform Target { get; private set; }

        public bool FollowTarget
        {
            get => followTarget;
            set => followTarget = value;
        }

        /// <summary>
        /// 회전에 덧붙이는 각도(도). x는 좌우, y는 위아래이며 <b>유니티 부호</b>다(양수가 아래).
        /// 활쏘기의 손떨림이 이걸 쓴다 — 카메라 주인이 직접 더해야 <see cref="LateUpdate"/>가
        /// 회전을 덮어쓰는 것과 실행 순서로 다투지 않는다. 기본 0이라 안 쓰는 모드는 영향이 없다.
        /// </summary>
        public Vector2 AimSwayDegrees { get; set; }

        /// <summary>
        /// 플레이어가 직접 조작한(흔들림을 더하기 전) 각도(도) — <see cref="LateUpdate"/>가
        /// 렌더링에 쓰는 <c>yaw + AimSwayDegrees.x</c>와 다르다. 활쏘기 조준은 반드시 이 값을
        /// 읽어야 한다 — 화면에 그려진 각(흔들림 포함)을 읽으면 흔들림이 조준에도 얹혀
        /// 시뮬이 같은 흔들림을 또 더하게 된다(이중 적용).
        /// </summary>
        public float Yaw => yaw;

        /// <summary>실제 카메라가 보는 방향(도). 걷기 스틱의 "위"가 이 방향이다.</summary>
        public float CameraYawDegrees => mainCamera.transform.eulerAngles.y;

        /// <summary>Pitch도 Yaw와 같은 이유로 흔들림을 더하기 전 값이다. 유니티 부호(양수가 아래).</summary>
        public float Pitch => pitch;

        /// <summary>카메라 위치에 더하는 흔들림(m, 카메라 기준 x 오른쪽·y 위). 기본 0 — 안 쓰는 모드는 영향이 없다.</summary>
        public Vector3 ShakeOffset { get; set; }

        /// <summary>화면을 옆으로 기울이는 각(도). 기본 0. 조준 각은 안 바뀐다.</summary>
        public float ShakeRollDegrees { get; set; }

        /// <summary>
        /// 게임이 카메라 거리를 직접 정할 때(활쏘기: 평소 3인칭 ↔ 당기는 동안 1인칭). null이면 평소처럼
        /// 줌과 거리 제한을 따른다. 기본 null이라 안 쓰는 모드는 영향이 없다.
        /// </summary>
        public float? DistanceOverride { get; set; }

        /// <summary>카메라가 도는 중심에 더하는 값(월드, m). 기본 0.</summary>
        public Vector3 PivotOffset { get; set; }

        /// <summary>
        /// 게임이 잠깐 정해 둔 화면(활쏘기 결과의 넓은 화면). <see cref="ShotWeight"/>만큼 평소 자리에서 이쪽으로 옮겨 간다.
        /// 겨눈 각(<see cref="Yaw"/>·<see cref="Pitch"/>)은 그대로라 돌아오면 보던 곳을 본다.
        /// </summary>
        public Pose Shot { get; set; }

        /// <summary>0이면 평소 카메라, 1이면 <see cref="Shot"/>. 기본 0.</summary>
        public float ShotWeight { get; set; }

        /// <summary>대상 원점에서 중심까지 올린 높이(m). 중심 = <c>Target.position + up × PivotHeight + PivotOffset</c>.</summary>
        public float PivotHeight => pivotHeight;

        /// <summary>
        /// <see cref="LateUpdate"/>가 카메라를 놓기 <b>직전</b>에 부른다(대상이 있고 따라가는 중일 때만).
        /// 이 컴포넌트는 실행 순서가 늦어(3000) 그때는 보간기가 이번 프레임의 몸 위치를 이미 옮겨 놓았다 —
        /// 그려진 몸 위치에 맞춰 <see cref="PivotOffset"/>을 정해야 하는 쪽(Flappy 통로 카메라)이 여기서 계산한다.
        /// VContainer의 ILateTickable은 MonoBehaviour LateUpdate보다 먼저 돌아 몸이 아직 옛 자리라 못 쓴다.
        /// </summary>
        public event System.Action BeforeFollow;

        /// <summary>줌·거리 제한을 따른 지금 거리(<see cref="DistanceOverride"/>를 더하기 전).</summary>
        public float Distance => distance;

        private float yaw;
        private float pitch;
        private float distance;

        // Smoothed velocities
        private float yawVelocity;
        private float pitchVelocity;
        private float zoomVelocity;

        /// <summary>대상을 잡을 때 설 거리: 고정 거리가 있으면 그것, 없으면 지금 떨어진 거리. 둘 다 한계 안으로.</summary>
        public static float FollowDistance(float fixedDistance, float currentOffset, float min, float max)
            => Mathf.Clamp(fixedDistance > 0f ? fixedDistance : currentOffset, min, max);

        public void SetTarget(Transform target)
        {
            Target = target;

            if (target != null)
            {
                Vector3 offset = mainCamera.transform.position - Pivot(target);
                distance = FollowDistance(fixedFollowDistance, offset.magnitude, minDistance, maxDistance);
                yaw = alignYawToTarget ? target.eulerAngles.y : mainCamera.transform.eulerAngles.y;

                // eulerAngles는 0~360으로 돌려준다 — 위를 보는 각(-10도)이 350으로 읽힌다.
                // 그대로 두면 제한 범위 밖이라 시작하자마자 카메라가 아래로 꺾인다.
                pitch = Mathf.DeltaAngle(0f, mainCamera.transform.eulerAngles.x);
            }
        }

        /// <summary>
        /// 겨눈 각을 <b>그 자리에서</b> 이만큼 돌린다(도). x는 좌우, y는 위아래이며 <b>양수가 위</b>다
        /// — <see cref="Pitch"/>의 유니티 부호와 반대이니 주의.
        ///
        /// <para><see cref="ProcessTouchInput"/>와 달리 속도를 쌓지 않는다. 부른 만큼만 돌고, 안
        /// 부르면 그 자리에 선다. 둘러보는 모드는 튕기면 미끄러지는 쪽이 편하지만 <b>겨누는 모드는
        /// 멈출 수 있어야 한다</b> — 속도를 쌓는 방식은 손을 떼도 5도쯤 더 흘러가서 겨눈 곳에 설 수가
        /// 없었다(90m 과녁의 10점 링이 0.25도다). 카메라 거리(줌)도 건드리지 않는다.</para>
        /// </summary>
        /// <summary>
        /// 지금 자세에서 목표 자세로 <paramref name="k"/>(0~1)만큼 다가가는
        /// <see cref="AimBy"/> 입력을 만든다. 돌려주는 값은 AimBy의 규약대로 <b>y 양수가 위</b>다.
        ///
        /// <para>이 부호 변환이 <see cref="AimBy"/> 바깥에 흩어지면 반드시 한 번은 틀린다 —
        /// Pitch는 유니티 부호(양수가 아래)인데 AimBy는 반대라, 빼는 순서를 한 번만 헷갈려도
        /// 되돌리기는커녕 두 배로 멀어진다. 그래서 여기 한 곳에 두고 시험으로 박는다.</para>
        ///
        /// <para>좌우는 <see cref="Mathf.DeltaAngle"/>로 잰다 — 350도에서 10도로 갈 때
        /// 그냥 빼면 최단(+20도)이 아니라 반대로 340도를 돈다.</para>
        /// </summary>
        public static Vector2 StepToward(float currentYaw, float currentPitch,
                                         float targetYaw, float targetPitch, float k)
        {
            return new Vector2(
                Mathf.DeltaAngle(currentYaw, targetYaw) * k,
                -(targetPitch - currentPitch) * k);
        }

        public void AimBy(Vector2 degrees)
        {
            yaw += degrees.x;
            //  유니티의 x 회전은 양수가 아래를 본다 — 위로 올리라는 뜻이면 빼야 한다.
            pitch = Mathf.Clamp(pitch - degrees.y, minPitch, maxPitch);
        }

        public void ProcessTouchInput(Vector2 deltaPosition)
        {
            yawVelocity += Mathf.Clamp(deltaPosition.x * rotationAcceleration * 0.001f, -rotationMaxSpeed, rotationMaxSpeed);
            pitchVelocity -= Mathf.Clamp(deltaPosition.y * rotationAcceleration * 0.001f, -rotationMaxSpeed, rotationMaxSpeed);
            zoomVelocity -= Mathf.Clamp(deltaPosition.y * zoomAcceleration * 0.0001f, -zoomMaxSpeed, zoomMaxSpeed);
        }

        private void LateUpdate()
        {
            if (Target == null || !followTarget)
            {
                return;
            }

            BeforeFollow?.Invoke();

            float deltaTime = Time.deltaTime;

            // Apply velocities
            yaw += yawVelocity * deltaTime;
            pitch += pitchVelocity * deltaTime;
            distance += zoomVelocity * deltaTime;

            // Clamp
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            distance = Mathf.Clamp(distance, minDistance, maxDistance);

            // Damping (critical damping-like)
            yawVelocity = SmoothDamp(yawVelocity, 0, rotationDamping, deltaTime);
            pitchVelocity = SmoothDamp(pitchVelocity, 0, rotationDamping, deltaTime);
            zoomVelocity = SmoothDamp(zoomVelocity, 0, zoomDamping, deltaTime);

            // Apply transform
            Quaternion rotation = Quaternion.Euler(pitch + AimSwayDegrees.y, yaw + AimSwayDegrees.x, 0);
            Vector3 position = Pivot(Target) + PivotOffset - (rotation * Vector3.forward * (DistanceOverride ?? distance));
            if (ShotWeight > 0f)
            {
                position = Vector3.Lerp(position, Shot.position, ShotWeight);
                rotation = Quaternion.Slerp(rotation, Shot.rotation, ShotWeight);
            }
            position += rotation * ShakeOffset;

            mainCamera.transform.position = position;
            mainCamera.transform.rotation = ShakeRollDegrees == 0f ? rotation : rotation * Quaternion.Euler(0f, 0f, ShakeRollDegrees);
        }

        private Vector3 Pivot(Transform target)
        {
            return target.position + Vector3.up * pivotHeight;
        }

        private float SmoothDamp(float current, float target, float damping, float deltaTime)
        {
            float factor = 1f - Mathf.Exp(-damping * deltaTime);
            return Mathf.Lerp(current, target, factor);
        }
    }
}
