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
        public void 내려앉기는_한_칸에서_시작해_떨어지듯_빨라져_0_11초에_0()
        {
            Assert.AreEqual(0.11f, BrickWallLayout.DropSeconds, 1e-6f);
            Assert.AreEqual(BrickWallLayout.BrickH + BrickWallLayout.Gap, BrickWallLayout.DropOffset(0f), 1e-5f);
            Assert.Less(BrickWallLayout.DropOffset(0.06f), BrickWallLayout.DropOffset(0.02f));
            Assert.Greater(BrickWallLayout.DropOffset(0.06f), 0f);
            float early = BrickWallLayout.DropOffset(0f) - BrickWallLayout.DropOffset(0.03f);
            float late = BrickWallLayout.DropOffset(0.06f) - BrickWallLayout.DropOffset(0.09f);
            Assert.Greater(late, early, "떨어지듯 갈수록 빨라진다");
            Assert.Greater(BrickWallLayout.DropOffset(0.105f), 0f);
            Assert.AreEqual(0f, BrickWallLayout.DropOffset(0.11f), 1e-5f);
            Assert.AreEqual(0f, BrickWallLayout.DropOffset(5f), 1e-5f);
        }

        [TestCase(0, -1, true)]
        [TestCase(1, -1, false)]
        [TestCase(2, 1, true)]
        [TestCase(3, 1, false)]
        public void 맞힐_자리는_쓴_쪽_반대편_옆면_바깥(int dir, int screenSide, bool lowerHalf)
        {
            var hit = BrickWallHammerPose.HitPoint(dir);
            float centerY = BrickWallLayout.BrickCenterY(0);
            //  오른쪽으로 쓸면(+1) 화면 왼쪽 옆면을 친다. 화면 오른쪽은 틀 -x.
            Assert.AreEqual(screenSide == 1 ? 1 : -1, Mathf.Sign(hit.x), "쓴 쪽의 반대편");
            Assert.Greater(Mathf.Abs(hit.x) - BrickWallHammerPose.HeadRadius, BrickWallLayout.BrickW * 0.5f, "머리가 옆면 바깥 — 얼굴판 위에 안 걸친다");
            Assert.AreEqual(lowerHalf, hit.y < centerY, "위쪽 답은 아래 옆, 아래쪽 답은 위 옆");
            Assert.GreaterOrEqual(hit.y, BrickWallLayout.PedestalH);
            Assert.LessOrEqual(hit.y, BrickWallLayout.PedestalH + BrickWallLayout.BrickH);
            Assert.Less(hit.z, BrickWallLayout.BrickD * 0.5f, "옆면 깊이 안쪽");
        }

        private static BrickWallHammerPose.Pose Swing(int dir, bool ok, float since, bool stunned = false, float sinceStunEnd = 100f)
            => BrickWallHammerPose.Solve(new BrickWallHammerPose.SwingState
            {
                Dir = dir, Ok = ok, Swung = true, Stunned = stunned, SinceStunEnd = sinceStunEnd, Since = since, Now = 1f,
                Body = BrickWallHammerPose.DefaultBody,
            });

        [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)]
        public void 맞는_순간_망치_머리가_옆면_자리에_닿고_긴_축이_세로로_선다(int dir)
        {
            var pose = Swing(dir, true, 0.05f);
            Assert.AreEqual(BrickWallHammerPose.SquashScale, pose.Scale, "치는 순간 납작");
            Assert.AreEqual(1f, pose.Lean, 1e-5f, "몸을 그쪽으로 끝까지 기울였다");
            Assert.Less(Vector3.Distance(pose.HeadCenter, BrickWallHammerPose.HitPoint(dir)), 0.02f, "머리 가운데가 옆면 자리에 닿는다");
            Assert.Greater(pose.HeadAxis.y, 0.5f, "머리 긴 축이 세로 쪽");
            Assert.Less(Mathf.Abs(pose.HeadAxis.x), 1e-3f, "머리가 얼굴판 쪽(좌우)으로 눕지 않는다");
            Assert.Less(Mathf.Abs(Vector3.Dot(pose.HeadAxis, pose.Rotation * Vector3.up)), 1e-4f, "머리는 손잡이에 수직");
            var stretch = Swing(dir, true, 0.015f);
            Assert.Greater(stretch.Scale.y, 1.1f, "휘두르기 시작에 길게 늘어난다");
            var idle = BrickWallHammerPose.Solve(new BrickWallHammerPose.SwingState { Dir = dir, Body = BrickWallHammerPose.DefaultBody });
            Assert.AreEqual(Vector3.one, idle.Scale);
            Assert.Greater(Vector3.Distance(idle.HeadCenter, BrickWallHammerPose.HitPoint(dir)), 0.5f, "휘두르기 전엔 벽돌 옆에 있지 않다");
        }

        [Test]
        public void 히트스톱은_망치_그림만_35ms_멈춘다()
        {
            Assert.AreEqual(0.02f, BrickWallHammerPose.VisualTime(0.02f), 1e-6f);
            Assert.AreEqual(0.04f, BrickWallHammerPose.VisualTime(0.04f), 1e-6f);
            Assert.AreEqual(0.04f, BrickWallHammerPose.VisualTime(0.06f), 1e-6f);
            Assert.AreEqual(0.04f, BrickWallHammerPose.VisualTime(0.074f), 1e-6f);
            Assert.AreEqual(0.165f, BrickWallHammerPose.VisualTime(0.2f), 1e-5f);
            //  맞힌 자세는 원래 0.07초까지 머문다 — 멈춤이 있어야 0.1초까지 그대로다.
            var a = Swing(2, true, 0.075f).Rotation;
            var b = Swing(2, true, 0.1f).Rotation;
            Assert.Greater(Mathf.Abs(Quaternion.Dot(a, b)), 0.99999f, "멈춘 동안 망치가 그대로");
            Assert.Less(Mathf.Abs(Quaternion.Dot(a, Swing(2, true, 0.3f).Rotation)), 0.999f, "멈춤이 끝나면 다시 돈다");
        }

        [Test]
        public void 히트스톱은_입력과_시뮬을_막지_않는다()
        {
            var state = StateWith(2, 0);
            var view = new BrickWallHammerView(state, null, null, new ActorRegistry());
            int changed = 0;
            state.Changed += () => changed++;
            float scale = Time.timeScale;
            try
            {
                view.Start();
                view.Refresh(10f);
                var me = state.Me;
                Assert.AreEqual(BrickSwipeResult.Hit, BrickMatch.ApplySwipe(me, me.Current.Answer, 5));
                view.Refresh(10f);   //  휘두르기 시작
                int idx = me.Idx;
                long last = me.LastTick;
                view.Refresh(10.075f);   //  맞힌 자세(원래 0.07초까지) + 멈춤 35 ms
                var frozen = view.HammerOf("me").rotation;
                view.Refresh(10.1f);
                Assert.Greater(Mathf.Abs(Quaternion.Dot(frozen, view.HammerOf("me").rotation)), 0.99999f, "양성: 그림은 멈춰 있다");
                view.Refresh(10.3f);
                Assert.Less(Mathf.Abs(Quaternion.Dot(frozen, view.HammerOf("me").rotation)), 0.999f, "양성: 멈춤 뒤엔 움직인다");
                Assert.AreEqual(scale, Time.timeScale, "게임 시간은 그대로");
                Assert.AreEqual(0, changed, "상태를 건드리지 않는다");
                Assert.AreEqual(idx, me.Idx);
                Assert.AreEqual(last, me.LastTick);
                Assert.AreEqual(BrickSwipeResult.Hit, BrickMatch.ApplySwipe(me, me.Current.Answer, 6), "다음 쓸기가 바로 들어간다");
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 틀리면_아래로_돌아_나와_정수리로_가고_기절이_풀리면_돌아온다()
        {
            var bonk = Swing(2, false, 0.4f, stunned: true);
            Assert.Greater(Vector3.Dot(bonk.Rotation * Vector3.up, BrickWallHammerPose.BonkDirection), 0.999f);
            var mid = Swing(2, false, 0.15f, stunned: true);
            Assert.Less(mid.HeadCenter.y, Swing(2, false, 0.06f, stunned: true).HeadCenter.y, "치고 나서 아래로 빠진다");
            var back = Swing(2, false, 2f, stunned: false, sinceStunEnd: 1f);
            Assert.Greater(Vector3.Dot(back.Rotation * Vector3.up, BrickWallHammerPose.IdleDirection), 0.999f);
            var okBack = Swing(2, true, 1f);
            Assert.Greater(Vector3.Dot(okBack.Rotation * Vector3.up, BrickWallHammerPose.IdleDirection), 0.999f, "맞힌 뒤엔 대기 자세로");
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

        // ---------------------------------------------------------------- 깨짐·망치·소리 글자·완주(시안 v5)

        private static Camera MyCamera(GameObject go, int seat, int n, float aspect)
        {
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = BrickWallCameraPose.FieldOfView;
            cam.aspect = aspect;
            BrickWallCameraPose.Place(seat, n, 0f, out var pos, out var rot);
            cam.transform.SetPositionAndRotation(pos, rot);
            return cam;
        }

        private static readonly float Phone = 2532f / 1170f, Wide = 16f / 9f;

        /// <summary>틀 좌표 점들이 화면에서 차지하는 네모.</summary>
        private static Rect ScreenRect(Camera cam, Matrix4x4 frame, IEnumerable<Vector3> local)
        {
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in local)
            {
                Vector2 v = cam.WorldToViewportPoint(frame.MultiplyPoint3x4(p));
                min = Vector2.Min(min, v);
                max = Vector2.Max(max, v);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static IEnumerable<Vector3> HeadCorners(BrickWallHammerPose.Pose pose)
        {
            var axis = pose.HeadAxis * (BrickWallHammerPose.HeadHalfLength * pose.Scale.x);
            var a = pose.Rotation * Vector3.forward * (BrickWallHammerPose.HeadRadius * pose.Scale.z);
            var b = pose.Rotation * Vector3.up * (BrickWallHammerPose.HeadRadius * pose.Scale.y);
            foreach (float i in new[] { -1f, 1f })
                foreach (float j in new[] { -1f, 1f })
                    foreach (float k in new[] { -1f, 1f })
                        yield return pose.HeadCenter + axis * i + a * j + b * k;
        }

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 0, 16f / 9f)]
        [TestCase(8, 3, 2532f / 1170f)]
        [TestCase(8, 6, 16f / 9f)]
        public void 휘두르는_전_구간에서_망치_머리가_얼굴판과_판_넷을_가리지_않는다(int n, int seat, float aspect)
        {
            var go = new GameObject("TestCam");
            try
            {
                var cam = MyCamera(go, seat, n, aspect);
                var frame = Matrix4x4.TRS(BrickWallSeats.TowerPos(seat, n), BrickWallLayout.FrameRotation(seat, n), Vector3.one);
                var face = BrickWallPopLayout.FaceRect(cam, seat, n);
                var panels = new List<Rect>();
                BrickWallPopLayout.PanelRects(cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(seat, n)), aspect, panels);
                int samples = 0;
                float closest = float.MaxValue;
                for (int dir = 0; dir < 4; dir++)
                    foreach (bool ok in new[] { true, false })
                        for (float t = 0f; t <= 0.8f; t += 0.005f)
                        {
                            var pose = Swing(dir, ok, t, stunned: !ok);
                            var head = ScreenRect(cam, frame, HeadCorners(pose));
                            Assert.IsFalse(head.Overlaps(face), $"방향 {dir} {(ok ? "맞힘" : "틀림")} {t:0.000}초: 망치 머리 {head}가 얼굴판 {face}을 가린다");
                            foreach (var p in panels) Assert.IsFalse(head.Overlaps(p), $"방향 {dir} {t:0.000}초: 망치 머리가 판 {p}을 가린다");
                            closest = Mathf.Min(closest, Mathf.Min(Mathf.Abs(head.xMin - face.xMax), Mathf.Abs(face.xMin - head.xMax)));
                            samples++;
                        }
                //  양성 대조: 정말 얼굴판 바로 옆까지 와서 쳤다(멀리서 휘둘러 통과한 게 아니다).
                Assert.Greater(samples, 1000);
                Assert.Less(closest, 0.03f, "치는 순간 머리가 얼굴판 옆에 붙는다");
                Assert.IsTrue(ScreenRect(cam, frame, HeadCorners(Swing(0, true, 0.05f))).Overlaps(new Rect(0f, 0f, 1f, 1f)), "망치가 화면 안");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 2, 16f / 9f)]
        [TestCase(8, 3, 2532f / 1170f)]
        [TestCase(8, 7, 16f / 9f)]
        public void 소리_글자는_탑_옆_위쪽에_뜨고_얼굴판과_판_넷을_가리지_않는다(int n, int seat, float aspect)
        {
            var go = new GameObject("TestCam");
            try
            {
                var cam = MyCamera(go, seat, n, aspect);
                Vector2 brick = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(seat, n));
                var face = BrickWallPopLayout.FaceRect(cam, seat, n);
                foreach (int side in new[] { -1, 1 })
                    foreach (string word in new[] { "쾅!", "퍽!", "빡!", "쩍!", "팅!" })
                    {
                        var c = BrickWallPopLayout.MyPopCenter(brick, side);
                        var r = BrickWallPopLayout.Bounds(c, word, BrickWallPopLayout.MyFont * 42f / 36f, aspect);
                        Assert.IsFalse(BrickWallPopLayout.Blocked(r, cam, seat, n), $"{word} {r}가 얼굴판·판을 가린다");
                        Assert.Greater(r.yMin, face.yMax, "얼굴판보다 위");
                        Assert.AreEqual(side, System.Math.Sign(c.x - brick.x), "망치가 친 쪽");
                        Assert.IsTrue(new Rect(0f, 0f, 1f, 1f).Contains(r.min) && new Rect(0f, 0f, 1f, 1f).Contains(r.max), "화면 안");
                    }
                //  양성 대조: 같은 검사가 얼굴판 위·판 위에 놓은 글자는 잡는다.
                Assert.IsTrue(BrickWallPopLayout.Blocked(BrickWallPopLayout.Bounds(brick, "쾅!", BrickWallPopLayout.MyFont, aspect), cam, seat, n));
                var panels = new List<Rect>();
                BrickWallPopLayout.PanelRects(brick, aspect, panels);
                Assert.IsTrue(BrickWallPopLayout.Blocked(BrickWallPopLayout.Bounds(panels[0].center, "팅!", BrickWallPopLayout.OtherFont, aspect), cam, seat, n));
                Assert.Less(panels[0].yMax, BrickWallPopLayout.MyPopCenter(brick, -1).y, "판 윗줄보다 위에 뜬다");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 깨짐_조각은_얼굴판_앞을_지나가지_않는다()
        {
            var root = new GameObject("FxRoot");
            var fx = new BrickWallFx(root.transform, 7u);
            try
            {
                var towerPos = BrickWallSeats.TowerPos(0, 4);
                var frameRot = BrickWallLayout.FrameRotation(0, 4);
                var toFrame = Matrix4x4.TRS(towerPos, frameRot, Vector3.one).inverse;
                float half = BrickWallLayout.BrickW * 0.5f, bottom = BrickWallLayout.PedestalH, top = bottom + BrickWallLayout.BrickH;
                float farthest = 0f;
                int visible = 0;
                for (int dir = 0; dir < 4; dir++)
                    foreach (bool junk in new[] { false, true })
                        foreach (bool mine in new[] { true, false })
                        {
                            if (junk) fx.Crack(towerPos, frameRot, dir, mine);
                            fx.Break(towerPos, frameRot, dir, junk, Color.red, mine);
                            for (int f = 0; f < 90; f++)
                            {
                                fx.Step(1f / 60f, Quaternion.identity);
                                foreach (BrickWallFx.Kind kind in System.Enum.GetValues(typeof(BrickWallFx.Kind)))
                                    foreach (var p in fx.Pieces(kind))
                                    {
                                        if (!p.R.enabled) continue;
                                        visible++;
                                        var q = toFrame.MultiplyPoint3x4(p.T.position);
                                        float r = BrickWallFx.Radius(p);
                                        farthest = Mathf.Max(farthest, Mathf.Abs(q.x));
                                        bool band = q.y + r > bottom && q.y - r < top;
                                        if (kind == BrickWallFx.Kind.Puff)
                                        {
                                            Assert.IsFalse(band && Mathf.Abs(q.x) - r < half, $"먼지 {q} r={r}가 얼굴판에 걸친다");
                                            continue;
                                        }
                                        bool front = q.z > BrickWallLayout.BrickD * 0.5f;
                                        Assert.IsFalse(front && band && Mathf.Abs(q.x) < half, $"방향 {dir} {kind} {q}가 얼굴판 앞을 지난다");
                                    }
                            }
                        }
                Assert.Greater(visible, 1000, "양성: 조각이 실제로 보였다");
                Assert.Greater(farthest, 1.5f, "양성: 조각이 옆으로 멀리 튀었다");
            }
            finally
            {
                fx.Dispose();
                Object.DestroyImmediate(root);
            }
        }

        private static (BrickWallTowersView view, List<BrickWallFxEvent> events) Towers(BrickWallClientState state)
        {
            var view = new BrickWallTowersView(state);
            var events = new List<BrickWallFxEvent>();
            view.Fx += e => events.Add(e);
            view.Start();
            view.Refresh(0f, 0f);
            return (view, events);
        }

        [Test]
        public void 연달아_스무_번_깨도_조각_수는_상한_안이고_다시_쓴다()
        {
            var state = StateWith(2, 0);
            var (view, events) = Towers(state);
            try
            {
                float now = 0f;
                int peak = 0, chunkPeak = 0;
                for (int i = 0; i < 20; i++)
                {
                    var me = state.Me;
                    int dir = me.Current.Junk ? 0 : me.Current.Answer;
                    BrickMatch.ApplySwipe(me, dir, 10 + i);
                    for (int f = 0; f < 6; f++)   //  0.1초 간격(사람이 낼 수 있는 가장 빠른 축)
                    {
                        now += 1f / 60f;
                        view.Refresh(now, 1f / 60f);
                        peak = Mathf.Max(peak, view.Pieces.Live);
                        chunkPeak = Mathf.Max(chunkPeak, view.Pieces.LiveOf(BrickWallFx.Kind.Chunk));
                        Assert.LessOrEqual(view.Pieces.Live, BrickWallFx.MaxLive);
                        for (int k = 0; k < BrickWallFx.Caps.Length; k++) Assert.LessOrEqual(view.Pieces.LiveOf((BrickWallFx.Kind)k), BrickWallFx.Caps[k]);
                    }
                }
                Assert.AreEqual(20, events.FindAll(e => e.Kind == BrickWallFxKind.Break && e.Mine).Count, "깨짐 스무 번");
                Assert.AreEqual(20, events.FindAll(e => e.Kind == BrickWallFxKind.Hit).Count);
                Assert.Greater(peak, 20, "양성: 조각이 겹쳐 쌓였다");
                Assert.AreEqual(BrickWallFx.Caps[(int)BrickWallFx.Kind.Chunk], chunkPeak, "양성: 덩어리는 상한까지 찼다(오래된 것을 다시 썼다)");
                Assert.LessOrEqual(view.Pieces.Made, BrickWallFx.MaxLive, "만든 조각도 상한 안");
                int made = view.Pieces.Made;
                for (int f = 0; f < 120; f++) view.Refresh(now += 1f / 60f, 1f / 60f);
                Assert.AreEqual(0, view.Pieces.Live, "다 사라진다");
                var again = state.Me;
                BrickMatch.ApplySwipe(again, again.Current.Answer, 100);
                view.Refresh(now += 0.1f, 0.1f);
                Assert.AreEqual(made, view.Pieces.Made, "다시 쓴다(새로 만들지 않는다)");
                Assert.Greater(view.Pieces.Live, 0);
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 탑은_깨진_순간_한_칸_위에서_0_11초에_내려앉는다()
        {
            var state = StateWith(2, 0);
            var (view, _) = Towers(state);
            try
            {
                var brick = GameObject.Find("BrickWallTowers").transform.Find("Tower_0");
                var me = state.Me;
                BrickMatch.ApplySwipe(me, me.Current.Answer, 10);
                view.Refresh(1f, 0.01f);
                float y0 = brick.GetChild(brick.childCount - 1).localPosition.y;
                view.Refresh(1.06f, 0.06f);
                float yMid = brick.GetChild(brick.childCount - 1).localPosition.y;
                view.Refresh(1.11f, 0.05f);
                float yEnd = brick.GetChild(brick.childCount - 1).localPosition.y;
                Assert.Greater(y0, yMid);
                Assert.Greater(yMid, yEnd);
                Assert.AreEqual(BrickWallLayout.BrickH + BrickWallLayout.Gap, y0 - yEnd, 1e-4f, "한 칸 내려앉았다");
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 방해_상자는_첫_방에_금_둘째_방에_깨진다()
        {
            var state = StateWith(2, 0);
            var (view, events) = Towers(state);
            try
            {
                var me = state.Me;
                BrickMatch.InsertJunk(me, 1);
                BrickMatch.ApplySwipe(me, me.Current.Answer, 10);
                view.Refresh(1f, 0.1f);
                Assert.IsTrue(me.Current.Junk);
                events.Clear();
                BrickMatch.ApplySwipe(me, 3, 12);
                view.Refresh(1.3f, 0.1f);
                CollectionAssert.AreEqual(new[] { BrickWallFxKind.Hit, BrickWallFxKind.Crack }, events.ConvertAll(e => e.Kind));
                Assert.IsTrue(events[1].Mine);
                events.Clear();
                BrickMatch.ApplySwipe(me, 1, 14);
                view.Refresh(1.6f, 0.1f);
                CollectionAssert.AreEqual(new[] { BrickWallFxKind.Hit, BrickWallFxKind.Break }, events.ConvertAll(e => e.Kind));
                Assert.IsTrue(events[1].Junk, "방해 상자가 깨졌다");
                events.Clear();
                BrickMatch.ApplySwipe(me, (me.Current.Answer + 1) % 4, 16);
                view.Refresh(1.9f, 0.1f);
                CollectionAssert.AreEqual(new[] { BrickWallFxKind.Miss }, events.ConvertAll(e => e.Kind));
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 다_허물면_완주_사건이_한_번_오고_색종이가_터진다()
        {
            var state = new BrickWallClientState(new Store());
            var m = new BrickMatch(42, 3);
            m.AddPlayer("me");
            m.AddPlayer("p1");
            m.Start(0);
            state.Apply(BrickWallWire.ToWire(m, 1));
            var (view, events) = Towers(state);
            try
            {
                var me = state.Me;
                for (int i = 0; i < 3; i++)
                {
                    Assert.IsFalse(me.Done);
                    BrickMatch.ApplySwipe(me, me.Current.Answer, 10 + i * 2);
                    view.Refresh(1f + i * 0.3f, 0.05f);
                }
                Assert.IsTrue(me.Done);
                view.Refresh(2f, 0.05f);
                view.Refresh(2.1f, 0.05f);
                var finishes = events.FindAll(e => e.Kind == BrickWallFxKind.Finish);
                Assert.AreEqual(1, finishes.Count, "완주는 한 번");
                Assert.IsTrue(finishes[0].Mine);
                Assert.Greater(view.Pieces.LiveOf(BrickWallFx.Kind.Confetti), 50, "내 색종이");
            }
            finally
            {
                view.Dispose();
            }
        }
}
}
