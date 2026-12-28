using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>손가락 → 왼쪽·오른쪽. 화면 1000 x 500이라 밀기는 25, 가만히는 6 안쪽.</summary>
    public class BrickJarTouchTests
    {
        private static readonly Vector2 Screen = new Vector2(1000f, 500f);
        private const int Q = 7;
        private BrickJarTouch touch;

        [SetUp] public void SetUp() => touch = new BrickJarTouch();

        private int Down(int id, float x, int jar, bool big = false, int q = Q, float t = 0f)
            => touch.Down(id, new Vector2(x, 250f), t, Screen, q, big, jar);

        private int Move(int id, float x, float y, float t = 0.01f, int q = Q) => touch.Move(id, new Vector2(x, y), t, Screen, q);
        private int Up(int id, float x, float t = 0.02f, int q = Q) => touch.Up(id, new Vector2(x, 250f), t, Screen, q);

        [TestCase(0)]
        [TestCase(1)]
        public void 작은_장독을_짧게_누르면_뗄_때_그쪽(int jar)
        {
            Assert.AreEqual(-1, Down(1, 300f, jar), "닿는 순간엔 아직 모른다");
            Assert.AreEqual(jar, Up(1, 300f));
        }

        [Test]
        public void 가만히_누르고_있으면_0점07초_뒤에_확정()
        {
            Down(1, 300f, 0);
            Assert.AreEqual(-1, touch.Hold(0.06f, Screen, Q));
            Assert.AreEqual(0, touch.Hold(0.08f, Screen, Q));
            Assert.AreEqual(-1, touch.Hold(0.2f, Screen, Q), "한 손가락 한 번에 한 번만");
            Assert.AreEqual(-1, Up(1, 300f, 0.3f), "뗄 때 또 답하지 않는다");
        }

        [Test]
        public void 조금_움직이는_중이면_아직_확정하지_않는다()
        {
            Down(1, 300f, 0);
            Move(1, 310f, 250f, 0.05f);
            Assert.AreEqual(-1, touch.Hold(0.1f, Screen, Q), "6을 넘게 움직였다 — 미는 중일 수 있다");
            Assert.AreEqual(0, Up(1, 310f, 0.12f), "못 밀고 떼면 누르기");
        }

        [TestCase(270f, 0)]
        [TestCase(330f, 1)]
        public void 옆으로_밀면_그_방향_아무_데서나(float to, int dir)
        {
            Down(1, 300f, -1);
            Assert.AreEqual(dir, Move(1, to, 250f));
            Assert.AreEqual(-1, Move(1, 700f, 250f), "더 밀어도 한 번만");
            Assert.AreEqual(-1, Up(1, 700f));
        }

        [Test]
        public void 왼쪽_장독_위에서_오른쪽으로_밀면_민_방향이_이긴다()
        {
            Down(1, 300f, 0);
            Assert.AreEqual(1, Move(1, 340f, 250f));
        }

        [Test]
        public void 위아래로_더_많이_밀면_밀기가_아니다()
        {
            Down(1, 300f, -1);
            Assert.AreEqual(-1, Move(1, 340f, 300f));
            Assert.AreEqual(-1, Move(1, 324f, 250f), "25에 못 미친다");
            Assert.AreEqual(1, Move(1, 326f, 250f), "양성 대조");
        }

        [Test]
        public void 가운데와_빈_곳은_아무_일도_없다()
        {
            Down(1, 500f, -1);
            Assert.AreEqual(-1, touch.Hold(1f, Screen, Q));
            Assert.AreEqual(-1, Up(1, 500f, 1.1f));
        }

        [Test]
        public void 큰_장독은_닿는_순간_화면_절반으로_손가락마다_한_번씩()
        {
            Assert.AreEqual(0, Down(1, 100f, -1, big: true));
            Assert.AreEqual(1, Down(2, 900f, -1, big: true));
            Assert.AreEqual(0, Down(3, 499f, 1, big: true), "작은 장독 자리와 상관없다");
            Assert.AreEqual(-1, touch.Hold(1f, Screen, Q), "대고만 있으면 더 안 친다");
            Assert.AreEqual(-1, Up(1, 100f));
            Assert.AreEqual(0, Down(1, 100f, -1, big: true), "떼었다 다시 대면 또 한 번");
        }

        [Test]
        public void 손가락을_댄_채_다음_문제로_넘어가면_저절로_답하지_않는다()
        {
            Down(1, 300f, 0);
            Down(2, 700f, 1);
            Assert.AreEqual(1, Up(2, 700f, 0.03f));
            Assert.AreEqual(-1, touch.Hold(0.1f, Screen, Q + 1), "앞 문제에 댄 손가락");
            Assert.AreEqual(-1, Move(1, 400f, 250f, 0.11f, Q + 1));
            Assert.AreEqual(-1, Up(1, 400f, 0.12f, Q + 1));
            Down(1, 300f, 0, q: Q + 1, t: 0.2f);
            Assert.AreEqual(0, Up(1, 300f, 0.22f, Q + 1), "다시 대면 답한다");
        }

        [Test]
        public void 큰_장독을_깬_손가락을_댄_채_다음_문제로_가도_답하지_않는다()
        {
            Down(1, 100f, 0, big: true);
            Assert.AreEqual(-1, touch.Hold(1f, Screen, Q + 1));
            Assert.AreEqual(-1, Up(1, 300f, 1.1f, Q + 1));
        }

        [Test]
        public void 모르는_손가락은_무시한다()
        {
            Assert.AreEqual(-1, Move(9, 900f, 250f), "HUD 버튼 위에서 시작해 Down이 안 온 손가락");
            Assert.AreEqual(-1, Up(9, 900f));
        }

        [Test]
        public void 취소하면_답하지_않는다()
        {
            Down(1, 300f, 0);
            touch.Cancel(1);
            Assert.AreEqual(-1, Up(1, 300f));
        }

        [Test]
        public void 글자가_안_보일_때_댄_손가락은_보인_뒤에_떼도_답하지_않는다()
        {
            Assert.AreEqual(-1, Down(1, 300f, 0, q: BrickJarTouch.None));
            Assert.AreEqual(-1, touch.Hold(1f, Screen, BrickJarTouch.None));
            Assert.AreEqual(-1, touch.Hold(1.1f, Screen, Q));
            Assert.AreEqual(-1, Up(1, 300f, 1.2f));
            Assert.AreEqual(0, Down(2, 100f, -1, big: true, q: BrickJarTouch.None), "큰 장독은 글자가 없어도 친다");
        }
    }
}
