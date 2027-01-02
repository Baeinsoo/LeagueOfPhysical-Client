using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryPlankBoardTests
    {
        private GameFramework.World.EntityRegistry registry;
        private ArcheryShootOffResultTracker tracker;
        private ArcheryPlankBoard board;
        private PlayerPresenceStore presence;
        private readonly List<string> log = new List<string>();
        private bool sendsSnapshot;
        private bool nextRoundIsOn;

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
            nextRoundIsOn = false;
            board = new ArcheryPlankBoard(course, registry, tracker, presence, () => nextRoundIsOn);
            board.Stepped += i => log.Add("step" + i);
            board.Fell += id => log.Add("fall " + id);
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

        private void Round(float at, params (string id, int points)[] shots) => Round(at, 0, shots);

        private void Round(float at, int round, params (string id, int points)[] shots)
        {
            var list = new List<ArcheryRoundPlacement>();
            int best = 0;
            foreach (var s in shots) { best = Mathf.Max(best, s.points); }
            foreach (var s in shots)
            {
                //  서버는 결과와 함께 깎인 칸의 합도 스냅샷으로 보낸다.
                if (sendsSnapshot) { registry.Get(s.id).Get<ArcheryScore>().Lost += new ArcherySteps().LossOf(s.points, best, round); }
                list.Add(new ArcheryRoundPlacement(s.id, s.points > 0, Vector2.zero, (10 - s.points) * 0.05f, 0, s.points));
            }
            tracker.OnRoundResult(new ArcheryRoundResultEvent(round, 1, list), at);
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
            Assert.AreEqual(0, ArcheryTargetView.DrawnStep(course, shown - 1, 0, onStage: true));
            Assert.AreEqual(1, ArcheryTargetView.DrawnStep(course, shown, 0, onStage: true));
            Assert.AreEqual(0, course.IndexAt(shown, 0), "아직 쏠 수는 없다");
            Assert.AreEqual(-1, ArcheryTargetView.DrawnStep(course, 0, long.MaxValue, onStage: true));
        }

        private sealed class Seed : IMatchSeed { public ulong Value => 1UL; }

        private static ArcheryCourse Course(int players, int rounds, ArcheryRangeLayout layout = null, int tenPush = 0, bool set = false)
        {
            var stands = new List<ArcheryRangeStand>();
            for (int i = 0; i < rounds; i++) { stands.Add(new ArcheryRangeStand(0, 10f, 250, 0f, 0f)); }
            var config = new ArcheryConfig(120, 3, 5, 3.5f, 0.3f, 0.6f, 1.2f, 0f, 1f, 1.2f, 2.5f, 0f, 1.2f, 2.4f, 12, 20,
                                           new List<ArcheryTargetKind>(), set ? ArcheryCourseKind.SetLanes : ArcheryCourseKind.ShootOff, 0,
                                           new ArcheryRangeSettings(default, stands, 200), 
                                           steps: set ? new ArcherySteps(5, 5, 0, 4, 2, 27) : new ArcherySteps(tenPush: tenPush));
            var course = new ArcheryCourse(config, new Seed(), new string[0], 0.02f, () => layout);
            course.SetRosterCount(players);
            return course;
        }

        [Test]
        public void 세트_맵은_넓은_화면을_보는_동안_과녁을_바꾸지_않는다()
        {
            var root = new GameObject("lane");
            var lane = root.AddComponent<ArcheryLane>();
            lane.Stands = new[] { root.transform };
            var course = Course(3, 12, ArcheryRangeLayout.From(new List<ArcheryLane> { lane }), set: true);
            Object.DestroyImmediate(root);
            long swap = course.ResultEndTick(0, 0), next = course.RoundStartTick(1, 0);
            Assert.AreEqual(1, ArcheryTargetView.DrawnStep(course, swap, 0, onStage: false));
            Assert.AreEqual(0, ArcheryTargetView.DrawnStep(course, swap, 0, onStage: true));
            Assert.AreEqual(1, ArcheryTargetView.DrawnStep(course, next, 0, onStage: true), "쏠 때가 되면 무조건 새 과녁");
        }

        [Test]
        public void 합계가_나온_뒤에_고쳐진_점수는_조용히_적기만_한다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);
            SetRound(1f, 0, ("a", 28), ("b", 27), ("c", 26));
            board.Refresh(1f + board.Show.SumsDoneAt - 0.05f);
            Assert.IsFalse(board.ResultIsOut);
            board.Refresh(1f + board.Show.SumsDoneAt + 0.05f);
            Assert.IsTrue(board.ResultIsOut);
            board.Refresh(1f + board.Show.Length + 0.1f);
            Assert.IsFalse(board.ResultIsOut, "다음 세트의 점수는 크게 알린다");
        }

        private void SetRound(float at, int round, params (string id, int points)[] sums)
        {
            sendsSnapshot = false;
            Round(at, round, sums);
            board.Refresh(at);
        }

        [Test]
        public void 세트는_합계_차이만큼_다섯_칸까지_벌어진다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);
            SetRound(1f, 0, ("a", 28), ("b", 26), ("c", 10));
            Assert.IsFalse(board.SumsShown);
            Run(1f, 1f + board.Show.StepsDoneAt + 0.05f);
            Assert.IsTrue(board.SumsShown);
            Assert.AreEqual((8, 6, 3), (CountOf("a"), CountOf("b"), CountOf("c")));
            Assert.IsFalse(board.IsKeySet, "흔한 결과는 그냥 지나간다");
            Assert.IsNull(board.Star);
        }

        [Test]
        public void 막판에는_1등이_아니면_더_벌어진다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);
            SetRound(1f, 3, ("a", 28), ("b", 27), ("c", 28));
            Run(1f, 1f + board.Show.StepsDoneAt + 0.05f);
            Assert.AreEqual((8, 5, 8), (CountOf("a"), CountOf("b"), CountOf("c")));
        }

        [Test]
        public void 막판_벌칙은_앞_세트가_끝나면_알_수_있다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);
            SetRound(1f, 2, ("a", 28), ("b", 27), ("c", 28));
            Assert.AreEqual(2, board.ExtraLoss);
        }

        [Test]
        public void 막_끝난_세트의_결과가_뜨기_전에는_다음_세트의_벌칙을_말하지_않는다()
        {
            var course = Course(3, 12, set: true);
            Listen(course);
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);
            SetRound(1f, 1, ("a", 28), ("b", 28), ("c", 28));
            Run(1f, 1f + board.Show.Length + 0.1f);
            course.ApplyClosedTicks(new long[] { 100, 400, 700 }, new[] { 195, 195, 195 });
            Assert.AreEqual(0, board.ExtraLoss);
        }

        [Test]
        public void 막판에_돌아와도_막판_벌칙을_말한다()
        {
            var course = Course(3, 12, set: true);
            Listen(course);
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);   // 지난 라운드 소식은 접속한 뒤에야 온다
            course.ApplyClosedTicks(new long[] { 100, 400, 700, 1000 }, new[] { 195, 195, 195, 195 });
            board.Refresh(0.6f);
            Assert.AreEqual(4, board.ExtraLoss);
        }

        [Test]
        public void 한_칸_남기고_버틴_한_명을_비춘다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b", lost: 5); Add("c");
            board.Refresh(0.5f);
            SetRound(1f, 0, ("a", 28), ("b", 26), ("c", 10));
            Assert.AreEqual(("b", ArcherySetHero.NearMiss), (board.Star, board.Hero));
            Assert.IsFalse(board.OnStar);
            board.Refresh(1f + board.Show.StepsDoneAt + 0.3f);
            Assert.IsTrue(board.OnStar);
            board.Refresh(1f + board.Show.Length + 0.1f);
            Assert.IsFalse(board.OnStar);
        }

        [Test]
        public void 벼랑_끝에서_1등을_한_사람은_남들이_벌어질_때부터_비춘다()
        {
            Listen(Course(3, 12, set: true));
            Add("a", lost: 6); Add("b"); Add("c");
            board.Refresh(0.5f);
            SetRound(1f, 0, ("a", 28), ("b", 26), ("c", 10));
            Assert.AreEqual(("a", ArcherySetHero.Clutch), (board.Star, board.Hero));
            board.Refresh(1f + board.Show.StepAt(0) + 0.15f);
            Assert.IsTrue(board.OnStar);
        }

        [Test]
        public void 떨어져서_둘만_남으면_떨어지는_쪽을_보고_둘이_마주_본다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b", lost: 7); Add("c", lost: 5);
            board.Refresh(0.5f);
            Assert.IsFalse(board.IsFinalTwo);
            SetRound(1f, 0, ("a", 28), ("b", 20), ("c", 26));
            Assert.IsNull(board.Star);
            Assert.AreEqual(1, board.Falls);
            float duelAt = 1f + board.Show.Length - ArcheryResultShow.DuelSeconds;
            Run(1f, duelAt - 0.05f);
            Assert.IsFalse(board.OnDuel);
            CollectionAssert.Contains(log, "fall b");
            CollectionAssert.Contains(log, "splash b", "마주 보기 전에 다 떨어졌다");
            board.Refresh(duelAt + 0.1f);
            Assert.IsTrue(board.OnDuel);
            Assert.IsTrue(board.IsFinalTwo);
        }

        [Test]
        public void 떨어진_사람의_과녁은_그_라운드만_남는다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b", lost: 7); Add("c");
            board.Refresh(0.5f);
            SetRound(1f, 0, ("a", 28), ("b", 20), ("c", 26));
            Run(1f, 1f + board.Show.StepsDoneAt + 0.1f);
            Assert.IsTrue(board.IsOut("b"));
            Assert.IsTrue(board.KeepsTarget("b", 0));
            Assert.IsFalse(board.KeepsTarget("b", 1), "다음 과녁은 안 선다");
            board.Refresh(1f + board.Show.Length + 0.1f);
            Assert.IsTrue(board.KeepsTarget("b", 0), "그 라운드의 화살이 그려지는 동안은 과녁도 같이 있어야 한다");
        }

        [Test]
        public void 승부가_나도_떨어진_사람의_과녁은_화살과_함께_끝까지_남는다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b", lost: 7); Add("c", lost: 7);
            board.Refresh(0.5f);
            SetRound(1f, 2, ("a", 28), ("b", 20), ("c", 20));
            Run(1f, 1f + board.Show.Length + 0.5f);
            Assert.IsTrue(board.IsDecided);
            Assert.IsTrue(board.KeepsTarget("b", 2));
        }

        [Test]
        public void 서버가_남은_칸까지만_깎아_보내도_떨어진_사람의_과녁은_남는다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); var b = Add("b", lost: 7); Add("c");
            board.Refresh(0.5f);
            SetRound(1f, 0, ("a", 28), ("b", 10), ("c", 28));
            b.Lost = new ArcherySteps().StartSteps(3);
            Run(1f, 1f + board.Show.Length + 3f);
            Assert.IsTrue(board.IsOut("b"));
            Assert.IsTrue(board.KeepsTarget("b", 0));
        }

        [Test]
        public void 결과를_다_본_라운드의_과녁은_다시_보러_가지_않는다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);
            Assert.IsFalse(board.HasSeen(0));
            SetRound(1f, 0, ("a", 28), ("b", 27), ("c", 26));
            Assert.IsFalse(board.HasSeen(0), "아직 보는 중");
            board.Refresh(1f + board.Show.Length + 0.05f);
            Assert.IsTrue(board.HasSeen(0));
            Assert.IsFalse(board.HasSeen(1));
        }

        [Test]
        public void 식은땀은_막판_벌칙과_상관없이_몇_칸_안_남은_사람만_흘린다()
        {
            Assert.IsTrue(ArcheryPlankView.Sweats(3, false));
            Assert.IsFalse(ArcheryPlankView.Sweats(4, false));
            Assert.IsFalse(ArcheryPlankView.Sweats(0, true));
        }

        [Test]
        public void 승부가_나면_마주_보지_않는다()
        {
            Listen(Course(3, 12, set: true));
            Add("a"); Add("b", lost: 7); Add("c", lost: 7);
            board.Refresh(0.5f);
            SetRound(1f, 2, ("a", 28), ("b", 20), ("c", 20));
            board.Refresh(1f + board.Show.Length - 0.5f);
            Assert.IsFalse(board.OnDuel);
            Assert.IsFalse(board.IsFinalTwo);
        }

        [Test]
        public void 둘이_겨루는_중요한_세트는_1등_합계_앞에서_숨을_죽인다()
        {
            Listen(Course(2, 12, set: true));
            Add("a"); Add("b", lost: 4);
            board.Refresh(0.5f);
            SetRound(1f, 0, ("a", 28), ("b", 26));
            Assert.IsTrue(board.IsKeySet);
            board.Refresh(1f + board.Show.SumsDoneAt - 0.1f);
            Assert.IsTrue(board.AwaitsTop);
            board.Refresh(1f + board.Show.SumsDoneAt + 0.01f);
            Assert.IsFalse(board.AwaitsTop);
        }

        [Test]
        public void 누가_10점을_쏘면_못_쏜_사람이_첫_박자에_함께_벌어진다()
        {
            sendsSnapshot = false;
            Listen(Course(3, 9, tenPush: 1));
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);
            Round(1f, ("a", 10), ("b", 9), ("c", 8));
            board.Refresh(1f);
            Run(1f, 1f + board.Show.StepAt(0) + 0.05f);
            Assert.AreEqual(10, CountOf("a"));
            Assert.AreEqual(9, CountOf("b"));
            Assert.AreEqual(9, CountOf("c"));
            Assert.IsTrue(board.IsTenPush(0));
            Assert.IsFalse(board.IsTenPush(1));

            Run(1f + board.Show.StepAt(1) - 0.1f, 1f + board.Show.StepAt(1) - 0.05f);
            Assert.AreEqual(9, CountOf("b"), "뜸을 들인 뒤에 각자 모자란 만큼 벌어진다");
            Run(1f + board.Show.StepAt(1), 1f + board.Show.StepAt(2) + 0.05f);
            Assert.AreEqual(8, CountOf("b"));
            Assert.AreEqual(7, CountOf("c"));
        }

        [Test]
        public void 네_칸이면_이제_한_발에_떨어질_수_있다()
        {
            Listen(Course(2, 9, tenPush: 1));
            Add("a", lost: 5); Add("b", lost: 4);
            board.Refresh(0.5f);
            Assert.IsTrue(board.TryGet("a", out var a) && a.Danger);
            Assert.IsTrue(board.TryGet("b", out var b) && b.Danger == false);
        }

        [Test]
        public void 혼자_하는_판에는_10점_규칙이_없어_네_칸이면_아직_안전하다()
        {
            Listen(Course(1, 9, tenPush: 1));
            Add("a", lost: new ArcherySteps().StartSteps(1) - 4);
            board.Refresh(0.5f);
            Assert.AreEqual(0, board.TenPushSteps);
            Assert.IsTrue(board.TryGet("a", out var a) && a.Danger == false);
        }

        [Test]
        public void 평범한_라운드는_과녁_앞에_머문_채_칸만_센다()
        {
            sendsSnapshot = false;
            Listen(Course(3, 9, tenPush: 1));
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);
            Round(1f, 1, ("a", 9), ("b", 8), ("c", 7));
            board.Refresh(1f);
            Run(1f, 1f + board.Show.StepAt(1) + 0.05f);
            Assert.IsTrue(board.CountsSteps);
            Assert.IsFalse(board.OnStage);
            Assert.AreEqual(9, CountOf("b"));
            Assert.AreEqual(8, CountOf("c"));
        }

        [Test]
        public void 누가_10점을_쏘면_벌어지기_전에_조용해진다()
        {
            sendsSnapshot = false;
            Listen(Course(3, 9, tenPush: 1));
            Add("a"); Add("b"); Add("c");
            board.Refresh(0.5f);
            Round(1f, 1, ("a", 10), ("b", 8), ("c", 7));
            board.Refresh(1f);
            Run(1f, 1f + board.Show.StepAt(0) - 0.05f);
            Assert.IsTrue(board.OnStage && board.Hush);
            Run(1f + board.Show.StepAt(0), 1f + board.Show.StepAt(0) + 0.05f);
            Assert.IsFalse(board.Hush);
        }

        [Test]
        public void 이미_떨어지는_사람에게는_남은_박자가_더_안_온다()
        {
            Add("a"); Add("b", lost: 8); Add("c");
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 0), ("c", 0));
            board.Refresh(1f);
            Run(1f, 1f + board.Show.StepAt(2) + 0.05f);
            Assert.IsTrue(board.IsStepping("c", 2));
            Assert.IsFalse(board.IsStepping("b", 2));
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
            Run(2.5f, 10f);
            Assert.AreEqual(3, CountOf("b"));
            CollectionAssert.DoesNotContain(log, "fall b");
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
            Run(2.6f, 10f);
            Assert.AreEqual(3, CountOf("b"));
            CollectionAssert.DoesNotContain(log, "fall b");
        }

        [Test]
        public void 잘못_난_승부는_스냅샷이_바로잡으면_되돌린다()
        {
            Add("a"); var b = Add("b", lost: 7);
            Run(0f, 1f);
            sendsSnapshot = false;
            Round(1f, ("a", 10), ("b", 1));   // 서버 스냅샷은 7칸 그대로다
            Run(1f, 7.2f);
            Assert.IsTrue(board.IsDecided);
            b.Lost = 6;
            Run(7.2f, 12f);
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
            Run(1f, 10f);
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
            Run(1f, 10f);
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
            Run(1f, 10f);
            CollectionAssert.Contains(log, "decided b");
        }

        [Test]
        public void 판_중간에_다시_들어오면_첫_스냅샷부터_바로_그린다()
        {
            var course = Course(2, 9);
            course.ApplyClosedTicks(new long[] { 100, 400, 700 }, new[] { 195, 195, 195 });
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
            course.ApplyClosedTicks(new long[] { 100 }, new[] { 195 });
            Round(1f, ("a", 10), ("b", 1));
            Run(1f, 10f);
            Assert.IsTrue(board.IsDecided);
            Assert.IsFalse(board.HidesTarget(0));
            Assert.IsTrue(board.HidesTarget(1));
        }

        [Test]
        public void 일등보다_못_쏜_만큼_박자에_맞춰_벌어진다()
        {
            Add("a"); Add("b");
            Run(0f, 1f);
            Assert.AreEqual(9, CountOf("a"));
            Round(1f, ("a", 10), ("b", 8));
            board.Refresh(1f);
            Run(1f, 1f + board.Show.StepAt(0) - 0.05f);
            Assert.AreEqual(9, CountOf("b"), "화살을 보는 동안엔 아직 안 벌어진다");
            Run(1f + board.Show.StepAt(0), 5f);
            Assert.AreEqual(9, CountOf("a"));
            Assert.AreEqual(7, CountOf("b"));
            CollectionAssert.AreEqual(new[] { "step0", "step1" }, log);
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
            Run(1.4f, 10f);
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
        public void 마지막_칸이면_어라_풍덩_그리고_승부가_난다()
        {
            Add("a"); Add("b", lost: 7);
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 1));
            Run(1f, 10f);
            CollectionAssert.AreEqual(new[] { "step0", "step1", "fall b", "splash b", "decided a" }, log);
            Assert.IsTrue(board.IsOut("b"));
            Assert.AreEqual("a", board.Champion);
        }

        [Test]
        public void 세_명_중_하나가_빠지면_판은_계속된다()
        {
            Add("a"); Add("b"); Add("c", lost: 9);
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 9), ("c", 1));
            Run(1f, 10f);
            CollectionAssert.Contains(log, "fall c");
            Assert.IsFalse(board.IsDecided);
            //  떨어진 사람은 다음 결과에 없다 — 그대로 바다에 있어야 한다.
            Round(11f, ("a", 10), ("b", 10));
            Run(11f, 16f);
            Assert.IsTrue(board.IsOut("c"));
            Assert.AreEqual(1, log.FindAll(x => x == "fall c").Count);
        }

        [Test]
        public void 중간에_들어온_사람에게는_이미_빠진_사람이_다시_안_떨어진다()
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
            Run(1f, 10f);
            CollectionAssert.Contains(log, "decided a");
        }

        [Test]
        public void 첫_결과_전에는_아무도_안_위험하고_안_떨어진다()
        {
            Add("a"); Add("b");
            Run(0f, 1f);
            Assert.IsTrue(board.TryGet("a", out var line));
            Assert.IsFalse(line.Fallen);
            Assert.IsFalse(line.Danger);
            Assert.IsFalse(board.OnStage);
            Assert.IsFalse(board.AnyOut);
        }

        [Test]
        public void 화살을_다_보여_준_뒤에야_무대로_넘어가고_떨어질_때만_바다를_비춘다()
        {
            Add("a"); Add("b", lost: 7);
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 1));
            board.Refresh(1f);
            Run(1f, 1f + board.Show.PushAt - 0.05f);
            Assert.IsFalse(board.OnStage);
            Run(1f + board.Show.PushAt + 0.01f, 1f + board.Show.StepAt(1) + 0.1f);
            Assert.IsTrue(board.OnStage);
            Assert.IsTrue(board.IsOut("b"));
            Assert.IsFalse(board.ShowsSea, "허공을 달리는 동안은 얼굴을 본다");
            Run(1f + board.Show.StepAt(1) + 0.12f, 1f + board.Show.StepAt(1) + ArcheryPlankShow.DropAt);
            Assert.IsTrue(board.ShowsSea);
        }

        [Test]
        public void 소식이_늦어_다음_라운드가_시작됐으면_연출을_건너뛰어_화면을_안_가린다()
        {
            Add("a"); Add("b", lost: 7); Add("c");
            Run(0f, 1f);
            nextRoundIsOn = true;
            Round(1f, ("a", 10), ("b", 1), ("c", 8));
            board.Refresh(1.02f);
            Assert.IsFalse(board.Showing);
            Assert.IsFalse(board.OnStage);
            Assert.AreEqual(8, CountOf("c"), "칸은 그대로 반영한다");
            Assert.IsTrue(board.IsOut("b"));
        }

        [Test]
        public void 연출_도중에_다음_라운드가_시작되면_거기서_끝낸다()
        {
            Add("a"); Add("b"); Add("c");
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 8), ("c", 8));
            board.Refresh(1f);
            Run(1f, 1f + board.Show.StepAt(0) + 0.05f);
            Assert.IsTrue(board.OnStage);
            nextRoundIsOn = true;
            board.Refresh(4f);
            Assert.IsFalse(board.OnStage);
            Assert.AreEqual(8, CountOf("b"));
        }

        [Test]
        public void 남은_칸보다_많이_모자라도_연출_길이는_서버와_같다()
        {
            Add("a"); Add("b", lost: 9); Add("c");
            Run(0f, 1f);
            Round(1f, ("a", 10), ("b", 0), ("c", 10));   // b는 한 칸만 남았다
            board.Refresh(1f);
            float length = new ArcheryResultShow(3, 1, someoneFalls: true, tenPush: 0, firstOrLast: true).Length;
            Run(1.02f, 1f + length - 0.03f);
            Assert.IsTrue(board.Showing);
            board.Refresh(1f + length + 0.01f);
            Assert.IsFalse(board.Showing);
        }

        [Test]
        public void 안_깎이는_라운드는_조용하다()
        {
            Add("a"); Add("b");
            Run(0f, 1f);
            Round(1f, ("a", 7), ("b", 7));
            Run(1f, 8f);
            Assert.IsEmpty(log);
            Assert.AreEqual(9, CountOf("b"));
        }
    }
}
