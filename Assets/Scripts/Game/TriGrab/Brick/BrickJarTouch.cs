using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 손가락 → 왼쪽(0)·오른쪽(1)·없음(-1). 작은 장독을 누르거나 화면을 옆으로 밀어 답한다.
    /// 장독 위에서 밀기 시작하면 민 방향이 이기도록, 누르기는 손을 떼거나 잠깐 가만히 있었을 때에야 확정한다.
    /// 화면 자리·문제 번호는 부른 쪽이 넣어 준다.
    /// </summary>
    public sealed class BrickJarTouch
    {
        public const int None = -1;
        /// <summary>밀기로 치는 거리, 가만히 있다고 치는 거리(화면의 짧은 변 기준).</summary>
        public const float DragOfMin = 0.05f, StillOfMin = 0.012f;
        public const float HoldSeconds = 0.07f;

        private struct Finger
        {
            public int Id, Jar, Question;
            public Vector2 From, At;
            public float Since;
        }

        private readonly List<Finger> held = new List<Finger>(10);

        /// <summary>
        /// 손가락이 닿았다. <paramref name="big"/>이면 큰 장독이라 어디든 닿는 순간 한 번 친다.
        /// <paramref name="jar"/>는 그 자리의 작은 장독(없으면 <see cref="None"/>), <paramref name="question"/>은 지금 보이는
        /// 문제 번호 — 아직 안 보이면 <see cref="None"/>이고, 그때 댄 손가락은 잊는다.
        /// </summary>
        public int Down(int id, Vector2 at, float time, Vector2 screen, int question, bool big, int jar)
        {
            Cancel(id);
            if (big) return at.x < screen.x * 0.5f ? 0 : 1;
            if (question == None) return None;
            held.Add(new Finger { Id = id, Jar = jar, Question = question, From = at, At = at, Since = time });
            return None;
        }

        public int Move(int id, Vector2 at, float time, Vector2 screen, int question)
        {
            int i = IndexOf(id);
            if (i < 0) return None;
            var f = held[i];
            f.At = at;
            held[i] = f;
            return Judge(i, time, screen, question, false);
        }

        public int Up(int id, Vector2 at, float time, Vector2 screen, int question)
        {
            int i = IndexOf(id);
            if (i < 0) return None;
            var f = held[i];
            f.At = at;
            held[i] = f;
            int dir = Judge(i, time, screen, question, true);
            Cancel(id);
            return dir;
        }

        /// <summary>매 프레임 부른다 — 가만히 누르고 있는 손가락을 확정한다. 없으면 <see cref="None"/>.</summary>
        public int Hold(float time, Vector2 screen, int question)
        {
            for (int i = held.Count - 1; i >= 0; i--)
            {
                int dir = Judge(i, time, screen, question, false);
                if (dir != None) return dir;
            }
            return None;
        }

        public void Cancel(int id)
        {
            int i = IndexOf(id);
            if (i >= 0) held.RemoveAt(i);
        }

        public void Clear() => held.Clear();

        //  답하면 그 손가락은 잊는다 — 떼었다 다시 대야 또 답한다.
        private int Judge(int i, float time, Vector2 screen, int question, bool up)
        {
            var f = held[i];
            if (f.Question != question)
            {
                //  앞 문제를 보고 댄 손가락이 새 문제에 답하지 않게.
                held.RemoveAt(i);
                return None;
            }
            float unit = Mathf.Min(screen.x, screen.y);
            var d = f.At - f.From;
            if (Mathf.Abs(d.x) > unit * DragOfMin && Mathf.Abs(d.x) > Mathf.Abs(d.y))
            {
                held.RemoveAt(i);
                return d.x < 0f ? 0 : 1;
            }
            bool still = time - f.Since > HoldSeconds && d.magnitude < unit * StillOfMin;
            if (f.Jar == None || !(up || still)) return None;
            held.RemoveAt(i);
            return f.Jar;
        }

        private int IndexOf(int id)
        {
            for (int i = 0; i < held.Count; i++) if (held[i].Id == id) return i;
            return -1;
        }
    }
}
