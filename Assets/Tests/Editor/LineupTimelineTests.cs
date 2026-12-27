using System.Collections.Generic;
using LOP;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>선수 소개의 순수 계산 — 언제 시작하고, 지금 누구 차례이고, 카메라가 어디 있나.</summary>
    public class LineupTimelineTests
    {
        private const double Tick = 0.02;

        [Test]
        public void 차례대로_한_명씩_지나간다()
        {
            Assert.AreEqual(0, LineupTimeline.At(0.0, 8).Index);
            Assert.AreEqual(0, LineupTimeline.At(0.3 + 0.75, 8).Index);
            Assert.AreEqual(1, LineupTimeline.At(0.3 + 0.77, 8).Index);
            Assert.AreEqual(7, LineupTimeline.At(0.3 + 7 * 0.76 + 0.1, 8).Index);
            Assert.AreEqual(7, LineupTimeline.At(60.0, 8).Index, "남는 시간은 마지막 선수 앞에 머문다");
        }

        [Test]
        public void 카메라는_끊기지_않고_한쪽으로만_간다()
        {
            float last = LineupTimeline.At(0.0, 8).CameraX;
            Assert.Less(last, LineupTimeline.PlayerX(0, 8), "첫 선수 옆에서 들어온다");
            for (double t = Tick; t < 6.4; t += Tick)
            {
                float x = LineupTimeline.At(t, 8).CameraX;
                Assert.GreaterOrEqual(x, last - 1e-4f, $"{t:0.00}초에 되돌아갔다");
                Assert.Less(x - last, 0.12f, $"{t:0.00}초에 건너뛰었다");
                last = x;
            }
            Assert.AreEqual(LineupTimeline.PlayerX(7, 8), last, 0.2f);
        }

        [Test]
        public void 줄은_가운데를_중심으로_1점3미터_간격()
        {
            Assert.AreEqual(-4.55f, LineupTimeline.PlayerX(0, 8), 1e-4);
            Assert.AreEqual(4.55f, LineupTimeline.PlayerX(7, 8), 1e-4);
            Assert.AreEqual(0f, LineupTimeline.PlayerX(0, 1), 1e-4);
        }

        [Test]
        public void 끝나기_직전_하얗게_덮고_넘어간_뒤_걷힌다()
        {
            Assert.AreEqual(0f, LineupTimeline.Flash(3.0, 6.0), 1e-4);
            Assert.AreEqual(1f, LineupTimeline.Flash(6.0, 6.0), 1e-3);
            Assert.AreEqual(0f, LineupTimeline.Flash(6.0 + LineupTimeline.FlashSeconds, 6.0), 1e-3);
        }

        [Test]
        public void 출발에서_거꾸로_세어_시작한다()
        {
            //  8명 소개 319틱 + 3·2·1 150틱. 출발 틱 1469 → 소개는 틱 1000(20초)에 시작.
            Assert.AreEqual(0.0, LineupTimeline.SecondsIn(1469, Tick, 20.0, 11, 8), 1e-6);
            Assert.AreEqual(1.5, LineupTimeline.SecondsIn(1469, Tick, 21.5, 11, 8), 1e-6);
        }

        [Test]
        public void 앞부분을_놓쳤으면_건너뛴다()
        {
            Assert.AreEqual(LineupStart.Wait, LineupTimeline.Decide(long.MaxValue, Tick, 20.0, 11, 8), "출발 미정");
            Assert.AreEqual(LineupStart.Wait, LineupTimeline.Decide(1469, 0.0, 20.0, 11, 8), "시계가 아직 안 돈다");
            Assert.AreEqual(LineupStart.Wait, LineupTimeline.Decide(1469, Tick, 19.9, 11, 8));
            Assert.AreEqual(LineupStart.Play, LineupTimeline.Decide(1469, Tick, 20.3, 11, 8));
            Assert.AreEqual(LineupStart.Skip, LineupTimeline.Decide(1469, Tick, 21.1, 11, 8), "재접속");
            //  옛 서버는 준비되자마자 250틱 뒤로 출발을 잡는다 — 8명 소개는 이미 4초 지난 셈이다.
            Assert.AreEqual(LineupStart.Skip, LineupTimeline.Decide(1250, Tick, 20.0, 11, 8));
            Assert.AreEqual(LineupStart.Skip, LineupTimeline.Decide(1469, Tick, 20.3, 13, 8), "소개가 없는 종목");
            Assert.AreEqual(LineupStart.Skip, LineupTimeline.Decide(1469, Tick, 40.0, 11, 0), "선수를 못 받았다");
        }

        private static GameFramework.World.Entity Player(string id, string name)
        {
            var e = new GameFramework.World.Entity(id);
            e.Add(new PlayerLook(null, name, 1));
            return e;
        }

        [Test]
        public void 명단은_번호_순이고_선수만_센다()
        {
            var all = new List<GameFramework.World.Entity>
            {
                Player("10", "열"), Player("9", "아홉"), new GameFramework.World.Entity("8"), Player("2", ""),
            };
            var roster = LineupRoster.Build(all, "9", _ => 0);
            CollectionAssert.AreEqual(new[] { "2", "9", "10" }, roster.ConvertAll(p => p.EntityId));
            Assert.IsTrue(roster[1].IsMe);
            Assert.AreEqual("선수", roster[0].Name, "이름이 비면 자리만 비우지 않는다");
        }

        [Test]
        public void 팀전은_우리_팀부터()
        {
            var all = new List<GameFramework.World.Entity> { Player("1", "a"), Player("2", "b"), Player("3", "c"), Player("4", "d") };
            var roster = LineupRoster.Build(all, "2", id => id == "2" || id == "4" ? 1 : 2);
            CollectionAssert.AreEqual(new[] { "2", "4", "1", "3" }, roster.ConvertAll(p => p.EntityId));
            Assert.AreEqual(2, roster[3].Side);
        }
    }
}
