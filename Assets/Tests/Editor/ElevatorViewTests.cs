using NUnit.Framework;
using UnityEngine;
using E = LOP.Elevator;

namespace LOP.Tests
{
    /// <summary>엘리베이터 그림의 순수 식 — 표시판 글, 상자 크기, 문 열림, 고정 카메라.</summary>
    public class ElevatorViewTests
    {
        private static E.ElevatorCar Car(int floor, int load, E.ElevatorCloseResult result = E.ElevatorCloseResult.None)
            => new E.ElevatorCar { Floor = floor, Load = load, LastResult = result };

        [Test]
        public void Sign_Normal_FloorAndRemaining()
        {
            var (text, tone) = ElevatorSignText.For(Car(5, 3), 10, E.ElevatorCarPhase.Open, 300);
            Assert.AreEqual("5층 · 남은 7kg", text);
            Assert.AreEqual(ElevatorSignTone.Normal, tone);
        }

        [Test]
        public void Sign_Warn_LastSecond()
        {
            var (text, tone) = ElevatorSignText.For(Car(5, 3), 10, E.ElevatorCarPhase.Open, 40);
            Assert.AreEqual("현재 3 / 정원 10kg  0.8", text);
            Assert.AreEqual(ElevatorSignTone.Warn, tone);
            Assert.AreEqual("5층 · 남은 7kg", ElevatorSignText.For(Car(5, 3), 10, E.ElevatorCarPhase.Open, 76).text,
                "75틱을 넘게 남았으면 평소 글");
        }

        [Test]
        public void Sign_Over_Red()
        {
            var normal = ElevatorSignText.For(Car(5, 12), 10, E.ElevatorCarPhase.Open, 300);
            Assert.AreEqual(ElevatorSignTone.Over, normal.tone);
            var warn = ElevatorSignText.For(Car(5, 12), 10, E.ElevatorCarPhase.Open, 40);
            Assert.AreEqual(ElevatorSignTone.Over, warn.tone, "막판이어도 넘쳤으면 빨강");
            Assert.AreEqual("현재 12 / 정원 10kg  0.8", warn.text);
        }

        [Test]
        public void Sign_RemainingNeverNegative()
        {
            Assert.AreEqual("5층 · 남은 0kg", ElevatorSignText.For(Car(5, 12), 10, E.ElevatorCarPhase.Open, 300).text);
        }

        [Test]
        public void Sign_Arriving_And_Travel()
        {
            Assert.AreEqual("곧 도착", ElevatorSignText.For(Car(5, 0), 10, E.ElevatorCarPhase.Arriving, -1).text);
            var go = ElevatorSignText.For(Car(6, 9, E.ElevatorCloseResult.Departed), 10, E.ElevatorCarPhase.Closed, -1);
            Assert.AreEqual("▲ 6층으로", go.text);
            Assert.AreEqual(ElevatorSignTone.Normal, go.tone);
            var buzz = ElevatorSignText.For(Car(6, 12, E.ElevatorCloseResult.Overload), 10, E.ElevatorCarPhase.Closed, -1);
            Assert.AreEqual("삐— 정원 초과", buzz.text);
            Assert.AreEqual(ElevatorSignTone.Over, buzz.tone);
        }

        [Test]
        public void DoorCountdown_Format()
        {
            Assert.AreEqual("문 닫힘 3.2", ElevatorSignText.DoorCountdown(160));
            Assert.AreEqual("문 닫힘 0.0", ElevatorSignText.DoorCountdown(0));
            Assert.AreEqual("문 닫힘 8.0", ElevatorSignText.DoorCountdown(400));
        }

        [Test]
        public void BoxSize_GrowsWithWeight()
        {
            Assert.AreEqual(0.52f, ElevatorBoxView.BoxSize(1), 1e-4f);
            Assert.AreEqual(0.80f, ElevatorBoxView.BoxSize(5), 1e-4f);
            for (int kg = 1; kg < 5; kg++) Assert.Greater(ElevatorBoxView.BoxSize(kg + 1), ElevatorBoxView.BoxSize(kg));
        }

        [TestCase(0, 0L, 0.0f)]     // 열리는 틱 — 막 열리기 시작
        [TestCase(0, 5L, 0.5f)]     // 열리는 중
        [TestCase(0, 10L, 1.0f)]
        [TestCase(0, 200L, 1.0f)]   // 활짝
        [TestCase(0, 390L, 1.0f)]   // 닫히기 10틱 전까지 열림
        [TestCase(0, 395L, 0.5f)]   // 닫히는 중
        [TestCase(0, 400L, 0.0f)]   // 닫힘(콜라이더가 막는 틱)
        [TestCase(0, 599L, 0.0f)]   // 운행 중
        [TestCase(0, 600L, 0.0f)]   // 다음 주기 시작
        [TestCase(1, 100L, 0.0f)]   // 2호기는 300틱 늦게 — 아직 도착 전
        [TestCase(1, 305L, 0.5f)]
        public void DoorOpenness_FollowsCycleAndTenTickBlend(int car, long tick, float expected)
        {
            Assert.AreEqual(expected, ElevatorHallView.DoorOpenness(car, tick, 0), 1e-4f);
        }

