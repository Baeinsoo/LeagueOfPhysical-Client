using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>장독 와장창 관중: 누가 어디 앉는지, 저승사자의 손뼉, 모델이 모두 있는지.</summary>
    public class BrickStageCrowdTests
    {
        private static float StandRadius(int n) => BrickWallSeats.TowerRadius(n) + BrickStagePlace.StandStart;
        private static float Gap(float a, float b) => Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, b * Mathf.Rad2Deg) * Mathf.Deg2Rad);

        [Test]
        public void 열_종이_모두_앉고_이웃은_서로_다르다([Values(2, 4, 8)] int n)
        {
            var seats = BrickStageCrowd.Plan(StandRadius(n));
            Assert.AreEqual(BrickStageCrowd.Kinds, seats.Select(s => s.Kind).Distinct().Count());
            for (int i = 1; i < seats.Count; i++)
                if (seats[i].Row == seats[i - 1].Row) Assert.AreNotEqual(seats[i - 1].Kind, seats[i].Kind, $"{i}번째 자리");
        }

        [Test]
        public void 앞줄에_저승사자가_띄엄띄엄_있다([Values(2, 4, 8)] int n)
        {
            var front = BrickStageCrowd.Plan(StandRadius(n)).Where(s => s.Row == 0).ToList();
            int reapers = front.Count(s => s.Kind == BrickStageCrowd.Kind.Reaper);
            Assert.GreaterOrEqual(reapers, 3);
            Assert.LessOrEqual(reapers, front.Count / 6);
            Assert.AreEqual(reapers, BrickStageCrowd.Plan(StandRadius(n)).Count(s => s.Kind == BrickStageCrowd.Kind.Reaper), "뒷줄엔 없다");
        }

        [Test]
        public void 카메라_쪽과_돌문_자리는_비운다([Values(2, 4, 8)] int n)
        {
            foreach (var s in BrickStageCrowd.Plan(StandRadius(n)))
            {
                Assert.Greater(Gap(s.Angle, 0f), BrickStagePlace.CameraGap);
                if (s.Row == 0) Assert.Greater(Gap(s.Angle, BrickStagePlace.GateAngle) * s.Radius, 1.8f, "돌문(반폭 1.5)과 겹친다");
            }
        }

        [Test]
        public void 돌문_뒤_계단도_둘째_줄부터_찬다([Values(2, 4, 8)] int n)
        {
            var seats = BrickStageCrowd.Plan(StandRadius(n));
            for (int row = 1; row < BrickStagePlace.StandRows; row++)
                Assert.Less(seats.Where(s => s.Row == row).Min(s => Gap(s.Angle, BrickStagePlace.GateAngle) * s.Radius), 0.45f, $"{row}줄");
        }

        [Test]
        public void 남이_1등이어도_끝_카메라와_1등_사이를_환호하는_관중이_가리지_않는다([Values(2, 3, 4, 8)] int n)
        {
            //  가장 높이 솟을 때: 막판 파도와 환호가 겹친다.
            const float Tall = 1.1f, Lift = 0.55f, HalfWidth = 0.4f;
            var seats = BrickStageCrowd.Plan(StandRadius(n));
            var mine = BrickWallLayout.FrameRotation(0, n);
            for (int first = 1; first < n; first++)
            {
                for (float since = 0f; since <= BrickWallAlive.FinaleCameraSeconds; since += 0.05f)
                {
                    BrickWallCameraPose.PlaceFinale(0, first, n, since, out var on, out _);
                    foreach (var s in seats)
                        if (Flat(At(s) - on).magnitude < 0.6f) Assert.Greater(on.y, At(s).y + Tall * s.Scale + Lift, $"{first}번 1등, {since:F2}초: 카메라가 관중 속을 지난다");
                }
                BrickWallCameraPose.PlaceFinale(0, first, n, 2f, out var eye, out _);
                var stage = BrickJarLayout.StageRotation(first, n);
                //  발은 환호가 가라앉으면 보이면 된다.
                foreach (float height in new[] { 0f, BrickJarPath.Tall * 0.5f, BrickJarPath.Tall })
                {
                    var target = BrickWallSeats.TowerPos(first, n) + stage * new Vector3(0f, height, BrickJarPath.StandZ);
                    foreach (var s in seats)
                    {
                        var way = Flat(target - eye);
                        float k = Vector3.Dot(Flat(At(s) - eye), way) / way.sqrMagnitude;
                        if (k <= 0f || k >= 1f || Flat(eye + (target - eye) * k - At(s)).magnitude > HalfWidth) continue;
                        Assert.Greater(Mathf.Lerp(eye.y, target.y, k), At(s).y + Tall * s.Scale + (height > 0f ? Lift : 0.05f), $"{first}번 1등의 높이 {height}를 {s.Row}째 줄이 가린다");
                    }
                }
            }
            Vector3 At(BrickStageCrowd.Seat s) => mine * new Vector3(Mathf.Sin(s.Angle) * s.Radius, BrickStagePlace.RowHeight(s.Row), Mathf.Cos(s.Angle) * s.Radius);
            static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        }

        [Test]
        public void 효과를_끄면_관중은_그대로_앉되_삼각형이_3분의_1쯤_준다()
        {
            (int people, long triangles) Seated(bool rich)
            {
                var root = new GameObject("CrowdRoot");
                var crowd = new BrickStageCrowd();
                try
                {
                    crowd.Build(root.transform, StandRadius(4), rich);
                    return (crowd.Count, root.GetComponentsInChildren<MeshFilter>().Sum(f => (long)f.sharedMesh.GetIndexCount(0)) / 3);
                }
                finally
                {
                    crowd.Dispose();
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
            var full = Seated(true);
            var light = Seated(false);
            Assert.AreEqual(full.people, light.people);
            Assert.Less(light.triangles, full.triangles * 0.7f, $"{full.triangles} → {light.triangles}");
            Assert.Less(full.triangles, 300000, "4명 판 합계");
        }

        [Test]
        public void 쓰는_모델이_모두_있고_발이_바닥에_키가_한_자리에_든다()
        {
            var models = Resources.LoadAll<Mesh>(BrickStageCrowd.Folder + "Crowd").ToDictionary(m => m.name);
            foreach (BrickStageCrowd.Kind k in Enum.GetValues(typeof(BrickStageCrowd.Kind)))
                foreach (int row in k == BrickStageCrowd.Kind.Reaper ? new[] { 0 } : new[] { 0, 1, 3 })
                    foreach (string pose in k == BrickStageCrowd.Kind.Reaper ? new[] { "Up", "Rest", "Clap" } : new[] { "Up", "Rest" })
                    {
                        string name = BrickStageCrowd.ModelName(k, row, pose);
                        Assert.IsTrue(models.TryGetValue(name, out var m), name);
                        Assert.IsTrue(m.isReadable, name + " 를 합치려면 읽을 수 있어야 한다");
                        Assert.AreEqual(0f, m.bounds.min.y, 0.04f, name + " 발");
                        Assert.That(m.bounds.max.y, Is.InRange(0.65f, 1.1f), name + " 키");
                        Assert.Less(m.triangles.Length / 3, name.EndsWith("Far") ? 900 : name.EndsWith("Mid") ? 2000 : 4000, name + " 삼각형");
                    }
            Assert.IsNotNull(Resources.Load<Texture2D>(BrickStageCrowd.Folder + "Crowd"));
        }

        [Test]
        public void 환호하면_저승사자만_뛰지_않고_손뼉을_친다()
        {
            var root = new GameObject("CrowdRoot");
            var crowd = new BrickStageCrowd();
            try
            {
                crowd.Build(root.transform, StandRadius(4));
                Assert.AreEqual(0, crowd.ReaperPose(0), "평소엔 막대를 들고 있다");
                var poses = new HashSet<int>();
                float jump = 0f;
                for (float t = 0f; t < 2f; t += 0.05f)
                {
                    crowd.Animate(t, 1f, 0f, _ => 0f);
                    poses.Add(crowd.ReaperPose(0));
                    foreach (Transform c in root.transform)
                    {
                        if (c.name.StartsWith("Reapers")) Assert.AreEqual(0f, c.localPosition.y, 1e-6f);
                        else foreach (Transform b in c) jump = Mathf.Max(jump, b.localPosition.y);
                    }
                }
                CollectionAssert.AreEquivalent(new[] { 1, 2 }, poses);
                Assert.Greater(jump, 0.1f);
            }
            finally
            {
                crowd.Dispose();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void 그리는_묶음이_적고_외곽선이_없고_치우면_남지_않는다()
        {
            int before = Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name == "BrickStage_Crowd");
            var root = new GameObject("CrowdRoot");
            var crowd = new BrickStageCrowd();
            try
            {
                crowd.Build(root.transform, StandRadius(8));
                var shown = root.GetComponentsInChildren<Renderer>();
                Assert.LessOrEqual(shown.Length, 62);
                Assert.AreEqual(1, shown.Select(r => r.sharedMaterial).Distinct().Count());
                Assert.IsFalse(shown[0].sharedMaterial.GetShaderPassEnabled("SRPDefaultUnlit"));
            }
            finally
            {
                crowd.Dispose();
                UnityEngine.Object.DestroyImmediate(root);
            }
            Assert.AreEqual(before, Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name == "BrickStage_Crowd"));
        }
    }
}
