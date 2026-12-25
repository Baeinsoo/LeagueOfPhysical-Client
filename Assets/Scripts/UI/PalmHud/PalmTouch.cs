using System.Collections.Generic;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>손가락마다 따로 쓸기·두드리기를 가린다. 양 엄지로 겹쳐 두드려도 둘 다 먹는다. 답이 없으면 -1.</summary>
    public sealed class PalmTouch
    {
        private readonly Dictionary<int, (Vector2 start, bool fired)> fingers = new Dictionary<int, (Vector2, bool)>();

        public void Down(int id, Vector2 at) => fingers[id] = (at, false);

        public int Move(int id, Vector2 at, float width)
        {
            if (!fingers.TryGetValue(id, out var f) || f.fired) return -1;
            int dir = PalmHudViewModel.SwipeDir(at - f.start, width);
            if (dir >= 0) fingers[id] = (f.start, true);
            return dir;
        }

        public int Up(int id, Vector2 at, float width)
        {
            if (!fingers.TryGetValue(id, out var f)) return -1;
            //  빠른 쓸기는 움직임이 뗄 때 한꺼번에 온다.
            int dir = Move(id, at, width);
            fingers.Remove(id);
            if (f.fired || dir >= 0) return dir;
            //  아래로 끈 것은 아무 방향도 아니다 — 두드림으로 치면 엉뚱하게 틀린다.
            bool still = (at - f.start).magnitude <= width * PalmHudViewModel.SwipeThresholdOfWidth;
            return still ? PalmHudViewModel.TapDir(at.x, width) : -1;
        }

        public void Cancel(int id) => fingers.Remove(id);
    }
}
