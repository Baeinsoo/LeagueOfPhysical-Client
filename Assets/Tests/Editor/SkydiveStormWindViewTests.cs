using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>태풍의 눈 바람 그림 — 맵 12에서만 화살표를 끄고 조각을 흘린다.</summary>
    public class SkydiveStormWindViewTests
    {
        private readonly List<GameObject> made = new List<GameObject>();
        private SkydiveStormWindBits bits;

        [TearDown]
        public void TearDown()
        {
            bits?.Dispose();
            bits = null;
            foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear();
        }

        private WindVolumeVisualizer MakeVolume(Vector3 wind, float radius = 6f, float height = 40f)
        {
            var go = new GameObject("Wind");
            made.Add(go);
            var volume = go.AddComponent<WindVolume>();
            volume.Wind = wind;
            volume.Radius = radius;
            volume.Height = height;
            var vis = go.AddComponent<WindVolumeVisualizer>();
            var arrows = new GameObject("Arrows");
            arrows.transform.SetParent(go.transform, false);
            vis.ArrowsRoot = arrows.transform;
            vis.BoundsRoot = new GameObject("Bounds");
            vis.BoundsRoot.transform.SetParent(go.transform, false);
            return vis;
        }

        [Test]
        public void 태풍의_눈이_아니면_화살표를_건드리지_않는다()
        {
            var vis = MakeVolume(new Vector3(0f, 14f, 0f));
            bits = new SkydiveStormWindBits(3);
            bits.Update(new[] { vis }, 1.0);

            Assert.IsTrue(vis.ArrowsRoot.gameObject.activeSelf);
            Assert.IsTrue(vis.ShowBounds);
            Assert.AreEqual(0, bits.BitCount);
        }

        [Test]
        public void 태풍의_눈이면_화살표를_끄고_조각을_만든다()
        {
            var up = MakeVolume(new Vector3(0f, 14f, 0f));
            var side = MakeVolume(new Vector3(9f, 0f, 3f), 20f, 30f);
            bits = new SkydiveStormWindBits(StormHazardLayout.TyphoonEyeMapId);
            foreach (double t in new[] { 0.0, 1.7, 9.3 })
            {
                bits.Update(new[] { up, side }, t);

                Assert.IsFalse(up.ArrowsRoot.gameObject.activeSelf);
                Assert.IsFalse(up.ShowBounds);
                Assert.IsFalse(side.ArrowsRoot.gameObject.activeSelf);
                Assert.Greater(bits.BitCount, 0);
                AssertInside(up, bits.BitsOf(up));
                AssertInside(side, bits.BitsOf(side));
            }
            Assert.That(bits.BitsOf(up).Count, Is.InRange(40, 80));
            Assert.That(bits.BitsOf(side).Count, Is.InRange(40, 80));
        }

        [Test]
        public void 볼륨당_한_번만_짓고_다시_부르면_늘지_않는다()
        {
            var vis = MakeVolume(new Vector3(0f, 14f, 0f));
            bits = new SkydiveStormWindBits(StormHazardLayout.TyphoonEyeMapId);
            bits.Update(new[] { vis }, 0.0);
            int first = bits.BitCount;
            bits.Update(new[] { vis }, 0.5);
            Assert.AreEqual(first, bits.BitCount);
        }

        [Test]
        public void 시간이_흐르면_조각이_바람_쪽으로_움직인다()
        {
            var vis = MakeVolume(new Vector3(9f, 0f, 0f), 20f, 30f);
            bits = new SkydiveStormWindBits(StormHazardLayout.TyphoonEyeMapId);
            bits.Update(new[] { vis }, 0.0);
            var before = new List<Vector3>();
            foreach (var t in bits.BitsOf(vis)) before.Add(t.localPosition);
            bits.Update(new[] { vis }, 0.2);
            int moved = 0;
            var list = bits.BitsOf(vis);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].localPosition.x - before[i].x > 1.0f) moved++;
            }
            Assert.Greater(moved, list.Count / 2);
        }

        private static void AssertInside(WindVolumeVisualizer vis, IReadOnlyList<Transform> list)
        {
            var volume = vis.GetComponent<WindVolume>();
            foreach (var t in list)
            {
                Vector3 p = t.localPosition;
                Assert.LessOrEqual(Mathf.Abs(p.y), volume.Height * 0.5f + 0.001f, "높이 밖");
                Assert.LessOrEqual(new Vector2(p.x, p.z).magnitude, volume.Radius + 0.001f, "반지름 밖");
                Assert.IsNull(t.GetComponent<Collider>());
            }
        }

        [Test]
        public void 볼륨_찾기는_초당_한_번만_하고_늦게_온_볼륨도_받는다()
        {
            int finds = 0;
            var late = MakeVolume(new Vector3(0f, 14f, 0f));
            WindVolumeVisualizer[] result = new WindVolumeVisualizer[0];
            var scan = new SkydiveStormWindView.VolumeScan(() => { finds++; return result; });

            Assert.AreEqual(0, scan.Get(100.0).Length);
            //  한 초 안에는 몇 번을 불러도 다시 찾지 않는다(같은 배열을 돌려준다).
            for (int i = 1; i <= 120; i++) scan.Get(100.0 + i / 120.0 * 0.9);
            Assert.AreEqual(1, finds);

            result = new[] { late };
            Assert.AreEqual(0, scan.Get(100.5).Length, "아직 한 초가 안 지났다");
            Assert.AreEqual(1, scan.Get(101.01).Length, "늦게 온 볼륨을 받는다");
            Assert.AreEqual(2, finds);
        }
    }
}
