using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    using Hit = LOP.UI.ArcheryButtonLayout.Hit;

    //  활 조작판의 조작: 누른 손가락의 역할에 따라 활을 들고 쏘고, 나머지는 겨누기만 한다.
    public class ArcheryBowControlsTests
    {
        sealed class FakeInput : LOP.UI.IBowInput
        {
            public readonly List<string> Calls = new List<string>();
            public Vector2 Movement;
            public void SetDrawing(bool drawing) => Calls.Add("Drawing:" + drawing);
            public void SetDrawRatio(float ratio) => Calls.Add("Ratio:" + ratio);
            public void SetRelease() => Calls.Add("Release");
            public void SetMovement(float horizontal, float vertical) { Movement = new Vector2(horizontal, vertical); }
            public int Count(string call) => Calls.FindAll(c => c == call).Count;
        }

        sealed class FakeCamera : LOP.UI.IAimCamera
        {
            public float Yaw { get; private set; }
            public float Pitch { get; private set; }
            public float CameraYawDegrees { get; set; }
            public Camera MainCamera => null;
            public void AimBy(Vector2 degrees) { Yaw += degrees.x; Pitch -= degrees.y; }
        }

        static LOP.UI.ArcheryBowControls Make(FakeInput input, FakeCamera cam, float[] draw, List<bool> released)
            => new LOP.UI.ArcheryBowControls(input, cam, () => draw[0], armed => released?.Add(armed));

        //  feel을 주면 누른 직후의 밀림을 거른다(0.08초, 화면 세로의 3.5%).
        static LOP.UI.ArcheryBowControls MakeFeel(FakeCamera cam, bool classic = false, bool ignoreSlip = true)
            => new LOP.UI.ArcheryBowControls(new FakeInput(), cam, () => 1f, null, classicAim: classic,
                                             feel: ScriptableObject.CreateInstance<ArcheryFeelSettings>(), ignorePressSlip: ignoreSlip);

        [Test]
        public void 누르며_엄지가_살짝_밀린_것은_조준하지_않고_나중에_한꺼번에_튀지도_않는다()
        {
            var cam = new FakeCamera();
            var controls = MakeFeel(cam);
            controls.PointerDown(1, Hit.Bow, 1.78f);
            for (int i = 0; i < 4; i++)
            {
                controls.AdvanceFingerClock(0.016f);
                controls.PointerMove(1, new Vector2(0f, 0.008f), false);
            }
            Assert.AreEqual(0f, cam.Pitch, "0.064초 동안 3.2% 밀렸다");

            controls.AdvanceFingerClock(0.02f);
            controls.PointerMove(1, new Vector2(0f, 0.001f), false);
            Assert.Less(cam.Pitch, 0f, "그 뒤로는 작은 움직임도 조준이다");
            Assert.Greater(cam.Pitch, -0.5f, "버린 만큼이 되살아나 튀었다");
        }

        [Test]
        public void 누르자마자_크게_끌면_넘친_만큼만_바로_조준한다()
        {
            var cam = new FakeCamera();
            var controls = MakeFeel(cam);
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.AdvanceFingerClock(0.016f);
            controls.PointerMove(1, new Vector2(0f, 0.045f), false);
            float first = cam.Pitch;
            Assert.Less(first, 0f);

            var free = new FakeCamera();
            var look = MakeFeel(free);
            look.PointerDown(1, Hit.None, 1.78f);
            look.AdvanceFingerClock(0.016f);
            look.PointerMove(1, new Vector2(0f, 0.01f), false);
            Assert.AreEqual(free.Pitch, first, 1e-3f, "4.5% 가운데 3.5%를 넘긴 1%만");

            controls.AdvanceFingerClock(0.016f);
            controls.PointerMove(1, new Vector2(0f, 0.001f), false);
            Assert.Less(cam.Pitch, first, "한 번 풀리면 계속 조준이다");
        }

        [Test]
        public void 둘러보는_손가락과_말_활쏘기는_밀림을_거르지_않는다()
        {
            foreach (bool classic in new[] { false, true })
            {
                var cam = new FakeCamera();
                var controls = MakeFeel(cam, classic, ignoreSlip: classic == false);
                controls.PointerDown(1, classic ? Hit.Bow : Hit.None, 1.78f);
                controls.AdvanceFingerClock(0.016f);
                controls.PointerMove(1, new Vector2(0f, 0.005f), false);
                Assert.Less(cam.Pitch, 0f, classic ? "말 활쏘기" : "둘러보기");
            }
        }

        [Test]
        public void 밀림을_안_거르면_누르자마자_그은_만큼_다_겨눈다()
        {
            var cam = new FakeCamera();
            var controls = MakeFeel(cam, ignoreSlip: false);
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.AdvanceFingerClock(0.016f);
            controls.PointerMove(1, new Vector2(0f, 0.005f), false);
            Assert.Less(cam.Pitch, 0f);
        }

        [Test]
        public void 활을_치우면_들고_있던_활은_안_쏘고_내려간다()
        {
            var input = new FakeInput();
            var controls = Make(input, new FakeCamera(), new[] { 1f }, null);
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.CanDraw = false;
            Assert.AreEqual(1, input.Count("Drawing:False"));
            controls.PointerUp(1);
            controls.CanDraw = true;
            Assert.AreEqual(0, input.Count("Release"));
            Assert.AreEqual(1, input.Count("Drawing:True"), "뗀 손가락은 다시 안 당긴다");
        }

        [Test]
        public void 쏠_수_있기_전부터_누르고_있으면_쏠_수_있게_된_순간_당긴다()
        {
            var input = new FakeInput();
            var draw = new[] { 0f };
            var controls = Make(input, new FakeCamera(), draw, null);
            controls.CanDraw = false;
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.PointerMove(1, new Vector2(0.01f, 0f), false);
            Assert.AreEqual(0, input.Count("Drawing:True"), "아직 쏠 수 없다");

            controls.CanDraw = true;
            controls.CanDraw = true;
            Assert.AreEqual(1, input.Count("Drawing:True"));
            Assert.IsTrue(controls.Holding);
            Assert.AreEqual(1, controls.BowPointerId);

            draw[0] = 1f;
            controls.PointerUp(1);
            Assert.AreEqual(1, input.Count("Release"), "떼면 쏜다");
        }

        [Test]
        public void 라운드가_끝나도_계속_쥐고_있으면_다음_라운드에_다시_당긴다()
        {
            var input = new FakeInput();
            var controls = Make(input, new FakeCamera(), new[] { 0f }, null);
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.CanDraw = false;
            controls.CanDraw = true;
            Assert.AreEqual(2, input.Count("Drawing:True"));
        }

        [Test]
        public void 기다리다_떼거나_터치를_뺏긴_손가락은_안_당긴다()
        {
            var input = new FakeInput();
            var controls = Make(input, new FakeCamera(), new[] { 0f }, null);
            controls.CanDraw = false;
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.PointerDown(2, Hit.Bow, 1.78f);
            controls.PointerUp(1);
            controls.PointerLost(2);
            controls.CanDraw = true;
            Assert.AreEqual(0, input.Count("Drawing:True"));
        }

        [Test]
        public void 화면을_누르던_손가락은_쏠_수_있게_돼도_겨누기만_한다()
        {
            var input = new FakeInput();
            var controls = Make(input, new FakeCamera(), new[] { 0f }, null);
            controls.CanDraw = false;
            controls.PointerDown(1, Hit.None, 1.78f);
            controls.CanDraw = true;
            Assert.AreEqual(0, input.Count("Drawing:True"));
        }

        [Test]
        public void 둘이_기다리면_먼저_누른_손가락이_활을_든다()
        {
            var input = new FakeInput();
            var controls = Make(input, new FakeCamera(), new[] { 0f }, null);
            controls.CanDraw = false;
            controls.PointerDown(7, Hit.Bow, 1.78f);
            controls.PointerDown(3, Hit.Bow, 1.78f);
            controls.CanDraw = true;
            Assert.AreEqual(7, controls.BowPointerId);
            Assert.AreEqual(1, input.Count("Drawing:True"));
            controls.PointerUp(7);
            Assert.AreEqual(1, input.Count("Drawing:True"), "남은 손가락이 곧바로 이어받으면 원치 않은 화살이 나간다");

            controls.CanDraw = false;
            controls.CanDraw = true;
            Assert.AreEqual(3, controls.BowPointerId, "계속 쥐고 있던 손가락이 다음 라운드에 당긴다");
        }

        [Test]
        public void 당기는_중에_함께_누른_손가락도_다음_라운드까지_쥐고_있으면_당긴다()
        {
            var controls = Make(new FakeInput(), new FakeCamera(), new[] { 1f }, null);
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.PointerDown(2, Hit.Bow, 1.78f);
            controls.PointerUp(1);
            Assert.IsFalse(controls.Holding);
            controls.CanDraw = false;
            controls.CanDraw = true;
            Assert.AreEqual(2, controls.BowPointerId);
        }

        [Test]
        public void 기다리는_중에_취소하면_쏠_수_있게_돼도_안_당긴다()
        {
            var input = new FakeInput();
            var controls = Make(input, new FakeCamera(), new[] { 0f }, null);
            controls.CanDraw = false;
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.PutDown();
            controls.CanDraw = true;
            Assert.AreEqual(0, input.Count("Drawing:True"));
        }

        [Test]
        public void 시위_풀기로_내려놓은_손가락은_다음_라운드에도_안_당긴다()
        {
            var input = new FakeInput();
            var controls = Make(input, new FakeCamera(), new[] { 0f }, null);
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.PointerDown(2, Hit.Cancel, 1.78f);
            controls.CanDraw = false;
            controls.CanDraw = true;
            Assert.AreEqual(1, input.Count("Drawing:True"));
        }

        [Test]
        public void 기다리던_손가락_밑에_시위_풀기_버튼이_나타나도_취소가_아니다()
        {
            var input = new FakeInput();
            var draw = new[] { 0f };
            var controls = Make(input, new FakeCamera(), draw, null);
            controls.CanDraw = false;
            controls.PointerDown(1, Hit.Bow, 1.78f, onCancelButton: true);
            controls.CanDraw = true;
            controls.PointerMove(1, new Vector2(0.001f, 0f), true);
            Assert.IsFalse(controls.OverCancelButton);
            draw[0] = 1f;
            controls.PointerUp(1);
            Assert.AreEqual(1, input.Count("Release"));
        }

        [Test]
        public void 활을_못_드는_동안은_화면이_다른_곳을_비추니_조준도_안_움직인다()
        {
            var cam = new FakeCamera();
            var controls = Make(new FakeInput(), cam, new[] { 0f }, null);
            controls.CanDraw = false;
            controls.PointerDown(1, Hit.Bow, 1.78f);
            controls.PointerDown(2, Hit.None, 1.78f);
            controls.PointerMove(1, new Vector2(0.1f, 0f), false);
            controls.PointerMove(2, new Vector2(0.1f, 0f), false);
            Assert.AreEqual(0f, cam.Yaw);
            controls.CanDraw = true;
            controls.PointerMove(1, new Vector2(0.1f, 0f), false);
            Assert.Greater(cam.Yaw, 0f, "활을 든 뒤에는 같은 손가락으로 겨눈다");
        }

        [Test]
        public void 감도_기준_화각은_기본이_활쏘기_넓은_화각이고_모드가_바꿀_수_있다()
        {
            Assert.AreEqual(ArcheryAimView.WideFov, Make(new FakeInput(), new FakeCamera(), new[] { 0f }, null).ReferenceFov);
            var mounted = new LOP.UI.ArcheryBowControls(new FakeInput(), new FakeCamera(), () => 0f, null, MountedCameraZoom.WideFov);
            Assert.AreEqual(MountedCameraZoom.WideFov, mounted.ReferenceFov);
        }

        //  말 활쏘기는 절벽 양궁의 감도·가속·설정과 상관없이 예전 손맛 그대로다.
        [Test]
        public void 말_활쏘기_조준은_설정_감도와_상관없이_예전_그대로다()
        {
            string key = LOP.UI.ArcheryAimPrefs.SensitivityKey;
            bool had = PlayerPrefs.HasKey(key);
            int saved = PlayerPrefs.GetInt(key, 0);
            try
            {
                PlayerPrefs.SetInt(key, 200);
                var cam = new FakeCamera();
                var mounted = new LOP.UI.ArcheryBowControls(new FakeInput(), cam, () => 0f, null, MountedCameraZoom.WideFov,
                                                            bodyRelativeMove: true, classicAim: true);
                mounted.PointerDown(1, Hit.Bow, 1.78f);
                mounted.PointerMove(1, new Vector2(0f, 0.01f), false);
                float expected = 0.01f * MountedCameraZoom.WideFov * LOP.UI.ArcheryBowControls.DragPitchExtra * 1.6f;
                Assert.AreEqual(expected, Mathf.Abs(cam.Pitch), 1e-3f);
            }
            finally
            {
                if (had) { PlayerPrefs.SetInt(key, saved); } else { PlayerPrefs.DeleteKey(key); }
            }
        }

        [Test]
        public void 설정한_감도만큼_더_돈다()
        {
            string key = LOP.UI.ArcheryAimPrefs.SensitivityKey;
            bool had = PlayerPrefs.HasKey(key);
            int saved = PlayerPrefs.GetInt(key, 0);
            try
            {
                float Turn(int percent)
                {
                    PlayerPrefs.SetInt(key, percent);
                    var cam = new FakeCamera();
                    var controls = Make(new FakeInput(), cam, new[] { 0f }, null);
                    controls.PointerDown(1, Hit.Bow, 1.78f);
                    controls.PointerMove(1, new Vector2(0.01f, 0f), false);
                    return cam.Yaw;
                }
                float normal = Turn(100);
                Assert.Greater(normal, 0f);
                Assert.AreEqual(normal * 2f, Turn(200), 1e-3f);
                Assert.AreEqual(normal * 0.5f, Turn(50), 1e-3f);
            }
            finally
            {
                if (had) { PlayerPrefs.SetInt(key, saved); } else { PlayerPrefs.DeleteKey(key); }
            }
        }

        [Test]
        public void 활_손가락을_시위가_걸린_뒤_떼면_쏜다()
        {
            var input = new FakeInput();
            var released = new List<bool>();
            var draw = new[] { 0f };
            var controls = Make(input, new FakeCamera(), draw, released);

            controls.PointerDown(1, Hit.Bow, 1.78f);
            Assert.AreEqual(1, input.Count("Drawing:True"));
            Assert.AreEqual(1, input.Count("Ratio:1"));

            draw[0] = 0.5f;
            controls.PointerUp(1);

            Assert.AreEqual(1, input.Count("Drawing:False"));
            Assert.AreEqual(1, input.Count("Release"));
            CollectionAssert.AreEqual(new[] { true }, released);
        }

        [Test]
        public void 시위가_안_걸렸으면_떼도_안_쏜다()
        {
            var input = new FakeInput();
            var draw = new[] { 0f };
            var controls = Make(input, new FakeCamera(), draw, null);

            controls.PointerDown(1, Hit.Bow, 1.78f);
            draw[0] = 0.1f;
            controls.PointerUp(1);

            Assert.AreEqual(0, input.Count("Release"));
        }

        [Test]
        public void 취소_버튼_위에서_떼면_내려놓는다()
        {
            var input = new FakeInput();
            var draw = new[] { 0f };
            var controls = Make(input, new FakeCamera(), draw, null);

            controls.PointerDown(1, Hit.Bow, 1.78f);
            draw[0] = 0.5f;
            controls.PointerMove(1, Vector2.zero, true);
            controls.PointerUp(1);

            Assert.AreEqual(0, input.Count("Release"));
            Assert.AreEqual(1, input.Count("Drawing:False"));
        }

        //  시위 풀기 버튼을 오른쪽으로 옮겨 둔 사람이 그 자리를 눌러 당긴 경우 — 버튼은 활을 든 뒤에야 나타난다.
        [Test]
        public void 시위_풀기_자리에서_당기기_시작했으면_벗어나기_전까지는_쏜다()
        {
            var input = new FakeInput();
            var draw = new[] { 0f };
            var controls = Make(input, new FakeCamera(), draw, null);

            controls.PointerDown(1, Hit.Bow, 1.78f, onCancelButton: true);
            draw[0] = 0.5f;
            controls.PointerMove(1, new Vector2(0.001f, 0f), true);
            Assert.IsFalse(controls.OverCancelButton);
            controls.PointerUp(1);

            Assert.AreEqual(1, input.Count("Release"));
        }

        [Test]
        public void 시위_풀기_자리를_벗어났다_돌아와_떼면_내려놓는다()
        {
            var input = new FakeInput();
            var draw = new[] { 0f };
            var controls = Make(input, new FakeCamera(), draw, null);

            controls.PointerDown(1, Hit.Bow, 1.78f, onCancelButton: true);
            draw[0] = 0.5f;
            controls.PointerMove(1, new Vector2(0.1f, 0f), false);
            controls.PointerMove(1, new Vector2(-0.1f, 0f), true);
            controls.PointerUp(1);

            Assert.AreEqual(0, input.Count("Release"));
        }

        [Test]
        public void 말_활쏘기는_빨리_그어도_옛_상한까지만_돈다()
        {
            var cam = new FakeCamera();
            var mounted = new LOP.UI.ArcheryBowControls(new FakeInput(), cam, () => 0f, null, MountedCameraZoom.WideFov,
                                                        bodyRelativeMove: true, classicAim: true);
            while (mounted.AimAccel != LOP.UI.ArcheryAimAccel.Strength.Medium) { mounted.CycleAimAccel(); }
            mounted.PointerDown(1, Hit.Bow, 1.78f);
            mounted.AdvanceFingerClock(0.016f);
            mounted.PointerMove(1, new Vector2(0f, 0.1f), false);

            float expected = 0.1f * MountedCameraZoom.WideFov * LOP.UI.ArcheryBowControls.DragPitchExtra * 1.6f * 3f;
            Assert.AreEqual(expected, Mathf.Abs(cam.Pitch), 1e-2f);
            Assert.AreEqual("가속 중 3×", mounted.AimAccelLabel);
        }

        [Test]
        public void 다른_손가락은_조준만_한다()
        {
            var input = new FakeInput();
            var cam = new FakeCamera();
            var controls = Make(input, cam, new[] { 0f }, null);

            controls.PointerDown(2, Hit.None, 1.78f);
            Assert.AreEqual(0, input.Calls.FindAll(c => c.StartsWith("Drawing")).Count);

            controls.PointerMove(2, new Vector2(0.1f, 0f), false);
            Assert.AreNotEqual(0f, cam.Yaw, "겨누는 손가락이 카메라를 못 돌렸다");
        }

        [Test]
        public void 스틱은_카메라_기준_방향으로_넘긴다()
        {
            var input = new FakeInput();
            var cam = new FakeCamera { CameraYawDegrees = 90f };
            var controls = Make(input, cam, new[] { 0f }, null);

            controls.SetMove(new Vector2(0f, 1f));
            controls.FeedMove();

            Assert.AreEqual(1f, input.Movement.x, 1e-4f);
            Assert.AreEqual(0f, input.Movement.y, 1e-4f);
        }

        [Test]
        public void 다른_활쏘기_모드는_카메라_기준_그대로()
        {
            var input = new FakeInput();
            var cam = new FakeCamera { CameraYawDegrees = 180f };
            var controls = new LOP.UI.ArcheryBowControls(input, cam, () => 0f, null);

            controls.SetMove(new Vector2(0f, 1f));
            controls.FeedMove();

            Assert.AreEqual(0f, input.Movement.x, 1e-4f);
            Assert.AreEqual(-1f, input.Movement.y, 1e-4f, "카메라가 뒤를 보면 스틱 위는 월드 -z");
        }

        [Test]
        public void 카메라와_상관없이_스틱_위는_말_앞이다()
        {
            var input = new FakeInput();
            var cam = new FakeCamera { CameraYawDegrees = 180f };
            var controls = new LOP.UI.ArcheryBowControls(input, cam, () => 0f, null, bodyRelativeMove: true);

            controls.SetMove(new Vector2(0.3f, 1f));
            controls.FeedMove();

            Assert.AreEqual(0.3f, input.Movement.x, 1e-4f);
            Assert.AreEqual(1f, input.Movement.y, 1e-4f);
        }
    }
}
