using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 바늘 틀을 붙이는 시각 — 몸이 이번 프레임 자리에 놓인 뒤(리액션 2900), 카메라가 그리기 전(3000).
    /// </summary>
    [DefaultExecutionOrder(2940)]
    public class ArcheryNeedleViewDriver : MonoBehaviour
    {
        public ArcheryNeedleView View { get; set; }

        private void LateUpdate()
        {
            View?.Apply();
        }
    }
}
