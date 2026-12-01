using NUnit.Framework;
using UnityEngine;
using TG = LOP.TriGrab;

namespace LOP.Tests
{
    /// <summary>카드 자리 묻기 — 서버가 자리를 안 보내고 식으로 계산한다.</summary>
    public class TriGrabCardTrackTests
    {
        [Test]
        public void CardTrack_AnswersFromFormula_AnyTick()
        {
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1, formStart: 100);
            m.Cards.Add(TriGrabClientStateTests.Placed(new TriGrabRingCardWire { Id = 1 }, 2f, -1f));
            state.Apply(m);
            var track = new TriGrabCardTrack(state);

            Assert.IsTrue(track.TryGet(1, 100.0, out var p));
            Assert.AreEqual(2f, p.x, 1e-4f);
            Assert.AreEqual(-1f, p.y, 1e-4f);
            Assert.IsTrue(track.TryGet(1, 100.5, out var q));
            Assert.AreNotEqual(p, q, "소수 틱도 식으로 — 틱 사이가 이어진다");
            Assert.IsFalse(track.TryGet(9, 100.0, out _), "모르는 카드");
            Assert.IsFalse(new TriGrabCardTrack(null).TryGet(1, 100.0, out _), "상태가 없으면 답이 없다");
        }

        [Test]
        public void CardTrack_RemovesGoneCards()
        {
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1);
            m.Cards.Add(new TriGrabRingCardWire { Id = 3, Ok = true });
            state.Apply(m);
            var track = new TriGrabCardTrack(state);
            Assert.IsTrue(track.TryGet(3, 10.0, out _), "양성 대조 — 살아 있으면 자리가 나온다");

            var gone = TriGrabClientStateTests.Msg(2);
            gone.Cards.Add(new TriGrabRingCardWire { Id = 3, Ok = true, Gone = true });
            state.Apply(gone);
            Assert.IsFalse(track.TryGet(3, 10.0, out _), "잡혀서 사라진 카드는 안 그린다");
        }

        [Test]
        public void CardTrack_NoFormationYet_NoAnswer()
        {
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1);
            m.SeatCount = 0;
            m.Cards.Add(new TriGrabRingCardWire { Id = 3 });
            state.Apply(m);
            Assert.IsFalse(new TriGrabCardTrack(state).TryGet(3, 10.0, out _));
        }
    }
}
