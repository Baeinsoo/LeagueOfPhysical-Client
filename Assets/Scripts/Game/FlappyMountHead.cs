using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 새에 탄 기수의 머리 꼭대기가 판정 공 꼭대기보다 높은 만큼(m). 둥근 새(엎드림)와 대체 새(걸터앉음)가 다르다 —
    /// <see cref="FlappyWingMountView"/>가 새를 붙일 때 새에 달고, 기절 별·내 새 화살표가 읽는다.
    /// </summary>
    public sealed class FlappyMountHead : MonoBehaviour
    {
        public float TopAboveBall = FlappyWingMountView.HeadTopAboveBall;

        /// <summary>그림에 붙은 새의 값. 새가 아직 없으면 둥근 새 값.</summary>
        public static float TopAboveBallOf(Transform visual)
        {
            var mount = visual != null ? visual.Find(FlappyWingMountView.MountName) : null;
            var head = mount != null ? mount.GetComponent<FlappyMountHead>() : null;
            return head != null ? head.TopAboveBall : FlappyWingMountView.HeadTopAboveBall;
        }
    }
}
