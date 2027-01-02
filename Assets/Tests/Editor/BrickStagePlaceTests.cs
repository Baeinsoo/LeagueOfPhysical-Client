using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>장독 와장창 경기장의 장소(바닥·관중석·돌문·조명탑·하늘)가 카메라를 막지 않고, 가볍고, 남지 않는지.</summary>
    public class BrickStagePlaceTests
    {
        private GameObject root;
        private BrickStagePlace place;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("PlaceRoot");
            place = new BrickStagePlace();
        }

        [TearDown]
        public void TearDown()
        {
            place.Dispose();
            Object.DestroyImmediate(root);
        }

        private IEnumerable<(string name, Vector3 at)> Solid()
        {
            foreach (var f in root.GetComponentsInChildren<MeshFilter>())
            {
                //  빛기둥·바닥 빛·하늘은 지나가도 가리지 않는다.
                if (f.name.StartsWith("Lamp") || f.name == "Sky" || f.name == "Moon" || f.name == "Floor") continue;
                foreach (var v in f.sharedMesh.vertices) yield return (f.name, f.transform.TransformPoint(v));
            }
        }

        [Test]
        public void 평소와_입장_카메라가_지나는_길에_아무것도_없다([Values(2, 4, 5, 8)] int n)
        {
            place.Build(root.transform, n);
            var path = new List<Vector3>();
            for (int i = 0; i <= 60; i++)
            {
                BrickWallCameraPose.PlaceIntro(0, n, i / 60f, out var at, out _);
                path.Add(at);
            }
            var solid = Solid().ToList();
            Assert.Greater(solid.Count, 500, "준비: 지은 것이 있다");
            foreach (var (name, v) in solid)
                foreach (var eye in path)
                    Assert.Greater(Vector3.Distance(v, eye), 0.5f, $"{name} {v} 가 카메라 {eye} 에 너무 가깝다");
        }

        [Test]
        public void 조명을_한_탑에_모았다가_제자리로_돌려_놓는다([Values(2, 4, 8)] int n)
        {
            place.Build(root.transform, n);
            var tower = new Vector3(0f, BrickWallArenaDecor.CourtY, -BrickWallSeats.TowerRadius(n));
            place.Animate(10f);
            Assert.Greater(Enumerable.Range(0, place.LampCount).Count(i => Vector3.Distance(place.LampAim(i), tower) > 1f), 0, "준비: 평소엔 흩어져 있다");
            place.Focus(tower, 2f, 10f);
            place.Animate(11f);
            for (int i = 0; i < place.LampCount; i++) Assert.Less(Vector3.Distance(place.LampAim(i), tower), 0.02f, "모였다");
            place.Animate(13f);
            var after = place.LampAim(0);
            place.Focus(tower, 0f, -100f);
            place.Animate(13f);
            Assert.Less(Vector3.Distance(after, place.LampAim(0)), 1e-4f, "끝나면 평소 자리");
        }

        [Test]
        public void 모이는_중에_다른_탑으로_또_모아도_조명이_튀지_않는다()
        {
            place.Build(root.transform, 4);
            float r = BrickWallSeats.TowerRadius(4);
            place.Focus(new Vector3(0f, BrickWallArenaDecor.CourtY, -r), 3f, 10f);
            place.Animate(11f);
            var before = place.LampAim(0);
            var next = new Vector3(r, BrickWallArenaDecor.CourtY, 0f);
            place.Focus(next, 3f, 11f);
            place.Animate(11.01f);
            Assert.Less(Vector3.Distance(before, place.LampAim(0)), 0.3f, "있던 자리에서 이어 간다");
            place.Animate(12f);
            Assert.Less(Vector3.Distance(next, place.LampAim(0)), 0.02f, "새 탑에 닿는다");
        }

        [Test]
        public void 소개_자리는_내_자리가_어디든_빈_입구에서_경기장을_등진다([Values(2, 4, 8)] int n)
        {
            place.Build(root.transform, n);
            for (int seat = 0; seat < n; seat++)
            {
                root.transform.rotation = BrickWallLayout.FrameRotation(seat, n);
                var spot = BrickWallLineupStage.For(seat, n);
                Vector3 look = Quaternion.Euler(0f, spot.FacingYaw, 0f) * Vector3.forward;
                Assert.Greater(Vector3.Dot(look, spot.Center.normalized), 0.999f, $"자리 {seat}: 경기장을 등지고 선다");
                var eye = spot.Center + look * 5f + Vector3.up;
                foreach (var (name, v) in Solid())
                {
                    //  선수와 카메라 사이, 그리고 선수 바로 뒤에는 벽이 없어야 한다.
                    var d = v - spot.Center;
                    float along = Vector3.Dot(d, look), side = Vector3.Cross(look, d).y;
                    Assert.IsFalse(along > -2f && along < 5.5f && Mathf.Abs(side) < 2f && v.y > 0.1f, $"자리 {seat}: {name} {v} 가 소개 장면을 막는다(카메라 {eye})");
                }
            }
        }

        [Test]
        public void 내_번호판은_평소_화면_안에_다_보인다([Values(2, 4, 8)] int n)
        {
            var go = new GameObject("cam");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = 36f;
                cam.aspect = 2.16f;
                BrickWallCameraPose.PlaceIntro(0, n, 1f, out var at, out var turn);
                go.transform.SetPositionAndRotation(at, turn);
                var frame = Seat(n);
                for (int i = 0; i < 8; i++)
                {
                    var edge = BrickJarView.NumberAt + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * BrickJarView.NumberRadius;
                    var seen = cam.WorldToViewportPoint(frame.MultiplyPoint3x4(edge));
                    Assert.IsTrue(seen.x > 0f && seen.x < 1f && seen.y > 0.01f && seen.y < 1f, $"{i}: {seen}");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static Matrix4x4 Seat(int n) => Matrix4x4.TRS(BrickWallSeats.TowerPos(0, n), BrickJarLayout.StageRotation(0, n), Vector3.one);

        [Test]
        public void 우승_카메라_앞에_돌문이_있으면_거둔다()
        {
            const int N = 3;
            place.Build(root.transform, N);
            GameObject Gate() => root.GetComponentsInChildren<Transform>(true).Single(t => t.name == "GateGroup").gameObject;
            Assert.IsTrue(Gate().activeSelf);
            place.ClearViewOf(0f);
            Assert.IsTrue(Gate().activeSelf, "내 쪽 1등이면 그대로");
            place.ClearViewOf(BrickStagePlace.GateAngle + 0.1f);
            Assert.IsFalse(Gate().activeSelf, "돌문 쪽 1등이면 거둔다");
            place.Build(root.transform, N);
            Assert.IsFalse(Gate().activeSelf, "다시 지어도 그대로");
        }

        [Test]
        public void 정지물은_적은_덩어리로_묶고_외곽선을_그리지_않는다([Values(2, 8)] int n)
        {
            place.Build(root.transform, n);
            var renderers = root.GetComponentsInChildren<Renderer>();
            Assert.LessOrEqual(renderers.Length, 22);
            foreach (var r in renderers)
                if (r.sharedMaterial.shader.name == "LOP/Toon")
                    Assert.IsFalse(r.sharedMaterial.GetShaderPassEnabled("SRPDefaultUnlit"), r.name + " 외곽선");
        }

        [Test]
        public void 다시_짓고_지워도_메시와_재질과_그림이_남지_않는다()
        {
            int Count() => Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name.StartsWith("BrickStage"))
                + Resources.FindObjectsOfTypeAll<Material>().Count(m => m.name.StartsWith("BrickStage"))
                + Resources.FindObjectsOfTypeAll<Texture2D>().Count(t => t.name.StartsWith("BrickStage"));
            int before = Count();
            place.Build(root.transform, 4);
            int once = Count();
            Assert.Greater(once, before);
            place.Build(root.transform, 4);
            Assert.AreEqual(once, Count(), "다시 지어도 늘지 않는다");
            place.Dispose();
            Assert.AreEqual(before, Count());
        }

        [Test]
        public void 그림과_모델이_모두_들어_있다()
        {
            foreach (var name in new[] { "Floor", "Sky", "Gate", "Cloth", "Board", "Carve", "Seats" })
                Assert.IsNotNull(Resources.Load<Texture2D>(BrickStagePlace.Folder + name), name);
            Assert.IsNotNull(Resources.Load<Mesh>(BrickStagePlace.Folder + "Gate"), "돌문 모델");
        }

        [Test]
        public void 돌과_나무의_색은_글씨보다_옅다()
        {
            foreach (var c in BrickStagePlace.CalmColors)
            {
                Color.RGBToHSV(c, out _, out float s, out _);
                Assert.LessOrEqual(s, 0.5f, ColorUtility.ToHtmlStringRGB(c));
            }
        }

        [Test]
        public void 번호_판의_색은_자리_색과_같다()
        {
            var tex = new Texture2D(2, 2);
            try
            {
                tex.LoadImage(File.ReadAllBytes("Assets/Resources/" + BrickStagePlace.Folder + "Seats.png"));
                for (int seat = 0; seat < 8; seat++)
                {
                    var uv = BrickStagePlace.SeatCell(seat);
                    //  칸 왼쪽, 숫자와 테두리 사이.
                    var c = tex.GetPixel((int)((uv.x + uv.width * 0.16f) * tex.width), (int)((uv.y + uv.height * 0.5f) * tex.height));
                    var want = TriGrabPalette.Seat(seat);
                    Assert.Less(Mathf.Abs(c.r - want.r) + Mathf.Abs(c.g - want.g) + Mathf.Abs(c.b - want.b), 0.05f, $"자리 {seat}: {c} / {want}");
                }
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
        }
    }
}
