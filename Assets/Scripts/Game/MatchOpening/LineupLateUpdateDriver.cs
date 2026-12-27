using System;
using UnityEngine;

namespace LOP
{
    /// <summary>카메라(3000)와 머리 위 글자(3100)까지 움직인 뒤에 돌려 주는 발판 — 이번 프레임에 새로 붙은 몸도 놓치지 않고 숨긴다.</summary>
    [DefaultExecutionOrder(3200)]
    public sealed class LineupLateUpdateDriver : MonoBehaviour
    {
        private Action onLateUpdate;

        public static LineupLateUpdateDriver Create(Action onLateUpdate)
        {
            var driver = new GameObject("MatchLineupDriver").AddComponent<LineupLateUpdateDriver>();
            driver.onLateUpdate = onLateUpdate;
            return driver;
        }

        private void LateUpdate() => onLateUpdate?.Invoke();
    }
}
