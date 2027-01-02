using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryCrowdLayoutTests
    {
        [Test]
        public void 같은_입력이면_같은_배치()
        {
            var a = ArcheryCrowdLayout.BuildFestival(Vector3.zero, Vector3.forward).Seats;
            var b = ArcheryCrowdLayout.BuildFestival(Vector3.zero, Vector3.forward).Seats;
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Shirt, b[i].Shirt);
                Assert.AreEqual(a[i].Position, b[i].Position);
            }
        }

        [Test]
        public void 가장_가까운_빈_관객()
        {
            var points = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(5, 0, 0) };
            Assert.AreEqual(1, ArcheryCrowdLayout.NearestFree(points, i => false, new Vector3(1.2f, 0, 0)));
            Assert.AreEqual(0, ArcheryCrowdLayout.NearestFree(points, i => i == 1, new Vector3(1.2f, 0, 0)));
        }

        [Test]
        public void 모두_맞았으면_아무도_없다()
        {
            var points = new List<Vector3> { Vector3.zero, Vector3.one };
            Assert.AreEqual(-1, ArcheryCrowdLayout.NearestFree(points, i => true, Vector3.zero));
        }

        [Test]
        public void 절벽_양궁의_관중은_사대와_과녁_길을_비우고_안쪽을_본다()
        {
            var layout = ArcheryCrowdLayout.BuildFestival(new Vector3(5f, 0f, 3f), Vector3.forward);
            Assert.AreEqual(104, layout.Seats.Count);
            foreach (var seat in layout.Seats)
            {
                float side = seat.Position.x - 5f;
                Assert.Greater(Mathf.Abs(side), 15f);
                Assert.Greater(seat.Position.z - 3f, 20f, "겨누는 사람 바로 옆에 서지 않는다");
                Assert.Less((seat.Facing * Vector3.forward).x * side, 0f);
            }
        }
    }
}
