using UnityEngine;

namespace LOP
{
    /// <summary>로비 선수를 손가락으로 돌린 각. 화면(LobbyHomeView)이 끈 만큼 넣고 무대(LobbyStage)가 매 프레임 읽는다.</summary>
    public sealed class LobbyPlayerTurn
    {
        /// <summary>패널 1px에 도는 각 — 화면 폭 절반쯤 끌면 한 바퀴.</summary>
        public const float DegreesPerPixel = 0.4f;
        private const float FollowSeconds = 0.08f;

        private float _target;
        private bool _held;

        /// <summary>정면(카메라 쪽)에서 돌아간 각(도).</summary>
        public float Yaw { get; private set; }

        /// <summary>오른쪽으로 끌면 앞면이 오른쪽으로 간다 — 선수가 카메라를 마주 보므로 각은 반대로 준다.</summary>
        public void Drag(float pixelsRight)
        {
            if (!_held) _target -= pixelsRight * DegreesPerPixel;
        }

        /// <summary>
        /// 출전 — 정면으로 되돌리고(여러 바퀴 감겨 있어도 가까운 쪽으로) <see cref="Release"/>까지 끌기를 받지 않는다.
        /// 이미 화면을 잡고 있던 손가락은 화면을 꺼도 계속 끌기를 보낸다.
        /// </summary>
        public void FaceFront()
        {
            Yaw = Mathf.DeltaAngle(0f, Yaw);
            _target = 0f;
            _held = true;
        }

        /// <summary>출전이 취소됐다 — 다시 끌 수 있다.</summary>
        public void Release() => _held = false;

        public void Tick(float dt) => Yaw = Mathf.Lerp(Yaw, _target, 1f - Mathf.Exp(-dt / FollowSeconds));
    }
}