        [Test]
        public void DoorOpenness_ClosedBeforeStartAndAfterMatch()
        {
            Assert.AreEqual(0f, ElevatorHallView.DoorOpenness(0, 50, -1), "판 시작 전(시작 틱 모름)");
            Assert.AreEqual(0f, ElevatorHallView.DoorOpenness(0, 100, 200), "시작 틱 전");
            Assert.AreEqual(0f, ElevatorHallView.DoorOpenness(0, E.ElevatorConfig.MatchTicks + 5, 0), "판이 끝난 뒤");
        }

        [Test]
        public void LastCycle_ThatWouldCloseAfterMatchEnd_DoorStaysShut_SignSaysComingSoon()
        {
            // 1호기 주기 7(4200~4600)은 판이 끝난 뒤에 닫히므로 열리지 않는다 — 문도 표시판도 "열림"을 보이지 않는다.
            Assert.AreEqual(0f, ElevatorHallView.DoorOpenness(0, 4250, 0), 1e-4f);
            Assert.AreEqual(1f, ElevatorHallView.DoorOpenness(1, 4100, 0), 1e-4f, "2호기 마지막 열림(3900~4300)은 그대로");
            var look = ElevatorHallView.Decide(0, Car(5, 0), 10, true, 0, 4250);
            Assert.AreEqual("곧 도착", look.Main);
            Assert.IsNull(look.Countdown);
        }

        [Test]
        public void DoorOpenness_NeverShowsOpenWhileColliderCloses()
        {
            // 열린 그림은 콜라이더가 닫혀 있는 틱(운행 구간)에는 절대 나오면 안 된다.
            for (long t = 0; t < 4500; t++)
            {
                for (int car = 0; car < 2; car++)
                {
                    if (!E.ElevatorCycle.DoorClosed(car, t, 0)) continue;
                    Assert.AreEqual(0f, ElevatorHallView.DoorOpenness(car, t, 0), 1e-4f, $"car {car} tick {t}");
                }
            }
        }

        [Test]
        public void HallView_BuildsGeometryAndSignsOnFirstTick()
        {
            var view = new ElevatorHallView(null, new ElevatorClientState());
            try
            {
                Assert.IsFalse(view.Built);
                view.Tick();
                Assert.IsTrue(view.Built);
                var root = GameObject.Find("ElevatorHall");
                Assert.IsNotNull(root);
                Assert.IsNotNull(root.transform.Find("Car0/DoorA0"));
                Assert.IsNotNull(root.transform.Find("Car1/DoorB1"));
                Assert.IsNotNull(root.transform.Find("Car1/CarBack1"));
                Assert.GreaterOrEqual(root.GetComponentsInChildren<Renderer>().Length, 30);
                Assert.AreEqual(0, root.GetComponentsInChildren<Collider>().Length, "그림은 PhysX에 끼지 않는다");
            }
            finally
            {
                view.Dispose();
                var left = GameObject.Find("ElevatorHall");
                if (left != null) Object.DestroyImmediate(left);
            }
        }

        [TestCase(16f, 9f)]
        [TestCase(9f, 19.5f)]
        [TestCase(32f, 9f)]
        public void CameraFit_ContainsHallAndCars_BothAspects(float w, float h)
        {
            var go = new GameObject("TestCam");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = 60f;
                cam.aspect = w / h;
                var at = ElevatorCameraFit.FitPosition(cam);
                cam.transform.position = at;
                Assert.IsTrue(ElevatorCameraFit.Fits(cam), "담아야 할 점이 다 화면 안");
                foreach (float y in new[] { 0f, 2.4f })
                {
                    foreach (float x in new[] { -12.5f, 12.5f })
                    {
                        foreach (float z in new[] { -4.5f, 8f })
                        {
                            var v = cam.WorldToViewportPoint(new Vector3(x, y, z));
                            Assert.That(v.x, Is.InRange(0f, 1f), $"x {x},{y},{z}");
                            Assert.That(v.y, Is.InRange(0f, 0.88f), $"y {x},{y},{z} (위 12%는 비운다)");
                        }
                    }
                }
                Assert.AreEqual(62f, cam.transform.eulerAngles.x, 1e-3f);

                // 더 가까이 가면 안 맞아야 "최소 거리"다.
                cam.transform.position = at + cam.transform.forward * 0.5f;
                Assert.IsFalse(ElevatorCameraFit.Fits(cam), "0.5 m만 다가서도 어딘가 잘린다");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void CameraFit_NarrowScreenIsFartherThanWide()
        {
            var go = new GameObject("TestCam");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = 60f;
                cam.aspect = 16f / 9f;
                float wide = ElevatorCameraFit.FitPosition(cam).magnitude;
                cam.aspect = 9f / 19.5f;
                float tall = ElevatorCameraFit.FitPosition(cam).magnitude;
                Assert.Greater(tall, wide, "세로 화면은 폭이 좁아 더 멀리");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
