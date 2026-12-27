using System;
using UnityEngine;

namespace LOP
{
    /// <summary>카메라(3000)와 머리 위 글자(3100)가 자리를 잡은 뒤에 돌려 주는 발판 — 그래야 소개 카메라가 마지막에 덮어쓴다.</summary>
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
