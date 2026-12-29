using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryNeedleBoardTests
    {
        private GameFramework.World.EntityRegistry registry;
        private ArcheryShootOffResultTracker tracker;
        private ArcheryNeedleBoard board;
        private PlayerPresenceStore presence;
        private readonly List<string> log = new List<string>();
        private bool sendsSnapshot;

        [SetUp]
        public void SetUp()
        {
            log.Clear();
            sendsSnapshot = true;
            registry = new GameFramework.World.EntityRegistry();
            tracker = new ArcheryShootOffResultTracker(null, null, null);
            presence = new PlayerPresenceStore();
            Listen(null);
        }

        private void Listen(ArcheryCourse course)
        {
            log.Clear();
            board = new ArcheryNeedleBoard(course, registry, tracker, presence);
            board.Clunked += i => log.Add("clunk" + i);
            board.Popped += id => log.Add("pop " + id);
            board.Splashed += id => log.Add("splash " + id);
            board.Decided += id => log.Add("decided " + (id ?? "none"));
        }

        private ArcheryScore Add(string id, int lost = 0)
        {
            var entity = new GameFramework.World.Entity(id);
            var score = new ArcheryScore { Lost = lost };
            entity.Add(score);
            registry.Add(entity);
            return score;
        }

        private void Round(float at, params (string id, int points)[] shots)
        {
            var list = new List<ArcheryRoundPlacement>();
            int best = 0;
            foreach (var s in shots) { best = Mathf.Max(best, s.points); }
            foreach (var s in shots)
            {
                //  서버는 결과와 함께 깎인 칸의 합도 스냅샷으로 보낸다.
                if (sendsSnapshot) { registry.Get(s.id).Get<ArcheryScore>().Lost += ArcheryNeedle.LossOf(s.points, best); }
                list.Add(new ArcheryRoundPlacement(s.id, s.points > 0, Vector2.zero, (10 - s.points) * 0.05f, 0, s.points));
            }
            tracker.OnRoundResult(new ArcheryRoundResultEvent(0, 1, list), at);
        }

        private void Run(float from, float to)
        {
            for (float t = from; t <= to; t += 0.02f) { board.Refresh(t); }
        }

        private int CountOf(string id)
        {
            Assert.IsTrue(board.TryGet(id, out var line));
            return line.Count;
        }

        [Test]
        public void 결과_화면이_닫히면_다음_과녁을_미리_세운다()
        {
            var root = new GameObject("lane");
            var lane = root.AddComponent<ArcheryLane>();
            lane.Stands = new[] { root.transform };
            var layout = ArcheryRangeLayout.From(new List<ArcheryLane> { lane });
            var course = Course(4, 3, layout);
            Object.DestroyImmediate(root);
            long shown = course.ResultEndTick(0, 0);
            Assert.AreEqual(0, ArcheryTargetView.DrawnStep(course, shown - 1, 0));
            Assert.AreEqual(1, ArcheryTargetView.DrawnStep(course, shown, 0));
            Assert.AreEqual(0, course.IndexAt(shown, 0), "아직 쏠 수는 없다");
            Assert.AreEqual(-1, ArcheryTargetView.DrawnStep(course, 0, long.MaxValue));
        }

        private sealed class Seed : IMatchSeed { public ulong Value => 1UL; }

        private static ArcheryCourse Course(int players, int rounds, ArcheryRangeLayout layout = null)
        {
            var stands = new List<ArcheryRangeStand>();
            for (int i = 0; i < rounds; i++) { stands.Add(new ArcheryRangeStand(0, 10f, 250, 0f, 0f)); }
            var config = new ArcheryConfig(120, 3, 5, 3.5f, 0.3f, 0.6f, 1.2f, 0f, 1f, 1.2f, 2.5f, 0f, 1.2f, 2.4f, 12, 20,
                                           new List<ArcheryTargetKind>(), ArcheryCourseKind.ShootOff, 0,
                                           new ArcheryRangeSettings(default, stands, 200));
            var course = new ArcheryCourse(config, new Seed(), new string[0], 0.02f, () => layout);
            course.SetRosterCount(players);
            return course;
        }

        private void Away(string id)
        {
            var message = new PlayerPresenceToC { Version = 1 };
            message.Away.Add(new PresenceAwayWire { EntityId = id, Slot = 1 });
            presence.Apply(message);
        }

        [Test]
        public void 스냅샷을_따라간_뒤에_결과가_늦게_와도_두_번_안_깎는다()
        {
            Add("a"); var b = Add("b", lost: 3);
            Run(0f, 1f);
            sendsSnapshot = false;
            b.Lost = 6;
            Run(1f, 2.5f);
            Assert.AreEqual(3, CountOf("b"));
            Round(2.5f, ("a", 10), ("b", 1));
            Run(2.5f, 9f);
            Assert.AreEqual(3, CountOf("b"));
            CollectionAssert.DoesNotContain(log, "pop b");
            Assert.IsFalse(board.IsDecided);
        }

        [Test]
        public void 화면이_멈췄다_풀리며_스냅샷과_결과가_한꺼번에_와도_두_번_안_깎는다()
        {
            Add("a"); var b = Add("b", lost: 3);
            Run(0f, 1f);
            sendsSnapshot = false;
            b.Lost = 6;
            board.Refresh(1.02f);
            Round(2.6f, ("a", 10), ("b", 1));
            Run(2.6f, 9f);
            Assert.AreEqual(3, CountOf("b"));
            CollectionAssert.DoesNotContain(log, "pop b");
        }

        [Test]
        public void 잘못_난_승부는_스냅샷이_바로잡으면_되돌린다()
        {
            Add("a"); var b = Add("b", lost: 7);
            Run(0f, 1f);
            sendsSnapshot = false;
            Round(1f, ("a", 10), ("b", 1));   // 서버 스냅샷은 7칸 그대로다
            Run(1f, 5f);
            b.Lost = 6;
            Run(5f, 8f);
            Assert.IsFalse(board.IsOut("b"));
            Assert.IsFalse(board.IsDecided);
            Assert.IsNull(board.Champion);
        }

        [Test]
        public void 끝까지_비기면_아무도_안_남은_것과_다르다()
        {
            Listen(Course(2, 1));
            Add("a"); Add("b");
            Run(0f, 1f);
            Round(1f, ("a", 0), ("b", 0));
            Run(1f, 6f);
            CollectionAssert.Contains(log, "decided none");
            Assert.IsFalse(board.Wipeout);
        }

        [Test]
        public void 혼자_하다_빠지면_아무도_안_남는다()
        {
            Listen(Course(1, 9));
            var a = Add("a", lost: 8);
            Run(0f, 1f);
            sendsSnapshot = false;
            a.Lost = 9;   // 혼자면 서버는 10점과 견줘 깎는다
            Round(1f, ("a", 1));
            Run(1f, 6f);
            Assert.IsTrue(board.IsDecided);
            Assert.IsTrue(board.Wipeout);
        }

        [Test]
        public void 끊긴_사람은_칸이_가장_많아도_우승자로_안_부른다()
        {
            Listen(Course(2, 1));
            Add("a"); Add("b", lost: 2);
            Run(0f, 1f);
            Away("a");
            Round(1f, ("a", 10), ("b", 10));
            Run(1f, 6f);
            CollectionAssert.Contains(log, "decided b");
        }

        [Test]
        public void 판_중간에_다시_들어오면_첫_스냅샷부터_바로_그린다()
        {
            var course = Course(2, 9);
            course.ApplyClosedTicks(new long[] { 100, 400, 700 });
            Listen(course);
            Add("a"); var b = Add("b");   // 몸은 0칸으로 만들어지고 스냅샷은 그다음에 온다
            Run(0f, 0.1f);
            b.Lost = 9;
            Run(0.12f, 0.16f);
            Assert.IsTrue(board.IsOut("b"));
            Assert.IsEmpty(log);
        }

        [Test]
        public void 승부가_난_뒤의_새_과녁은_감춘다()
        {
            var course = Course(2, 9);
            Listen(course);
            Add("a"); Add("b", lost: 7);
            Run(0f, 1f);
            Assert.IsFalse(board.HidesTarget(1));
            course.ApplyClosedTicks(new long[] { 100 });
            Round(1f, ("a", 10), ("b", 1));
            Run(1f, 6f);
            Assert.IsTrue(board.IsDecided);
            Assert.IsFalse(board.HidesTarget(0));
            Assert.IsTrue(board.HidesTarget(1));
        }

        [Test]
        public void 일등보다_못_쏜_만큼_철컥에_맞춰_내려온다()
        {
            Add("a"); Add("b");
            Run(0f, 1f);
            Assert.AreEqual(9, CountOf("a"));
            Round(1f, ("a", 10), ("b", 8));
            Run(1f, 1.5f);
            Assert.AreEqual(9, CountOf("b"), "점수를 보는 동안엔 아직 안 내려온다");
            Run(1.5f, 4f);
            Assert.AreEqual(9, CountOf("a"));
            Assert.AreEqual(7, CountOf("b"));
            CollectionAssert.AreEqual(new[] { "clunk0", "clunk1" }, log);
        }

        [Test]
        public void 점수_스냅샷이_먼저_와도_숫자가_미리_안_줄고_두_번_안_센다()
        {
            Add("a"); var b = Add("b");
            Run(0f, 1f);
            b.Lost = 3;
            sendsSnapshot = false;
            Run(1f, 1.4f);
            Assert.AreEqual(9, CountOf("b"));
            Round(1.4f, ("a", 10), ("b", 0));
            Run(1.4f, 9f);
            Assert.AreEqual(6, CountOf("b"));
        }

        [Test]
        public void 결과를_놓쳤으면_스냅샷을_따라간다()
        {
            Add("a"); var b = Add("b");
            Run(0f, 1f);
            b.Lost = 2;
            Run(1f, 2.5f);
            Assert.AreEqual(7, CountOf("b"));
        }

        [Test]
        public void 닿으면_펑_풍덩_그리고_승부가_난다()
        {
            Add("a"); Add("b", lost: 7);
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 1));
            Run(1f, 6f);
            CollectionAssert.AreEqual(new[] { "clunk0", "clunk1", "pop b", "splash b", "decided a" }, log);
            Assert.IsTrue(board.IsOut("b"));
            Assert.AreEqual("a", board.Champion);
        }

        [Test]
        public void 세_명_중_하나가_빠지면_판은_계속된다()
        {
            Add("a"); Add("b"); Add("c", lost: 9);
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 9), ("c", 1));
            Run(1f, 6f);
            CollectionAssert.Contains(log, "pop c");
            Assert.IsFalse(board.IsDecided);
            //  떨어진 사람은 다음 결과에 없다 — 그대로 바다에 있어야 한다.
            Round(7f, ("a", 10), ("b", 10));
            Run(7f, 11f);
            Assert.IsTrue(board.IsOut("c"));
            Assert.AreEqual(1, log.FindAll(x => x == "pop c").Count);
        }

        [Test]
        public void 중간에_들어온_사람에게는_이미_빠진_사람이_다시_안_터진다()
        {
            Add("a"); Add("b", lost: 9);
            Run(0f, 3f);
            Assert.IsTrue(board.IsOut("b"));
            Assert.IsEmpty(log);
        }

        [Test]
        public void 판_중간에_나간_사람은_남은_사람으로_안_센다()
        {
            Add("a"); Add("b", lost: 7); Add("c");
            Run(0f, 1f);
            registry.Remove("c");
            Round(1f, ("a", 10), ("b", 1));
            Run(1f, 7f);
            CollectionAssert.Contains(log, "decided a");
        }

        [Test]
        public void 첫_결과_전과_안_깎인_뒤에는_바늘이_닿은_것으로_보지_않는다()
        {
            Add("a"); Add("b");
            Run(0f, 1f);
            Assert.IsTrue(board.TryGet("a", out var line));
            Assert.IsFalse(line.Touching);
            Assert.IsFalse(line.Danger);
        }

        [Test]
        public void 둘이_함께_닿으면_한_사람만_비추지_않는다()
        {
            Add("a"); Add("b", lost: 8); Add("c", lost: 8);
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 7), ("c", 9));
            Run(1f, 1f + ArcheryNeedleShow.TouchAt(2, 3) + 0.1f);
            Assert.IsTrue(board.TryGetOnlyTouching(out string id));
            Assert.AreEqual("b", id);

            SetUp();
            Add("a"); Add("b", lost: 8); Add("c", lost: 8);
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 7), ("c", 7));
            Run(1f, 1f + ArcheryNeedleShow.TouchAt(2, 3) + 0.1f);
            Assert.IsFalse(board.TryGetOnlyTouching(out _));
        }

        [Test]
        public void 안_깎이는_라운드는_조용하다()
        {
            Add("a"); Add("b");
            Run(0f, 1f);
            Round(1f, ("a", 7), ("b", 7));
            Run(1f, 5f);
            Assert.IsEmpty(log);
            Assert.AreEqual(9, CountOf("b"));
        }
    }
}
