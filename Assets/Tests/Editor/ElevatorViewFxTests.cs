using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using E = LOP.Elevator;

namespace LOP.Tests
{
    /// <summary>엘리베이터 그림 — 칸 모습 결정, 상자 라벨 재사용, 연출(득점 글·흔들림), 겹치는 면.</summary>
    public class ElevatorViewFxTests
    {
        sealed class FakeBodies : ElevatorBodyLookup
        {
            public readonly Dictionary<string, Transform> Map = new Dictionary<string, Transform>();
            public override Transform Find(string id) => id != null && Map.TryGetValue(id, out var t) ? t : null;
        }

        sealed class FakeContext : IPlayerContext
        {
            public GameFramework.ISession session { get; set; }
            public string entityId { get; set; }
            public LOPActor actor { get; set; }
        }

        static E.ElevatorMatchState Live(int version = 0)
        {
            var s = new E.ElevatorMatchState { Phase = E.ElevatorPhase.Live, StartTick = 0, Capacity = 10, Version = version };
            return s;
        }

        // ---- 칸 모습 결정(순수)

        [Test]
        public void Decide_WallRedOnlyAfterOverloadResult_NotWhileOpenAndOver()
        {
            var car = new E.ElevatorCar { Floor = 4, Load = 12 };
            var open = ElevatorHallView.Decide(0, car, 10, true, 0, 200);
            Assert.AreEqual(ElevatorSignTone.Over, open.Tone, "열린 채 넘치면 글은 빨강");
            Assert.IsFalse(open.RedWall, "벽은 아직 안 빨갛다");

            car.LastResult = E.ElevatorCloseResult.Overload;
            var run = ElevatorHallView.Decide(0, car, 10, true, 0, 450);
            Assert.IsTrue(run.RedWall, "정원 초과로 닫혀 운행 중이면 벽이 빨강");
            car.LastResult = E.ElevatorCloseResult.Departed;
            Assert.IsFalse(ElevatorHallView.Decide(0, car, 10, true, 0, 450).RedWall);
        }

        [Test]
        public void Decide_CountdownTurnsRedUnderTwoSeconds_AndOnlyWhileOpen()
        {
            var car = new E.ElevatorCar { Floor = 4, Load = 3 };
            var early = ElevatorHallView.Decide(0, car, 10, true, 0, 100);   // 닫힘까지 300틱
            Assert.AreEqual("문 닫힘 6.0", early.Countdown);
            Assert.IsFalse(early.CountdownRed);
            var late = ElevatorHallView.Decide(0, car, 10, true, 0, 305);    // 95틱 남음
            Assert.IsTrue(late.CountdownRed);
            Assert.IsNull(ElevatorHallView.Decide(0, car, 10, true, 0, 450).Countdown, "운행 중엔 글이 없다");
        }

        [Test]
        public void Decide_BlankBeforeFirstStateAndInWaiting()
        {
            var car = new E.ElevatorCar { Floor = 4 };
            Assert.IsFalse(ElevatorHallView.Decide(0, car, 10, false, -1, 50).ShowSign);
            Assert.IsTrue(ElevatorHallView.Decide(0, car, 10, true, 0, 50).ShowSign);
        }

        [Test]
        public void LookKey_ChangesOnTenthsNotOnEveryTick()
        {
            long a = ElevatorHallView.LookKey(0, 3, true, 0, 100.0);
            long b = ElevatorHallView.LookKey(0, 3, true, 0, 101.0);
            Assert.AreEqual(a, b, "한 틱(0.02초)으로는 화면 값(0.1초)이 안 바뀐다");
            long c = ElevatorHallView.LookKey(0, 3, true, 0, 105.0);
            Assert.AreNotEqual(a, c, "0.1초가 지나면 바뀐다");
            Assert.AreNotEqual(a, ElevatorHallView.LookKey(0, 4, true, 0, 100.0), "판본이 오르면 바뀐다");
        }

        // ---- 상자 라벨 재사용(C1)

