using System.Collections.Generic;
using LOP.TriGrab;
using LOP.TriGrab.Brick;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>벽 허물기 3D 그림의 순수 식 — 탑 높이, 망치 자세, 카메라, 쓸기 알림.</summary>
    public class BrickWallViewTests
    {
        private const float BrickWallTests_ChibiHeadTop = 1.4f;

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(5, 5)]
        [TestCase(40, 5)]
        public void 보이는_벽돌은_남은_수와_다섯_중_작은_쪽(int remaining, int expected)
        {
            Assert.AreEqual(expected, BrickWallLayout.VisibleCount(remaining));
        }

        [Test]
        public void 탑_높이는_받침대_위에_벽돌을_쌓은_만큼()
        {
            Assert.AreEqual(BrickWallLayout.PedestalH, BrickWallLayout.TowerTopY(0), 1e-5f);
            Assert.AreEqual(BrickWallLayout.PedestalH + 0.45f, BrickWallLayout.TowerTopY(1), 1e-5f);
            Assert.AreEqual(BrickWallLayout.PedestalH + 0.45f + 0.02f + 0.45f, BrickWallLayout.TowerTopY(2), 1e-5f);
            Assert.AreEqual(BrickWallLayout.PedestalH + 0.225f, BrickWallLayout.BrickCenterY(0), 1e-5f);
            Assert.Greater(BrickWallLayout.BrickCenterY(1), BrickWallLayout.BrickCenterY(0));
        }

        [Test]
        public void 내려앉기는_한_칸에서_시작해_0_12초에_0()
        {
            Assert.AreEqual(BrickWallLayout.BrickH + BrickWallLayout.Gap, BrickWallLayout.DropOffset(0f), 1e-5f);
            Assert.Less(BrickWallLayout.DropOffset(0.06f), BrickWallLayout.DropOffset(0.02f));
            Assert.Greater(BrickWallLayout.DropOffset(0.06f), 0f);
            Assert.AreEqual(0f, BrickWallLayout.DropOffset(0.12f), 1e-5f);
            Assert.AreEqual(0f, BrickWallLayout.DropOffset(5f), 1e-5f);
        }

        [TestCase(0, -1, true)]
        [TestCase(1, -1, false)]
        [TestCase(2, 1, true)]
        [TestCase(3, 1, false)]
        public void 맞힐_자리는_쓴_쪽_반대편_모서리(int dir, int screenSide, bool lowerCorner)
        {
            var hit = BrickWallHammerPose.HitPoint(dir);
            float centerY = BrickWallLayout.BrickCenterY(0);
            //  오른쪽으로 쓸면(+1) 화면 왼쪽 가장자리를 친다. 화면 오른쪽은 틀 -x.
            Assert.AreEqual(screenSide == 1 ? 1 : -1, Mathf.Sign(hit.x), "쓴 쪽의 반대편 모서리");
            Assert.LessOrEqual(Mathf.Abs(hit.x), BrickWallLayout.BrickW * 0.5f, "벽돌 폭 안");
            Assert.AreEqual(lowerCorner, hit.y < centerY, "위쪽 답은 아래 모서리, 아래쪽 답은 위 모서리");
            Assert.GreaterOrEqual(hit.y, BrickWallLayout.PedestalH);
            Assert.LessOrEqual(hit.y, BrickWallLayout.PedestalH + BrickWallLayout.BrickH);
        }

        [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)]
        public void 맞는_순간_망치_끝이_맞힐_자리를_향한다(int dir)
        {
            var pivot = BrickWallHammerPose.DefaultPivot;
            var q = BrickWallHammerPose.Rotation(dir, true, true, 0.1f, pivot);
            var toHit = (BrickWallHammerPose.HitPoint(dir) - pivot).normalized;
            Assert.Greater(Vector3.Dot(q * Vector3.up, toHit), 0.999f);
            //  손잡이 끝(머리)이 맞힐 자리에서 머리 크기 안쪽으로 닿는다
            var head = pivot + q * Vector3.up * BrickWallHammerPose.HandleLength;
            Assert.Less(Vector3.Distance(head, BrickWallHammerPose.HitPoint(dir)), 0.35f);
        }

        [Test]
        public void 틀리면_튕겨_정수리_쪽_맞으면_들어_올림_쪽으로_돌아온다()
        {
            var pivot = BrickWallHammerPose.DefaultPivot;
            var miss = BrickWallHammerPose.Rotation(2, false, true, 0.3f, pivot) * Vector3.up;
            Assert.Greater(Vector3.Dot(miss, BrickWallHammerPose.BonkDirection(2)), 0.999f);
            var back = BrickWallHammerPose.Rotation(2, true, true, 1f, pivot) * Vector3.up;
            Assert.Greater(Vector3.Dot(back, BrickWallHammerPose.WindDirection(2)), Vector3.Dot(back, BrickWallHammerPose.HitDirection(2, pivot)),
                "맞은 뒤엔 맞힐 자리보다 들어 올림에 가깝다");
            var idle = BrickWallHammerPose.Rotation(2, true, false, 0f, pivot) * Vector3.up;
            Assert.Less(Vector3.Dot(idle, BrickWallHammerPose.HitDirection(2, pivot)), 0.999f, "휘두르기 전엔 맞힐 자리를 겨누지 않는다");
        }

        [TestCase(0, 4)]
        [TestCase(1, 4)]
        [TestCase(2, 4)]
        [TestCase(3, 8)]
        public void 카메라는_내_탑_앞면을_화면_가운데_근처에_둔다(int seat, int n)
        {
            var go = new GameObject("TestCam");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = BrickWallCameraPose.FieldOfView;
                cam.aspect = 2532f / 1170f;
                BrickWallCameraPose.Place(seat, n, 0f, out var pos, out var rot);
                cam.transform.SetPositionAndRotation(pos, rot);
                var v = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(seat, n));
                Assert.Greater(v.z, 0f);
                Assert.That(v.x, Is.InRange(0.4f, 0.6f), "가로 가운데");
                Assert.That(v.y, Is.InRange(0.5f, 0.58f), "맨 아래 벽돌은 화면 높이의 50~58%");
                //  받침대가 높아져 넷째·다섯째 벽돌은 위로 걸친다. 셋째까지는 보여야 한다.
                var top = cam.WorldToViewportPoint(BrickWallLayout.TowerTopWorld(seat, n, 3));
                Assert.Less(top.y, 1f, "셋째 벽돌 꼭대기까지 화면 안");
                //  내 몸 머리(치비 약 1.4 m)가 맨 아래 벽돌 아래 모서리보다 화면에서 아래에 있다 — 글자를 안 가린다.
                var head = cam.WorldToViewportPoint(BrickWallSeats.BodyPos(seat, n) + Vector3.up * BrickWallTests_ChibiHeadTop);
                var brickBottom = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(seat, n) + Vector3.down * (BrickWallLayout.BrickH * 0.5f));
                Assert.Less(head.y, brickBottom.y, "머리가 벽돌 글자를 가리지 않는다");
                var feet = cam.WorldToViewportPoint(BrickWallSeats.BodyPos(seat, n));
                Assert.Greater(feet.y, -0.05f, "발이 화면 아래로 많이 잘리지 않는다");
                //  양옆 선수(탑 둘레 옆자리)가 화면 안에 보인다.
                int left = (seat + 1) % n, right = (seat + n - 1) % n;
                foreach (int other in new[] { left, right })
                {
                    var o = cam.WorldToViewportPoint(BrickWallSeats.BodyPos(other, n));
                    if (n == 4) Assert.That(o.x, Is.InRange(0f, 1f), "옆 선수 보임");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 글자_패널은_앞면_판_겉면보다_앞에_있다()
        {
            //  안쪽이면 판에 가려 글자가 안 보인다(12-04 판: 테두리만 보이고 글자가 빠졌다).
            float frontOuter = BrickWallLayout.FrontZ + BrickWallLayout.FrontThickness * 0.5f;
            Assert.That(BrickWallLayout.FaceZ, Is.GreaterThan(frontOuter + 0.003f));
        }

        [Test]
        public void 흔들림은_0_35초에_걸쳐_사라진다()
        {
            Assert.AreEqual(1f, BrickWallCameraPose.Shake(0f), 1e-5f);
            Assert.AreEqual(0f, BrickWallCameraPose.Shake(0.35f), 1e-5f);
            Assert.AreEqual(0f, BrickWallCameraPose.Shake(3f), 1e-5f);
        }

        private static BrickPlayer Player(long lastTick, int idx, bool ok)
        {
            var m = new BrickMatch(7, 40);
            var p = m.AddPlayer("a");
            p.Idx = idx;
            p.LastTick = lastTick;
            p.LastDir = 2;
            p.LastOk = ok;
            return p;
        }

        [Test]
        public void 처음_본_선수의_쓸기는_알리지_않고_새_틱만_한_번씩_알린다()
        {
            var tracker = new BrickSwingTracker();
            var p = Player(10, 3, true);
            Assert.IsFalse(tracker.Detect(p, out _), "처음 본 선수");
            Assert.IsFalse(tracker.Detect(p, out _), "같은 틱");

            p.LastTick = 12;
            p.Idx = 4;
            Assert.IsTrue(tracker.Detect(p, out var swing));
            Assert.IsTrue(swing.Broke, "맞아서 칸이 줄었다");
            Assert.AreEqual(2, swing.Dir);
            Assert.IsFalse(tracker.Detect(p, out _), "같은 쓸기를 두 번 알리지 않는다");

            p.LastTick = 11;   // 보정으로 틱이 뒤로 갔다
            Assert.IsFalse(tracker.Detect(p, out _));
            p.LastTick = 12;
            Assert.IsFalse(tracker.Detect(p, out _), "뒤로 갔다 돌아온 같은 쓸기도 새로 알리지 않는다");
        }

        [Test]
        public void 틀린_쓸기와_방해_벽돌_첫_방은_깨짐이_아니다()
        {
            var tracker = new BrickSwingTracker();
            var p = Player(10, 3, true);
            tracker.Detect(p, out _);
            p.LastTick = 14;
            p.LastOk = false;
            Assert.IsTrue(tracker.Detect(p, out var miss));
            Assert.IsFalse(miss.Ok);
            Assert.IsFalse(miss.Broke);
            p.LastTick = 16;
            p.LastOk = true;   // 칸이 안 줄었다 = 방해 벽돌 첫 방
            Assert.IsTrue(tracker.Detect(p, out var junkHit));
            Assert.IsFalse(junkHit.Broke);
        }

        [Test]
        public void 조각은_두_번_깨져도_처음_만든_상자를_다시_쓴다()
        {
            var root = new GameObject("ShardRoot");
            var mat = CardRushDraw.Opaque("t", Color.white);
            try
            {
                var pool = new BrickWallShardPool(root.transform, mat);
                var first = new List<Transform>();
                for (int i = 0; i < 10; i++) first.Add(pool.Take(Vector3.zero, Color.red));
                Assert.AreEqual(10, pool.Made);
                foreach (var t in first) pool.Release(t);
                Assert.AreEqual(10, pool.Free);
                for (int i = 0; i < 10; i++)
                {
                    var t = pool.Take(Vector3.one, Color.blue);
                    Assert.IsTrue(first.Contains(t), "숨겨 둔 것을 다시 쓴다");
                    Assert.IsTrue(t.gameObject.activeSelf);
                }
                Assert.AreEqual(10, pool.Made, "새로 만들지 않는다");
                Assert.AreEqual(0, pool.Free);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mat);
            }
        }

        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static int StarCount()
        {
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name == "Star") n++;
            }
            return n;
        }

        [Test]
        public void 나간_선수의_별은_같이_지워진다()
        {
            var state = new BrickWallClientState(new Store());
            var two = new BrickMatch(42, 40);
            two.AddPlayer("me");
            two.AddPlayer("other");
            two.Start(0);
            state.Apply(BrickWallWire.ToWire(two, 1));
            var view = new BrickWallHammerView(state, null, null, new ActorRegistry());
            int before = StarCount();
            try
            {
                view.Start();
                view.Refresh();
                Assert.AreEqual(before + 6, StarCount(), "선수 둘 × 별 셋");

                var one = new BrickMatch(42, 40);
                one.AddPlayer("me");
                one.Start(0);
                state.Apply(BrickWallWire.ToWire(one, 2));
                view.Refresh();
                Assert.AreEqual(before + 3, StarCount(), "나간 선수의 별 셋이 사라진다");
            }
            finally
            {
                view.Dispose();
            }
            Assert.AreEqual(before, StarCount(), "Dispose 뒤엔 하나도 안 남는다");
        }
    
        // ---------------------------------------------------------------- 모습(시안 v5)

        [Test]
        public void 둥근_벽돌_메시는_지금_벽돌_크기_그대로이고_면이_바깥을_본다()
        {
            var size = new Vector3(BrickWallLayout.BrickW, BrickWallLayout.BrickH, BrickWallLayout.BrickD);
            var mesh = BrickWallLook.RoundedBoxMesh(size, BrickWallLook.BrickCorner);
            try
            {
                var v = mesh.vertices;
                var n = mesh.normals;
                Assert.Greater(v.Length, 24, "모서리를 둥글리려면 상자보다 정점이 많다");
                Assert.AreEqual(v.Length, n.Length, "정점마다 법선");
                mesh.RecalculateBounds();
                Assert.That(Vector3.Distance(mesh.bounds.size, size), Is.LessThan(1e-4f), "경계 상자 = 지금 벽돌 크기");
                Assert.That(mesh.bounds.center.magnitude, Is.LessThan(1e-4f), "가운데가 원점");
                for (int i = 0; i < v.Length; i++)
                {
                    Assert.AreEqual(1f, n[i].magnitude, 1e-3f);
                    Assert.Greater(Vector3.Dot(n[i], v[i]), 0f, "법선이 바깥");
                }
                //  모서리가 실제로 깎였다: 상자 꼭짓점 자리엔 정점이 없다.
                var corner = size * 0.5f;
                foreach (var p in v) Assert.Greater(Vector3.Distance(p, corner), 0.01f);
                //  감는 순서가 법선과 맞다(뒤집히면 안 보인다).
                var t = mesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (face.sqrMagnitude < 1e-12f) continue;
                    Assert.Greater(Vector3.Dot(face, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]), 0f, "삼각형 " + i / 3);
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void 앞면_판은_바깥에서_보이고_글자_패널_뒤에_있다()
        {
            var mesh = BrickWallLook.PlateMesh(1f, 0.4f);
            try
            {
                var v = mesh.vertices;
                var t = mesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Assert.Greater(Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).z, 0f, "+z(몸 쪽)에서 앞면");
                }
                //  바깥에서 보면 +x가 화면 왼쪽 — 텍스처 왼쪽(u=0)이 거기 있어야 그림이 안 뒤집힌다.
                var uv = mesh.uv;
                for (int i = 0; i < v.Length; i++) Assert.AreEqual(v[i].x > 0f ? 0f : 1f, uv[i].x, 1e-5f);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
            Assert.Less(BrickWallLayout.FrontZ, BrickWallLayout.FaceZ);
        }

        [Test]
        public void 망치는_자루_끝에_내_색_띠를_두른_통머리()
        {
            var parent = new GameObject("HammerTest");
            var kit = BrickWallLook.HammerKit.Create();
            try
            {
                var parts = BrickWallLook.BuildHammer(parent.transform, kit, Color.red, new MaterialPropertyBlock());
                Assert.AreEqual(BrickWallHammerPose.HandleLength, parts.Head.localPosition.y, 1e-5f, "머리는 자루 끝");
                Assert.IsTrue(parts.Scale.IsChildOf(parts.Root) && parts.Head.IsChildOf(parts.Scale), "늘이고 줄일 때 머리도 같이");
                var barrel = parts.Head.Find("Barrel").GetComponent<MeshRenderer>();
                Assert.Greater(barrel.bounds.size.x, barrel.bounds.size.y * 1.3f, "통머리의 긴 축은 머리의 x축");
                var block = new MaterialPropertyBlock();
                parts.Head.Find("Band").GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.AreEqual(Color.red, block.GetColor("_BaseColor"), "띠는 내 색");
            }
            finally
            {
                Object.DestroyImmediate(parent);
                kit.Destroy();
            }
        }

        private static BrickWallClientState StateWith(int n, int mySeat)
        {
            var state = new BrickWallClientState(new Store());
            var m = new BrickMatch(42, 40);
            for (int i = 0; i < n; i++) m.AddPlayer(i == mySeat ? "me" : "p" + i);
            m.Start(0);
            state.Apply(BrickWallWire.ToWire(m, 1));
            return state;
        }

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 1, 2532f / 1170f)]
        [TestCase(4, 3, 16f / 9f)]
        [TestCase(8, 5, 2532f / 1170f)]
        [TestCase(8, 2, 16f / 9f)]
        public void 경기장_장식은_카메라와_내_탑_사이를_비운다(int n, int seat, float aspect)
        {
            var state = StateWith(n, seat);
            Assert.AreEqual(seat, state.Me.Seat);
            var decor = new BrickWallArenaDecor(state);
            var camGo = new GameObject("TestCam");
            try
            {
                decor.Start();
                decor.Refresh();
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = BrickWallCameraPose.FieldOfView;
                cam.aspect = aspect;
                BrickWallCameraPose.Place(seat, n, 0f, out var pos, out var rot);
                cam.transform.SetPositionAndRotation(pos, rot);

                //  내 탑(받침대 바닥 ~ 다섯 칸 꼭대기, 받침대 폭)이 화면에서 차지하는 네모와 가장 가까운 깊이.
                var frame = Matrix4x4.TRS(BrickWallSeats.TowerPos(seat, n), BrickWallLayout.FrameRotation(seat, n), Vector3.one);
                float hx = BrickWallLayout.BrickW * 0.5f + 0.2f, hz = BrickWallLayout.BrickD * 0.5f + 0.2f, top = BrickWallLayout.TowerTopY(5);
                var min = new Vector2(1e9f, 1e9f);
                var max = new Vector2(-1e9f, -1e9f);
                float nearest = 1e9f;
                foreach (float x in new[] { -hx, hx })
                    foreach (float y in new[] { 0f, top })
                        foreach (float z in new[] { -hz, hz })
                        {
                            var vp = cam.WorldToViewportPoint(frame.MultiplyPoint3x4(new Vector3(x, y, z)));
                            Assert.Greater(vp.z, 0f);
                            min = Vector2.Min(min, vp);
                            max = Vector2.Max(max, vp);
                            nearest = Mathf.Min(nearest, vp.z);
                        }
                min -= Vector2.one * 0.03f;
                max += Vector2.one * 0.03f;

                int checkedVerts = 0, onScreen = 0;
                foreach (var f in decor.Root.GetComponentsInChildren<MeshFilter>())
                {
                    var l2w = f.transform.localToWorldMatrix;
                    foreach (var v in f.sharedMesh.vertices)
                    {
                        var vp = cam.WorldToViewportPoint(l2w.MultiplyPoint3x4(v));
                        checkedVerts++;
                        if (vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f) onScreen++;
                        bool inFront = vp.z > 0f && vp.z < nearest;
                        bool overTower = vp.x > min.x && vp.x < max.x && vp.y > min.y && vp.y < max.y;
                        Assert.IsFalse(inFront && overTower, $"{f.name} 정점이 내 탑 앞을 가린다 (화면 {vp})");
                    }
                }
                //  양성 대조: 장식은 실제로 있고, 화면에도 보인다(건너편 관중석·깃발).
                Assert.Greater(decor.CrowdCount, 100);
                Assert.Greater(checkedVerts, 1000);
                Assert.Greater(onScreen, 100, "장식이 화면 안에 보인다");
            }
            finally
            {
                decor.Dispose();
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void 경기장_장식은_한_번만_짓고_Dispose하면_남지_않는다()
        {
            var state = StateWith(4, 0);
            var decor = new BrickWallArenaDecor(state);
            decor.Start();
            var root = decor.Root;
            decor.Refresh();
            int children = root.transform.childCount;
            decor.Refresh();
            Assert.AreEqual(children, root.transform.childCount, "프레임마다 새로 짓지 않는다");
            decor.Cheer(1f);
            decor.Dispose();
            Assert.IsTrue(root == null, "뿌리가 지워진다");
        }
}
}
