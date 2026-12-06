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
        public void 흔들림은_남은_시간만큼_작아지고_다_지나면_0()
        {
            Assert.AreEqual(Vector2.zero, BrickWallCameraPose.ShakeOffset(0f, 1.234f));
            Assert.AreEqual(Vector2.zero, BrickWallCameraPose.ShakeOffset(-1f, 1.234f));
            float peak = 0f;
            for (float t = 0f; t < 1f; t += 0.001f) peak = Mathf.Max(peak, Mathf.Abs(BrickWallCameraPose.ShakeOffset(0.35f, t).x));
            Assert.Greater(peak, 0.015f, "양성: 흔들린다");
            Assert.LessOrEqual(peak, 0.06f * 0.35f + 1e-5f, "약하게(옆 2 cm 남짓)");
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
        public void 망치는_자루_끝에_내_색_띠를_두른_쇠머리()
        {
            var parent = new GameObject("HammerTest");
            try
            {
                var parts = BrickWallLook.BuildHammer(parent.transform, Color.red, new MaterialPropertyBlock());
                Assert.AreEqual(BrickWallHammerPose.HandleLength, parts.Head.localPosition.y, 1e-3f, "머리는 자루 끝");
                var model = parts.Scale.Find("Hammer");
                Assert.NotNull(model, "Scale 밑에 FBX 인스턴스");
                Assert.IsTrue(parts.Scale.IsChildOf(parts.Root) && parts.Head.IsChildOf(model), "늘이고 줄일 때 머리도 같이");
                Assert.AreEqual("Head", parts.Iron.name);
                Assert.Greater(parts.Iron.bounds.size.x, parts.Iron.bounds.size.y * 1.3f, "쇠머리의 긴 축은 x축");
                var block = new MaterialPropertyBlock();
                parts.Band.GetPropertyBlock(block);
                Assert.AreEqual(Color.red, block.GetColor("_BaseColor"), "띠는 내 색");
                parts.Grip.GetPropertyBlock(block);
                Assert.AreEqual(Color.red, block.GetColor("_BaseColor"), "감김 띠는 내 색");
                parts.Iron.GetPropertyBlock(block);
                Assert.AreNotEqual(Color.red, block.GetColor("_BaseColor"), "쇠머리에는 내 색이 없다");
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
            Assert.IsNotNull(BrickWallModels.Hammer, "공유 자산은 살아 있다");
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
        private static readonly float StunSeconds = BrickConfig.StunTicks * BrickConfig.TickSeconds;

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
                        for (float t = 0f; t <= 1f; t += 0.005f)
                        {
                            //  틀리면 기절(0.6초) 동안 자기 머리를 치고, 풀리면 대기 자세로 돌아온다 — 그 전 구간도 잰다.
                            bool stunned = !ok && t < StunSeconds;
                            var pose = Swing(dir, ok, t, stunned: stunned, sinceStunEnd: stunned || ok ? 100f : t - StunSeconds);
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
                            else fx.Sparks(towerPos, frameRot, dir, mine);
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

        // ---------------------------------------------------------------- 틀림 개그·방해 상자·흔들림(Task 3)

        private static int WrongDir(BrickPlayer p) => (p.Current.Answer + 1) % 4;

        [Test]
        public void 기절_시작에_별과_새가_머리_위에_생기고_기절_끝_틱에_사라진다()
        {
            var state = StateWith(2, 0);
            var view = new BrickWallHammerView(state, null, null, new ActorRegistry());
            try
            {
                view.Start();
                view.Refresh(10f, 4.0, 4.0);
                Assert.IsFalse(view.Stun.IsShown("me"), "틀리기 전엔 없다");
                var me = state.Me;
                Assert.AreEqual(BrickSwipeResult.Miss, BrickMatch.ApplySwipe(me, WrongDir(me), 5));
                long end = me.StunUntilTick;
                Assert.AreEqual(5 + BrickConfig.StunTicks, end);

                view.Refresh(10.02f, 5.2, 5.2);
                Assert.IsTrue(view.Stun.IsShown("me"), "기절 시작에 나타난다");
                Assert.AreEqual(BrickWallStunFx.BirdCount, view.Stun.BirdsOf("me"), "내 머리 위엔 새 둘");
                view.Refresh(10.3f, 20.0, 20.0);
                var parts = new List<Renderer>();
                view.Stun.Visible("me", parts);
                Assert.Greater(parts.Count, BrickWallStunFx.StarCount + BrickWallStunFx.BirdCount, "별 셋·새 둘(새는 여러 조각)");
                var body = BrickWallSeats.BodyPos(0, 2);
                foreach (var r in parts)
                {
                    Assert.Greater(r.bounds.center.y, body.y + BrickWallTests_ChibiHeadTop, $"{r.name}가 머리 위");
                    var flat = r.bounds.center - body;
                    flat.y = 0f;
                    Assert.Less(flat.magnitude, 0.6f, $"{r.name}가 머리 둘레");
                }

                view.Refresh(10.5f, end - 0.01, end - 0.01);
                Assert.IsTrue(view.Stun.IsShown("me"), "끝 틱 직전까지 남는다");
                view.Refresh(10.52f, end, end);
                Assert.IsFalse(view.Stun.IsShown("me"), "기절 끝 틱에 사라진다");
                view.Stun.Visible("me", parts);
                Assert.AreEqual(0, parts.Count);

                //  남의 선수: 별만(작게), 새 없음. 남의 것은 남의 시계(원격 틱)로 가른다.
                var other = state.Match.Get("p1");
                Assert.AreEqual(BrickSwipeResult.Miss, BrickMatch.ApplySwipe(other, WrongDir(other), 50));
                view.Refresh(11f, 1000.0, 55.0);
                Assert.IsTrue(view.Stun.IsShown("p1"));
                Assert.AreEqual(0, view.Stun.BirdsOf("p1"));
                view.Refresh(11.1f, 55.0, 1000.0);
                Assert.IsFalse(view.Stun.IsShown("p1"), "남의 기절은 원격 틱으로 끝난다");
            }
            finally
            {
                view.Dispose();
            }
        }

        private static Rect BoundsRect(Camera cam, Bounds b)
        {
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (float x in new[] { b.min.x, b.max.x })
                foreach (float y in new[] { b.min.y, b.max.y })
                    foreach (float z in new[] { b.min.z, b.max.z })
                    {
                        Vector2 v = cam.WorldToViewportPoint(new Vector3(x, y, z));
                        min = Vector2.Min(min, v);
                        max = Vector2.Max(max, v);
                    }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static bool OnScreen(Rect r) => r.xMin >= 0f && r.yMin >= 0f && r.xMax <= 1f && r.yMax <= 1f;

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 2, 16f / 9f)]
        [TestCase(8, 3, 2532f / 1170f)]
        [TestCase(8, 6, 16f / 9f)]
        public void 기절_별과_새와_띠용은_얼굴판과_판_넷을_가리지_않는다(int n, int seat, float aspect)
        {
            var go = new GameObject("TestCam");
            var stun = new BrickWallStunFx(go.transform);
            try
            {
                var cam = MyCamera(go, seat, n, aspect);
                var face = BrickWallPopLayout.FaceRect(cam, seat, n);
                Vector2 brick = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(seat, n));
                var panels = new List<Rect>();
                BrickWallPopLayout.PanelRects(brick, aspect, panels);
                var body = BrickWallSeats.BodyPos(seat, n);
                var frame = BrickWallLayout.FrameRotation(seat, n);
                var parts = new List<Renderer>();
                int samples = 0;
                float highest = float.MinValue;
                for (float t = 0f; t < 1.5f; t += 0.01f)
                {
                    stun.Set("me", true, true, body, frame, 100f + t);
                    stun.Visible("me", parts);
                    foreach (var r in parts)
                    {
                        var rect = BoundsRect(cam, r.bounds);
                        Assert.IsFalse(rect.Overlaps(face), $"{t:0.00}초 {r.name} {rect}가 얼굴판 {face}을 가린다");
                        foreach (var p in panels) Assert.IsFalse(rect.Overlaps(p), $"{t:0.00}초 {r.name}가 판 {p}을 가린다");
                        highest = Mathf.Max(highest, rect.yMax);
                        samples++;
                    }
                }
                Assert.Greater(samples, 1000, "양성: 별·새를 많이 쟀다");
                Assert.Less(face.yMin - highest, 0.12f, "양성: 머리 위 바로 아래까지 올라온다(멀리 숨긴 게 아니다)");

                Vector2 head = cam.WorldToViewportPoint(body + Vector3.up * BrickWallPopLayout.HeadHeight);
                var boing = BrickWallPopLayout.Bounds(BrickWallPopLayout.BoingCenter(head), "띠용~", BrickWallPopLayout.BoingFont, aspect, rise: 0f);
                Assert.IsFalse(BrickWallPopLayout.Blocked(boing, cam, seat, n), $"띠용 {boing}");
                Assert.IsTrue(OnScreen(boing), "띠용 화면 안");
                Assert.Greater(boing.center.x, head.x, "띠용은 머리 오른쪽");
            }
            finally
            {
                stun.Dispose();
                Object.DestroyImmediate(go);
            }
        }

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 1, 16f / 9f)]
        [TestCase(8, 3, 2532f / 1170f)]
        [TestCase(8, 7, 16f / 9f)]
        public void 쓸기_안내_점선은_얼굴판_밖에서_시작해_판으로_간다(int n, int mySeat, float aspect)
        {
            //  실제 판(12-05)에서 점선이 얼굴판 안(글자 양옆)에서 시작해 글자 판 위로 그어졌다.
            var go = new GameObject("TestCam");
            try
            {
                var cam = MyCamera(go, mySeat, n, aspect);
                var face = BrickWallPopLayout.FaceRect(cam, mySeat, n);
                var size = BrickWallPopLayout.PanelSize(aspect);
                Vector2 vp = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(mySeat, n));
                var brick = new Vector2(vp.x * size.x, (1f - vp.y) * size.y);
                float faceHalf = Mathf.Max(110f, face.width * size.x * 0.5f);
                var centers = LOP.UI.BrickWallHudViewModel.PanelCenters(brick, size.x, size.y);
                int drawn = 0;
                for (int dir = 0; dir < 4; dir++)
                {
                    var from = LOP.UI.BrickWallHudViewModel.HintFrom(brick, faceHalf, dir);
                    var to = LOP.UI.BrickWallHudViewModel.HintTo(centers[dir], dir);
                    Assert.Greater(Mathf.Abs(to.x - brick.x), Mathf.Abs(from.x - brick.x), $"{dir}: 바깥(판) 쪽으로 간다");
                    for (float k = 0f; k <= 1.0001f; k += 0.02f)
                    {
                        var pt = Vector2.Lerp(from, to, k);
                        var v = new Vector2(pt.x / size.x, 1f - pt.y / size.y);
                        Assert.IsFalse(face.Contains(v), $"{dir} k={k:0.00} 점선 {v}이 얼굴판 {face} 위를 지난다");
                    }
                    if ((to - from).magnitude > 40f) drawn++;
                }
                Assert.AreEqual(4, drawn, "양성: 네 줄 다 그릴 만큼 길다");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 틀리면_불꽃이_옆면_바깥으로_튀고_0_17초_뒤_기절_사건이_한_번()
        {
            var state = StateWith(2, 0);
            var (view, events) = Towers(state);
            try
            {
                var me = state.Me;
                Assert.AreEqual(BrickSwipeResult.Miss, BrickMatch.ApplySwipe(me, WrongDir(me), 10));
                view.Refresh(1f, 0.02f);
                CollectionAssert.AreEqual(new[] { BrickWallFxKind.Miss }, events.ConvertAll(e => e.Kind));
                Assert.AreEqual(8, view.Pieces.LiveOf(BrickWallFx.Kind.Spark), "내 틀림 불꽃 여덟");

                var toFrame = Matrix4x4.TRS(BrickWallSeats.TowerPos(0, 2), BrickWallLayout.FrameRotation(0, 2), Vector3.one).inverse;
                int seen = 0;
                for (float t = 1.02f; t < 1.15f; t += 0.01f)
                {
                    view.Refresh(t, 0.01f);
                    foreach (var p in view.Pieces.Pieces(BrickWallFx.Kind.Spark))
                    {
                        if (!p.R.enabled) continue;
                        seen++;
                        var q = toFrame.MultiplyPoint3x4(p.T.position);
                        Assert.Greater(Mathf.Abs(q.x) - BrickWallFx.Radius(p), BrickWallLayout.BrickW * 0.5f, $"불꽃 {q}이 벽돌 옆면 바깥");
                    }
                }
                Assert.Greater(seen, 20, "양성: 불꽃이 보였다");
                Assert.AreEqual(0, events.FindAll(e => e.Kind == BrickWallFxKind.Stun).Count, "띠용은 아직");
                view.Refresh(1f + TowersBoing + 0.01f, 0.01f);
                var stuns = events.FindAll(e => e.Kind == BrickWallFxKind.Stun);
                Assert.AreEqual(1, stuns.Count);
                Assert.IsTrue(stuns[0].Mine);
                view.Refresh(1.5f, 0.02f);
                Assert.AreEqual(1, events.FindAll(e => e.Kind == BrickWallFxKind.Stun).Count, "한 번만");
            }
            finally
            {
                view.Dispose();
            }
        }

        private const float TowersBoing = BrickWallTowersView.BoingDelay;

        [Test]
        public void 흔들림은_맞힘과_입장_착지에선_0이고_내_틀림에서만_생긴다()
        {
            foreach (BrickWallFxKind kind in System.Enum.GetValues(typeof(BrickWallFxKind)))
                foreach (bool mine in new[] { true, false })
                {
                    float s = BrickWallCameraPose.ShakeFor(new BrickWallFxEvent { Kind = kind, Mine = mine });
                    bool want = mine && kind == BrickWallFxKind.Miss;
                    Assert.AreEqual(want, s > 0f, $"{kind} 내것={mine}");
                }

            var state = StateWith(2, 0);
            var (view, events) = Towers(state);
            var rig = new BrickWallCameraRig(null, state, view);
            try
            {
                rig.Start();
                float now = Time.time;
                var me = state.Me;
                BrickMatch.ApplySwipe(me, me.Current.Answer, 10);
                view.Refresh(1f, 0.02f, 10.0);
                Assert.IsTrue(events.Exists(e => e.Kind == BrickWallFxKind.Break && e.Mine), "양성: 맞혀서 깨졌다");
                Assert.AreEqual(0f, rig.ShakeLeft(now), "맞히면 흔들지 않는다");

                BrickMatch.ApplySwipe(me, WrongDir(me), 70);
                view.Refresh(1.3f, 0.02f, 70.0);
                Assert.AreEqual(BrickWallCameraPose.MissShakeSeconds, rig.ShakeLeft(now), 1e-4f, "내 틀림은 흔든다");
                Assert.AreEqual(0f, rig.ShakeLeft(now + 1f), "지나면 멈춘다");
            }
            finally
            {
                rig.Dispose();
                view.Dispose();
            }
        }

        [Test]
        public void 방해_상자_판_조각은_돌_판_조각을_다시_써도_검게_남지_않는다()
        {
            var root = new GameObject("FxRoot");
            var fx = new BrickWallFx(root.transform, 3u);
            try
            {
                var towerPos = BrickWallSeats.TowerPos(0, 4);
                var frame = BrickWallLayout.FrameRotation(0, 4);
                fx.Break(towerPos, frame, 0, false, Color.red, true);
                foreach (var p in fx.Pieces(BrickWallFx.Kind.Plate)) Assert.IsTrue(p.R.HasPropertyBlock(), "양성: 돌 판 조각은 검게 칠했다");
                for (int f = 0; f < 200; f++) fx.Step(1f / 60f);
                Assert.AreEqual(0, fx.Live);
                int made = fx.Made;
                fx.Break(towerPos, frame, 0, true, Color.red, true);
                Assert.AreEqual(made, fx.Made, "양성: 조각을 다시 썼다");
                Assert.Greater(fx.LiveOf(BrickWallFx.Kind.Plate), 0);
                foreach (var p in fx.Pieces(BrickWallFx.Kind.Plate)) Assert.IsFalse(p.R.HasPropertyBlock(), "상자 조각에 검은색이 남았다");
            }
            finally
            {
                fx.Dispose();
                Object.DestroyImmediate(root);
            }
        }

        // ---------------------------------------------------------------- 선수 입장

        /// <summary>출발 틱을 아는 클라 상태(월드가 알려 주는 출발 틱). live면 서버가 판을 연 뒤다.</summary>
        private static BrickWallClientState IntroState(int n, int mySeat, long gameplayStart, bool live = false)
        {
            var state = new BrickWallClientState(new Store(), () => gameplayStart);
            var m = new BrickMatch(42, 40);
            for (int i = 0; i < n; i++) m.AddPlayer(i == mySeat ? "me" : "p" + i);
            if (live) m.Start(BrickConfig.MatchStartTick(gameplayStart));
            state.Apply(BrickWallWire.ToWire(m, 1));
            return state;
        }

        [Test]
        public void 입장_진행도는_카운트다운_3초_앞_2_6초_구간이고_밖은_0과_1로_묶인다()
        {
            Assert.AreEqual(150, BrickWallIntro.CountdownTicks, "카운트다운 3초");
            Assert.AreEqual(2.6f, BrickWallIntro.Seconds, 1e-5f);
            long open = BrickConfig.MatchStartTick(1000);   //  1130 — 입장 850~980, 카운트다운 980~1130
            Assert.AreEqual(0f, BrickWallIntro.IntroProgress(0L, open));
            Assert.AreEqual(0f, BrickWallIntro.IntroProgress(849L, open), "구간 전");
            Assert.AreEqual(0f, BrickWallIntro.IntroProgress(850L, open), 1e-6f, "시작");
            Assert.AreEqual(0.5f, BrickWallIntro.IntroProgress(915L, open), 1e-6f, "가운데");
            Assert.AreEqual(1f, BrickWallIntro.IntroProgress(980L, open), 1e-6f, "끝");
            Assert.AreEqual(1f, BrickWallIntro.IntroProgress(5000L, open), "구간 뒤");
            Assert.AreEqual(0.25f, BrickWallIntro.IntroProgress(882.5, open), 1e-6f, "소수 틱은 부드럽게");
            Assert.AreEqual(0f, BrickWallIntro.IntroProgress(100L, long.MaxValue), "판 여는 틱을 모르면 입장 전");
        }

        [Test]
        public void 입장이_끝나는_틱에_3_2_1이_시작하고_판_여는_틱에_쾅()
        {
            const double dt = BrickConfig.TickSeconds;
            long g = 1000, open = BrickConfig.MatchStartTick(g);
            long introEnd = open - BrickWallIntro.CountdownTicks;
            Assert.AreEqual(1f, BrickWallIntro.IntroProgress(introEnd, open), 1e-6f);
            Assert.Less(BrickWallIntro.IntroProgress(introEnd - 1, open), 1f);
            var before = LOP.UI.RaceCountdown.At(open, dt, introEnd * dt - 0.001, true);
            Assert.AreEqual(LOP.UI.CountdownKind.Waiting, before.Kind, "입장 중엔 숫자가 없다");
            var three = LOP.UI.RaceCountdown.At(open, dt, introEnd * dt + 0.001, true);
            Assert.AreEqual(LOP.UI.CountdownKind.Number, three.Kind);
            Assert.AreEqual(3, three.Number, "입장이 끝나자마자 3");
            Assert.AreEqual(LOP.UI.CountdownKind.Number, LOP.UI.RaceCountdown.At(open, dt, open * dt - 0.001, true).Kind);
            Assert.AreEqual(LOP.UI.CountdownKind.Go, LOP.UI.RaceCountdown.At(open, dt, open * dt + 0.001, true).Kind, "판 여는 틱에 쾅");
        }

        [Test]
        public void 늦게_들어오면_입장을_건너뛰고_입장_도중이면_이어서_그린다()
        {
            var live = IntroState(2, 0, 1000, live: true);
            Assert.AreEqual(1f, BrickWallIntro.Progress(live, 2000.0), "판이 열린 뒤 들어옴 — 건너뜀");
            Assert.AreEqual(1f, BrickWallIntro.Progress(live, double.NaN), "틱을 몰라도 열린 판이면 건너뜀");
            var liveUnknown = IntroState(2, 0, long.MaxValue, live: false);
            liveUnknown.Apply(LiveWire(5));
            Assert.AreEqual(BrickPhase.Live, liveUnknown.Match.Phase, "준비: 서버는 이미 열었다");
            Assert.AreEqual(1f, BrickWallIntro.Progress(liveUnknown, 300.0), "출발 틱을 모른 채 다시 붙음 — 입장 안 보임");

            var waiting = IntroState(2, 0, 1000);
            Assert.AreEqual(0.5f, BrickWallIntro.Progress(waiting, 915.0), 1e-6f, "입장 도중 — 처음부터가 아니라 그 자리부터");
            Assert.AreEqual(1f, BrickWallIntro.Progress(waiting, 1100.0), "카운트다운 중 들어옴 — 입장 끝");
            var unknown = IntroState(2, 0, long.MaxValue);
            Assert.AreEqual(0f, BrickWallIntro.Progress(unknown, 50.0), "출발 틱 전 대기 — 입장 전");
            Assert.AreEqual(1f, BrickWallIntro.Progress(null, 50.0));
        }

        private static BrickWallStateToC LiveWire(int tick)
        {
            var m = new BrickMatch(42, 40);
            m.AddPlayer("me");
            m.AddPlayer("p1");
            m.Start(0);
            return BrickWallWire.ToWire(m, tick);
        }

        [Test]
        public void 탑은_자리_순서대로_0_55_더하기_0_16i초에_떨어지기_시작해_0_38초_뒤_닿는다()
        {
            Assert.AreEqual(8f, BrickWallIntro.DropHeight, 1e-5f, "시안 16의 반");
            float lastLand = -1f;
            for (int i = 0; i < 9; i++)
            {
                float start = 0.55f + i * 0.16f, land = start + 0.38f;
                float P(float seconds) => seconds / BrickWallIntro.Seconds;
                Assert.AreEqual(BrickWallIntro.DropHeight, BrickWallIntro.DropOffset(i, P(start - 0.01f)), 1e-4f, $"{i}: 떨어지기 전엔 하늘");
                Assert.AreEqual(BrickWallIntro.DropHeight * 0.25f, BrickWallIntro.DropOffset(i, P(start + 0.19f)), 1e-3f, $"{i}: 반쯤 — 떨어지듯 빨라진다");
                Assert.Greater(BrickWallIntro.DropOffset(i, P(land - 0.01f)), 0f, $"{i}: 닿기 직전");
                Assert.AreEqual(0f, BrickWallIntro.DropOffset(i, P(land + 0.001f)), 1e-4f, $"{i}: 닿았다");
                Assert.Greater(land, lastLand, "자리 순서대로");
                Assert.LessOrEqual(land, BrickWallIntro.Seconds, $"{i}: 입장 안에 닿는다");
                lastLand = land;
                Assert.AreEqual(0f, BrickWallIntro.DropOffset(i, 1f), "입장 끝(또는 건너뜀)엔 제자리");
            }
        }

        [TestCase(4, 0)] [TestCase(4, 3)] [TestCase(8, 5)] [TestCase(2, 1)]
        public void 입장_카메라는_넓게_돌다가_끝에_평소_자세와_같아진다(int n, int seat)
        {
            BrickWallCameraPose.Place(seat, n, 0f, 0f, out var pos, out var rot);
            BrickWallCameraPose.PlaceIntro(seat, n, 1f, out var endPos, out var endRot);
            Assert.Less(Vector3.Distance(pos, endPos), 1e-4f, "끝 자리 = 평소 자리");
            Assert.Less(Quaternion.Angle(rot, endRot), 0.01f, "끝 방향 = 평소 방향");

            BrickWallCameraPose.PlaceIntro(seat, n, 0f, out var startPos, out var startRot);
            Assert.AreEqual(BrickWallIntro.OrbitHeight, startPos.y, 1e-4f, "높이 시안 14의 반");
            float r = new Vector2(startPos.x, startPos.z).magnitude;
            Assert.AreEqual(BrickWallSeats.TowerRadius(n) + BrickWallIntro.OrbitExtraRadius, r, 1e-3f, "넓게");
            Assert.Greater(Vector3.Distance(startPos, pos), 5f, "양성: 시작은 평소 자리와 멀다");
            Assert.Greater(Vector3.Dot(startRot * Vector3.forward, -startPos.normalized), 0.5f, "원 가운데를 본다");
            float prevH = float.MaxValue;
            for (float p = 0f; p <= 1.0001f; p += 0.1f)
            {
                BrickWallCameraPose.PlaceIntro(seat, n, p, out var at, out _);
                Assert.LessOrEqual(at.y, prevH + 1e-4f, "내려오기만 한다");
                prevH = at.y;
            }
        }

        [Test]
        public void 입장_중_탑은_하늘에서_자리_순서로_한_번씩_쿵_닿고_늦게_온_사람에겐_쿵이_없다()
        {
            var state = IntroState(3, 0, 1000);
            long open = BrickConfig.MatchStartTick(1000);
            long begin = open - BrickConfig.IntroTicks - BrickWallIntro.CountdownTicks;
            var (view, events) = Towers(state);
            try
            {
                view.Refresh(1f, 0.02f, begin);
                var bottom = view.SlotOf("me", 0);
                var upper = view.SlotOf("me", 1);
                Assert.IsNotNull(bottom);
                Assert.AreEqual(BrickWallLayout.BrickCenterY(0) + BrickWallIntro.DropHeight, bottom.localPosition.y, 1e-4f, "입장 처음엔 하늘에");
                int idx = state.Me.Idx;
                float minUpper = 1f;
                int maxPuffs = 0;
                for (long t = begin; t <= begin + BrickConfig.IntroTicks; t++)
                {
                    view.Refresh(1f + (t - begin) * 0.02f, 0.02f, t);
                    minUpper = Mathf.Min(minUpper, upper.localScale.y);
                    maxPuffs = Mathf.Max(maxPuffs, view.Pieces.LiveOf(BrickWallFx.Kind.Puff));
                    Assert.AreEqual(Vector3.one, bottom.localScale, "맨 아래 벽돌 크기는 그대로");
                }
                var lands = events.FindAll(e => e.Kind == BrickWallFxKind.TowerLand);
                CollectionAssert.AreEqual(new[] { "me", "p1", "p2" }, lands.ConvertAll(e => e.EntityId), "자리 순서로 한 번씩");
                CollectionAssert.AreEqual(new[] { true, false, false }, lands.ConvertAll(e => e.Mine));
                Assert.Less(minUpper, 0.95f, "양성: 닿을 때 위쪽 벽돌이 납작해졌다");
                Assert.AreEqual(BrickWallLayout.BrickCenterY(0), bottom.localPosition.y, 1e-4f, "입장 뒤 제자리");
                Assert.AreEqual(idx, state.Me.Idx, "그림만 — 상태는 그대로");
                Assert.GreaterOrEqual(maxPuffs, 5, "착지 흙먼지(내 탑 다섯)");
            }
            finally
            {
                view.Dispose();
            }

            var (late, lateEvents) = Towers(state);
            try
            {
                late.Refresh(5f, 0.02f, open + 500);
                late.Refresh(5.02f, 0.02f, open + 501);
                Assert.AreEqual(BrickWallLayout.BrickCenterY(0), late.SlotOf("me", 0).localPosition.y, 1e-4f, "늦게 온 사람 — 처음부터 제자리");
                Assert.IsEmpty(lateEvents.FindAll(e => e.Kind == BrickWallFxKind.TowerLand), "쿵 없음");
            }
            finally
            {
                late.Dispose();
            }
        }

        [Test]
        public void 낡은_서버가_방해_칸을_보내도_탑은_상자_벽돌로_그리고_판은_아무_데나()
        {
            var m = new BrickMatch(42, 40);
            var serverMe = m.AddPlayer("me");
            m.AddPlayer("p1");
            m.Start(0);
            BrickMatch.InsertJunk(serverMe, 1);
            Assert.AreEqual(BrickSwipeResult.Hit, BrickMatch.ApplySwipe(serverMe, serverMe.Current.Answer, 5));
            var state = new BrickWallClientState(new Store());
            state.Apply(BrickWallWire.ToWire(m, 6));
            Assert.IsTrue(state.Me.Current.Junk, "준비: 서버가 보낸 지금 칸이 방해 상자");
            var (view, _) = Towers(state);
            try
            {
                view.Refresh(1f, 0.02f, 10.0);
                var body = view.SlotOf("me", 0).Find("Body").GetComponent<Renderer>();
                Assert.AreEqual("BrickWall_Crate", body.sharedMaterial.name, "상자 벽돌로 그린다");
                Assert.AreSame(BrickWallModels.Prop, view.SlotOf("me", 1).Find("Body").GetComponent<Renderer>().sharedMaterial, "양성 대조: 다음은 돌(FBX 재질)");
                foreach (var spec in LOP.UI.BrickWallHudViewModel.PanelsFor(state.Match, state.Me))
                    Assert.AreEqual(LOP.UI.BrickWallHudViewModel.JunkText, spec.Text);
            }
            finally
            {
                view.Dispose();
            }
        }

        private static BrickWallClientState JunkState(bool junk, long tick, BrickWallClientState reuse = null)
        {
            var m = new BrickMatch(42, 40);
            var me = m.AddPlayer("me");
            m.AddPlayer("p1");
            m.Start(0);
            if (junk)
            {
                BrickMatch.InsertJunk(me, 1);
                BrickMatch.ApplySwipe(me, me.Current.Answer, 5);
            }
            var state = reuse ?? new BrickWallClientState(new Store());
            state.Apply(BrickWallWire.ToWire(m, tick));
            return state;
        }

        [Test]
        public void 벽돌_몸은_FBX_벽돌_메시이고_앞판은_새_자리에_있다()
        {
            var state = JunkState(false, 6);
            var (view, _) = Towers(state);
            try
            {
                view.Refresh(1f, 0.02f, 10.0);
                var variants = new List<Mesh>();
                for (int i = 0; i < BrickWallModels.BrickVariants; i++) variants.Add(BrickWallModels.Brick(i));
                var slot = view.SlotOf("me", 0);
                Assert.Contains(slot.Find("Body").GetComponent<MeshFilter>().sharedMesh, variants, "Body는 FBX 벽돌");
                Assert.AreEqual(0.286f, slot.Find("Front").localPosition.z, 1e-5f);
                Assert.AreEqual(0.286f, BrickWallLayout.FrontZ, 1e-5f);
                Assert.Greater(slot.Find("Face").localPosition.z, slot.Find("Front").localPosition.z, "글자가 판보다 앞");
                var size = slot.Find("Front").GetComponent<MeshFilter>().sharedMesh.bounds.size;
                Assert.AreEqual(1.128f, size.x, 1e-3f);
                Assert.AreEqual(0.384f, size.y, 1e-3f);
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 상자_돌_상자로_바뀌어도_앞판과_글자_자리는_그대로()
        {
            var state = JunkState(true, 6);
            Assert.IsTrue(state.Me.Current.Junk, "준비: 방해 칸");
            var (view, _) = Towers(state);
            try
            {
                long tick = 6;
                foreach (bool junk in new[] { true, false, true, false })
                {
                    JunkState(junk, ++tick, state);
                    view.Refresh(1f + tick, 0.02f, 10.0 + tick);
                    var slot = view.SlotOf("me", 0);
                    var body = slot.Find("Body").GetComponent<Renderer>();
                    if (junk) Assert.AreEqual("BrickWall_Crate", body.sharedMaterial.name, "상자");
                    else Assert.AreSame(BrickWallModels.Prop, body.sharedMaterial, "돌");
                    Assert.AreEqual(body.GetComponent<MeshFilter>().sharedMesh.subMeshCount, body.sharedMaterials.Length, "서브메시마다 재질");
                    Assert.AreEqual(0.286f, slot.Find("Front").localPosition.z, 1e-5f, "앞판 z");
                    Assert.AreEqual(BrickWallLayout.FaceZ, slot.Find("Face").localPosition.z, 1e-5f, "글자 z");
                    Assert.AreEqual(0f, slot.Find("Front").localPosition.x, 1e-5f);
                    Assert.AreEqual(0f, slot.Find("Front").localPosition.y, 1e-5f);
                }
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 받침대는_FBX_하나이고_Trim에_자리_색이_칠해진다_뷰를_지워도_공유_자산은_산다()
        {
            var state = JunkState(false, 6);
            var (view, _) = Towers(state);
            try
            {
                view.Refresh(1f, 0.02f, 10.0);
                var root = GameObject.Find("BrickWallTowers").transform.Find("Tower_" + state.Me.Seat);
                Assert.IsNotNull(root);
                Assert.IsNull(root.Find("PedestalBase"), "옛 상자 받침대는 없다");
                Transform trim = null;
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == "Trim") trim = t;
                Assert.IsNotNull(trim, "받침대 Trim");
                var mpb = new MaterialPropertyBlock();
                trim.GetComponent<Renderer>().GetPropertyBlock(mpb);
                var want = TriGrabPalette.Seat(state.Me.Seat);
                var got = mpb.GetColor("_BaseColor");
                Assert.AreEqual(want.r, got.r, 1e-3f);
                Assert.AreEqual(want.g, got.g, 1e-3f);
                Assert.AreEqual(want.b, got.b, 1e-3f);
            }
            finally
            {
                view.Dispose();
            }
            Assert.IsNotNull(BrickWallModels.Brick(0), "공유 메시는 안 지운다");
            Assert.IsNotNull(BrickWallModels.Pedestal);
            Assert.IsNotNull(BrickWallModels.Prop);
        }

        [Test]
        public void 입장_이름표는_탑이_닿을_즈음_튀어나오고_제목은_처음과_끝에_흐려진다()
        {
            float P(float seconds) => seconds / BrickWallIntro.Seconds;
            for (int i = 0; i < 4; i++)
            {
                float at = 0.55f + i * 0.16f + 0.3f;
                Assert.AreEqual(0f, BrickWallIntro.ChipScale(i, P(at - 0.01f)), $"{i}: 아직");
                Assert.AreEqual(0.5f, BrickWallIntro.ChipScale(i, P(at + 0.0001f)), 0.01f, $"{i}: 0.5배로 나온다");
                Assert.AreEqual(1.15f, BrickWallIntro.ChipScale(i, P(at + 0.12f)), 0.01f, $"{i}: 튄다");
                Assert.AreEqual(1f, BrickWallIntro.ChipScale(i, P(at + 0.3f)), 1e-5f, $"{i}: 가라앉는다");
            }
            Assert.AreEqual(0f, BrickWallIntro.TitleAlpha(0f), 1e-5f);
            Assert.AreEqual(1f, BrickWallIntro.TitleAlpha(0.5f), 1e-5f);
            Assert.AreEqual(0f, BrickWallIntro.TitleAlpha(1f), 1e-5f);
            Assert.AreEqual(0.6f, BrickWallIntro.TitleScale(0f), 1e-5f);
            Assert.AreEqual(1f, BrickWallIntro.TitleScale(0.5f), 1e-5f);
        }

        private static void EndMatch(BrickWallClientState state)
            => state.Match.Restore(BrickPhase.Over, state.Match.StartTick, state.Match.EndTick, state.Match.Version + 1);

        [Test]
        public void 띠용은_기절_끝_틱에_꺼지고_판이_끝나면_기절_사건도_없다()
        {
            var state = StateWith(2, 0);
            var (view, events) = Towers(state);
            try
            {
                var me = state.Me;
                Assert.AreEqual(BrickSwipeResult.Miss, BrickMatch.ApplySwipe(me, WrongDir(me), 10));
                long end = me.StunUntilTick;
                view.Refresh(1f, 0.02f, 10.0);
                Assert.IsFalse(view.BoingShown, "0.17초 전엔 없다");
                view.Refresh(1.2f, 0.02f, 18.0);
                Assert.IsTrue(view.BoingShown, "양성: 띠용이 떴다");
                view.Refresh(1.6f, 0.02f, end - 0.01);
                Assert.IsTrue(view.BoingShown, "끝 틱 직전까지");
                view.Refresh(1.61f, 0.02f, end);
                Assert.IsFalse(view.BoingShown, "기절 끝 틱에 꺼진다");

                //  늦게 온 상태가 기절을 일찍 끝내면(보정) 그 틱에 꺼진다.
                Assert.AreEqual(BrickSwipeResult.Miss, BrickMatch.ApplySwipe(me, WrongDir(me), 50));
                view.Refresh(2f, 0.02f, 50.0);
                view.Refresh(2.2f, 0.02f, 55.0);
                Assert.IsTrue(view.BoingShown);
                me.StunUntilTick = 56;
                view.Refresh(2.25f, 0.02f, 56.0);
                Assert.IsFalse(view.BoingShown, "보정으로 일찍 풀리면 같이 꺼진다");

                //  띠용 전에 판이 끝나면 Stun 사건도 글자도 없다.
                Assert.AreEqual(BrickSwipeResult.Miss, BrickMatch.ApplySwipe(me, WrongDir(me), 100));
                view.Refresh(3f, 0.02f, 100.0);
                int stuns = events.FindAll(e => e.Kind == BrickWallFxKind.Stun).Count;
                EndMatch(state);
                view.Refresh(3.2f, 0.02f, 105.0);
                Assert.AreEqual(stuns, events.FindAll(e => e.Kind == BrickWallFxKind.Stun).Count, "판이 끝난 뒤엔 기절 사건이 없다");
                Assert.IsFalse(view.BoingShown);
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 기절_중_판이_끝나면_별과_새와_흔들림을_거둔다()
        {
            var state = StateWith(2, 0);
            var hammers = new BrickWallHammerView(state, null, null, new ActorRegistry());
            var (towers, _) = Towers(state);
            var rig = new BrickWallCameraRig(null, state, towers);
            try
            {
                hammers.Start();
                rig.Start();
                float now = Time.time;
                var me = state.Me;
                Assert.AreEqual(BrickSwipeResult.Miss, BrickMatch.ApplySwipe(me, WrongDir(me), 5));
                towers.Refresh(1f, 0.02f, 5.0);
                hammers.Refresh(1f, 6.0, 6.0);
                Assert.IsTrue(hammers.Stun.IsShown("me"), "양성: 기절 별");
                Assert.Greater(rig.ShakeLeft(now), 0f, "양성: 흔들림");

                EndMatch(state);
                hammers.Refresh(1.05f, 7.0, 7.0);
                Assert.IsFalse(hammers.Stun.IsShown("me"), "판이 끝나면 별·새를 거둔다");
                Assert.AreEqual(0, hammers.Stun.BirdsOf("me"));
                Assert.AreEqual(0f, rig.ShakeLeft(now), "판이 끝나면 흔들림도 멈춘다");
                Assert.AreEqual(Vector2.zero, rig.ShakeAt(now));
            }
            finally
            {
                rig.Dispose();
                towers.Dispose();
                hammers.Dispose();
            }
        }
}
}