        [Test]
        public void BoxFace_HideThenReuse_ShowsNewLabelText()
        {
            var host = new GameObject("FaceHost");
            try
            {
                var face = ElevatorBoxFace.Create("F", host.transform);
                Assert.IsNotNull(face, "라벨 패널이 만들어진다");
                face.Show(Vector3.zero, Quaternion.identity, 1f, 3, 2);
                Assert.AreEqual("3층", face.FloorText);
                face.Hide();
                Assert.IsFalse(face.Visible);
                face.Show(Vector3.zero, Quaternion.identity, 1f, 5, 4);
                Assert.IsTrue(face.Visible);
                Assert.AreEqual("5층", face.FloorText, "숨겼다 다시 쓴 라벨이 새 값으로 바뀐다");
                Assert.AreEqual("4kg", face.KgText);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void BoxView_ReusedBoxKeepsRootActiveAndShowsNewLabel()
        {
            var state = new ElevatorClientState();
            var m = Live(0);
            m.Boxes.Add(new E.ElevatorBox { Id = 1, Floor = 3, Weight = 2, Pos = new System.Numerics.Vector2(1, 1) });
            SetState(state, m);
            var view = new ElevatorBoxView(state, new FakeBodies());
            try
            {
                view.Tick();
                view.Place();
                Assert.AreEqual(1, view.MadeBoxes);

                SetState(state, Live(1));   // 상자 없음 — 숨겨진다
                view.Place();
                foreach (var f in view.ActiveFaces()) Assert.Fail("쓰는 라벨이 없어야 한다");
                var rootGo = GameObject.Find("ElevatorBoxes");
                Assert.AreEqual(1, rootGo.transform.childCount, "상자 하나가 만들어져 있다");
                Assert.IsTrue(rootGo.transform.GetChild(0).gameObject.activeSelf,
                    "숨겨도 상자 루트는 켜 둔다(껐다 켜면 UIDocument 트리가 새로 지어져 라벨이 끊긴다)");

                var m2 = Live(2);
                m2.Boxes.Add(new E.ElevatorBox { Id = 2, Floor = 5, Weight = 4, Pos = new System.Numerics.Vector2(2, 0) });
                SetState(state, m2);
                view.Place();
                Assert.AreEqual(1, view.MadeBoxes, "숨겨 둔 상자를 다시 쓴다");
                int n = 0;
                foreach (var f in view.ActiveFaces())
                {
                    n++;
                    Assert.AreEqual("5층", f.FloorText);
                    Assert.AreEqual("4kg", f.KgText);
                    Assert.IsTrue(f.Visible);
                }
                Assert.AreEqual(1, n);
                var boxes = GameObject.Find("ElevatorBoxes");
                Assert.IsTrue(boxes.transform.GetChild(0).gameObject.activeSelf, "루트를 끄지 않는다(끄면 UIDocument 트리가 새로 지어진다)");
            }
            finally
            {
                view.Dispose();
                var left = GameObject.Find("ElevatorBoxes");
                if (left != null) Object.DestroyImmediate(left);
            }
        }

        static void SetState(ElevatorClientState state, E.ElevatorMatchState m)
        {
            var msg = new ElevatorStateToC { Version = m.Version, Phase = 1, StartTick = 0, Capacity = m.Capacity, Tick = 100 };
            foreach (var b in m.Boxes)
                msg.Boxes.Add(new ElevatorBoxWire { Id = b.Id, X = b.Pos.X, Z = b.Pos.Y, Weight = b.Weight, Floor = b.Floor, Holder = b.Holder });
            Assert.IsTrue(state.Apply(msg));
        }

        // ---- 연출

        [Test]
        public void Fx_PlusN_OnlyForTheScorer()
        {
            var bodies = new FakeBodies();
            var a = new GameObject("a"); var b = new GameObject("b");
            bodies.Map["a"] = a.transform; bodies.Map["b"] = b.transform;
            var hall = new ElevatorHallView(null, new ElevatorClientState());
            var fx = new ElevatorFxView(new ElevatorClientState(), new ElevatorCameraFit(null), hall, bodies, new FakeContext { entityId = "a" });
            try
            {
                var s0 = Live(0);
                s0.Players["a"] = new E.ElevatorPlayer { EntityId = "a" };
                s0.Players["b"] = new E.ElevatorPlayer { EntityId = "b" };
                fx.Observe(s0);
                Assert.AreEqual(0, fx.ActivePopTexts().Count, "첫 상태는 바탕일 뿐");

                var s1 = Live(1);
                s1.Players["a"] = new E.ElevatorPlayer { EntityId = "a" };
                s1.Players["b"] = new E.ElevatorPlayer { EntityId = "b", LastGain = 3, LastGainTick = 500 };
                fx.Observe(s1);
                var texts = fx.ActivePopTexts();
                Assert.AreEqual(1, texts.Count, "득점한 b 한 명만");
                Assert.AreEqual("+3", texts[0]);

                fx.Observe(s1);
                Assert.AreEqual(1, fx.ActivePopTexts().Count, "같은 판본을 다시 봐도 되풀이하지 않는다");
            }
            finally
            {
                Object.DestroyImmediate(a); Object.DestroyImmediate(b);
                fx.Dispose();
            }
        }

        [Test]
        public void Fx_PlusN_QueuedUntilBodyAppears()
        {
            var bodies = new FakeBodies();
            var hall = new ElevatorHallView(null, new ElevatorClientState());
            var fx = new ElevatorFxView(new ElevatorClientState(), new ElevatorCameraFit(null), hall, bodies, new FakeContext { entityId = "a" });
            var s0 = Live(0);
            s0.Players["b"] = new E.ElevatorPlayer { EntityId = "b" };
            fx.Observe(s0);
            var s1 = Live(1);
            s1.Players["b"] = new E.ElevatorPlayer { EntityId = "b", LastGain = 2, LastGainTick = 9 };
            fx.Observe(s1);
            Assert.AreEqual(new List<string> { "+2" }, fx.ActivePopTexts(), "몸을 못 찾아도 글을 버리지 않고 잠깐 둔다");
            fx.Dispose();
        }

        [Test]
        public void Fx_Overload_ShakesMyCameraOnlyIfIWasInThatCar_AndAlwaysShakesTheCar()
        {
            var hall = new ElevatorHallView(null, new ElevatorClientState());
            var inCar = new ElevatorFxView(new ElevatorClientState(), new ElevatorCameraFit(null), hall, new FakeBodies(), new FakeContext { entityId = "me" });
            var outside = new ElevatorFxView(new ElevatorClientState(), new ElevatorCameraFit(null), hall, new FakeBodies(), new FakeContext { entityId = "me" });

            inCar.NoteMyPosition(new System.Numerics.Vector2(E.ElevatorLayout.Car(0).CenterX, 5.5f));
            outside.NoteMyPosition(new System.Numerics.Vector2(0f, -2f));

            var before = Live(0);
            var after = Live(1);
            after.Cars[0].LastCloseTick = 400;
            after.Cars[0].LastResult = E.ElevatorCloseResult.Overload;
            foreach (var fx in new[] { inCar, outside })
            {
                fx.Observe(before);
                fx.Observe(after);
            }
            Assert.AreEqual(ElevatorFxView.MyShakeAmplitude, inCar.MyShake, 1e-5f, "그 칸에 있던 내 화면은 작게 흔들린다");
            Assert.AreEqual(0f, outside.MyShake, "칸 밖에 있던 사람 화면은 안 흔든다");
            Assert.Greater(hall.CarShakeStart(0), -1f, "칸은 늘 흔들린다");
            Assert.Less(hall.CarShakeStart(1), 0f, "다른 칸은 안 흔든다");
            inCar.Dispose(); outside.Dispose();
        }

        // ---- 겹치는 면

        [Test]
        public void Hall_NoTwoSolidsOverlapInVolume()
        {
            var view = new ElevatorHallView(null, new ElevatorClientState());
            try
            {
                view.Tick();
                var root = GameObject.Find("ElevatorHall");
                var rs = new List<Renderer>();
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                    if (r.name != "Ground" && r.name != "HallFloor") rs.Add(r);
                Assert.Greater(rs.Count, 20);
                for (int i = 0; i < rs.Count; i++)
                {
                    for (int j = i + 1; j < rs.Count; j++)
                    {
                        var a = rs[i].bounds; var b = rs[j].bounds;
                        float ox = Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x);
                        float oy = Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y);
                        float oz = Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z);
                        Assert.IsFalse(ox > 1e-4f && oy > 1e-4f && oz > 1e-4f, $"{rs[i].name} 와 {rs[j].name} 가 부피로 겹친다(같은 면이 깜빡인다)");
                    }
                }
            }
            finally
            {
                view.Dispose();
                var left = GameObject.Find("ElevatorHall");
                if (left != null) Object.DestroyImmediate(left);
            }
        }
    }
}
