using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 쓸기 입력. 한 틱에 한 번만 보낼 수 있어서(입력은 틱당 하나) 같은 틱에 두 번 쓸면 둘째는 큐에 두었다가
    /// 다음 틱에 보낸다. HUD가 <see cref="Swipe"/>를 부르고, 틱마다 <see cref="Release"/>가 큐를 비운다.
    /// </summary>
    public class BrickWallSwipeInput
    {
        private readonly Func<long> nextInputTick;
        private readonly Action<float> setFire;
        private readonly Func<long, bool> canSwipe;
        private readonly Queue<int> queue = new Queue<int>();
        private long lastSentTick = long.MinValue;

        public BrickWallSwipeInput(Func<long> nextInputTick, Action<float> setFire, Func<long, bool> canSwipe)
        {
            this.nextInputTick = nextInputTick;
            this.setFire = setFire;
            this.canSwipe = canSwipe;
        }

        /// <summary>화면 위쪽이 +y. 왼쪽 위 0, 왼쪽 아래 1, 오른쪽 위 2, 오른쪽 아래 3.</summary>
        public static int DirOf(Vector2 screenDelta)
        {
            bool left = screenDelta.x < 0f;
            bool down = screenDelta.y < 0f;
            if (left) return down ? 1 : 0;
            return down ? 3 : 2;
        }

        public void Swipe(int dir)
        {
            queue.Enqueue(dir);
            Release();
        }

        /// <summary>이번 입력 틱에 아직 안 보냈으면 큐 맨 앞을 보낸다. 못 쓰는 상태(기절·완주)면 버린다.</summary>
        public void Release()
        {
            long tick = nextInputTick();
            if (tick <= lastSentTick || queue.Count == 0) return;
            int dir = queue.Dequeue();
            if (!canSwipe(tick))
            {
                queue.Clear();
                return;
            }
            lastSentTick = tick;
            setFire(dir * 90f);
        }
    }
}
