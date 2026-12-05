using R3;
using NUnit.Framework;

namespace LOP.Tests
{
    public class ElevatorClientStateTests
    {
        static ElevatorStateToC Msg(int version, long tick = 100)
        {
            var m = new ElevatorStateToC { Version = version, Phase = 1, Capacity = 7, Tick = tick };
            m.Players.Add(new ElevatorPlayerWire { EntityId = "me", Score = version, CarriedBoxId = -1 });
            return m;
        }

        [Test]
        public void Apply_NewerVersion_Replaces()
        {
            var state = new ElevatorClientState();
            int changes = 0;
            using var sub = state.Changed.Subscribe(_ => changes++);
            Assert.AreEqual(LOP.Elevator.ElevatorPhase.Waiting, state.State.Phase, "처음엔 빈 상태");

            Assert.IsTrue(state.Apply(Msg(0)), "판본 0도 첫 메시지로 받는다");
            Assert.IsTrue(state.Apply(Msg(5, 222)));
            Assert.AreEqual(LOP.Elevator.ElevatorPhase.Live, state.State.Phase);
            Assert.AreEqual(5, state.State.Version);
            Assert.AreEqual(222, state.ServerTick);
            Assert.IsTrue(state.TryGetPlayer("me", out var me));
            Assert.AreEqual(5, me.Score);
            Assert.IsFalse(state.TryGetPlayer("nobody", out _));
            Assert.AreEqual(2, changes);
        }

        [Test]
        public void Apply_SameOrOlderVersion_Ignored()
        {
            var state = new ElevatorClientState();
            int changes = 0;
            using var sub = state.Changed.Subscribe(_ => changes++);
            Assert.IsTrue(state.Apply(Msg(5, 100)));
            var before = state.State;
            Assert.IsFalse(state.Apply(Msg(5, 999)), "재전송은 상태를 다시 쓰지 않는다");
            Assert.AreSame(before, state.State);
            Assert.AreEqual(999, state.ServerTick, "재전송이어도 서버 틱은 신선하게 갱신한다");
            Assert.IsFalse(state.Apply(Msg(3, 1500)), "낡은 판본");
            Assert.AreEqual(999, state.ServerTick, "낡은 판본은 틱도 무시");
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void CarriedWeight_FromBoxes()
        {
            var state = new ElevatorClientState();
            var m = Msg(1);
            m.Players[0].CarriedBoxId = 4;
            m.Boxes.Add(new ElevatorBoxWire { Id = 3, Weight = 1, Holder = "" });
            m.Boxes.Add(new ElevatorBoxWire { Id = 4, Weight = 5, Holder = "me" });
            state.Apply(m);
            Assert.AreEqual(5, state.CarriedWeight("me"));
            Assert.AreEqual(0, state.CarriedWeight("nobody"));
            Assert.AreEqual(0, new ElevatorClientState().CarriedWeight("me"), "빈 상태");
        }
    }
}
