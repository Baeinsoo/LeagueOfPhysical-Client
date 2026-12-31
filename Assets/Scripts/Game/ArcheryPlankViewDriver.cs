using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 발판과 팔다리를 맞추는 시각 — 몸이 이번 프레임 자리에 놓인 뒤(리액션 2900), 카메라가 그리기 전(3000).
    /// </summary>
    [DefaultExecutionOrder(2940)]
    public class ArcheryPlankViewDriver : MonoBehaviour
    {
        public ArcheryPlankView View { get; set; }

        private void LateUpdate()
        {
            View?.Apply();
        }
    }
}
