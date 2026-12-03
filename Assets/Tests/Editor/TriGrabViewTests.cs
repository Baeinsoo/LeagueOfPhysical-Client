using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using TG = LOP.TriGrab;

namespace LOP.Tests
{
    /// <summary>그림 — 동전 풀, 손끝 식, 두더지 높이, 주문·연출 글, 탑뷰 카메라.</summary>
    public class TriGrabViewTests
    {
        sealed class FakeCoin { public bool Hidden; }

        [Test]
        public void CardsView_SpawnsAndRecyclesCoins()
        {
            var pool = new TriGrabPool<FakeCoin>(() => new FakeCoin(), c => c.Hidden = true);
            var a = pool.Get(1, out bool freshA);
            var b = pool.Get(2, out _);
            pool.EndFrame();
            Assert.IsTrue(freshA);
            Assert.AreEqual(2, pool.Made);

            Assert.AreSame(a, pool.Get(1, out bool freshAgain), "같은 카드는 같은 동전");
            Assert.IsFalse(freshAgain);
            pool.EndFrame();
            Assert.IsTrue(b.Hidden, "이번 프레임에 안 쓴 동전(잡혀 간 카드)은 숨긴다");
            Assert.AreEqual(1, pool.InUse);

            var c = pool.Get(3, out bool freshC);
            Assert.AreSame(b, c, "새 카드는 숨겨 둔 동전을 다시 쓴다");
            Assert.IsTrue(freshC);
            Assert.AreEqual(2, pool.Made, "새로 만들지 않는다");
        }

        [Test]
        public void 새_카드는_작게_위에서_떨어지고_다_나타나면_제자리()
        {
            var card = new TG.TriGrabCard { BornTick = 100 };
            TriGrabCardsView.Pop(card, 100.0, true, out float s0, out float lift0);
            Assert.AreEqual(0.35f, s0, 1e-4f);
            Assert.AreEqual(TriGrabCardsView.PopDrop, lift0, 1e-4f);
            TriGrabCardsView.Pop(card, 100 + TG.TriGrabConfig.PopTicks, true, out float s1, out float lift1);
            Assert.AreEqual(1f, s1, 1e-4f);
            Assert.AreEqual(0f, lift1, 1e-4f);
            TriGrabCardsView.Pop(card, 100.0, false, out float sRes, out _);
            Assert.AreEqual(1f, sRes, "Live가 아니면 다 나타난 것으로 그린다");
        }

        [Test]
        public void 끌려가는_카드는_주인_손끝에_붙는다()
        {
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1, formStart: 107);
            m.Cards.Add(new TriGrabRingCardWire { Id = 5, CarriedBy = "b" });
            m.Cards.Add(TriGrabClientStateTests.Placed(new TriGrabRingCardWire { Id = 6 }, 1f, 1f));
            m.Hooks.Add(new TriGrabRingHookWire
            {
                OwnerId = "b", FireTick = 100, OriginX = 8f, OriginZ = 0f, DirX = -1f, DirZ = 0f,
                State = (int)TG.TriGrabHookState.Back, End = (int)TG.TriGrabHookEnd.Card, CardId = 5,
                TurnTick = 105, TurnLength = 3.6f,
            });
            state.Apply(m);
            var track = new TriGrabCardTrack(state);
            var myHook = new TriGrabMyHook(state);

            state.TryGetCard(5, out var carried);
            Assert.IsTrue(TriGrabCardsView.TryCardPosition(carried, state, track, myHook, "me", 107.0, 120.0, out var p, out bool isCarried));
            Assert.IsTrue(isCarried);
            Assert.AreEqual(TriGrabHookPath.TipAt(state.HookOf("b"), 107.0), p, "남의 손은 원격 시각으로");

            state.TryGetCard(6, out var free);
            Assert.IsTrue(TriGrabCardsView.TryCardPosition(free, state, track, myHook, "me", 107.0, 120.0, out var q, out bool freeCarried));
            Assert.IsFalse(freeCarried);
            Assert.IsTrue(state.CardPosAt(free, 120.0, out var freeAtLocal));
            Assert.Less(Vector2.Distance(freeAtLocal, q), 1e-4f, "원판 위 카드는 내 몸 시각(120)의 식 자리");
            Assert.Greater(Vector2.Distance(new Vector2(1f, 1f), q), 0.05f, "원격 시각(107) 자리가 아니다(음성 대조)");
        }

        static TriGrabRingHookWire CarryHook(long turnTick) => new TriGrabRingHookWire
        {
            OwnerId = "b", FireTick = 100, OriginX = 8f, OriginZ = 0f, DirX = -1f, DirZ = 0f,
            State = (int)TG.TriGrabHookState.Back, End = (int)TG.TriGrabHookEnd.Card, CardId = 5,
            TurnTick = turnTick, TurnLength = 7f,
        };

        [Test]
        public void 잡히기_전_시각엔_카드가_제자리_잡힌_틱부터_손끝을_따라간다()
        {
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1, formStart: 107);
            m.Cards.Add(TriGrabClientStateTests.Placed(new TriGrabRingCardWire { Id = 5, CarriedBy = "b" }, 1f, 1f));
            m.Hooks.Add(CarryHook(110));
            state.Apply(m);
            var track = new TriGrabCardTrack(state);
            var myHook = new TriGrabMyHook(state);
            state.TryGetCard(5, out var card);

            Assert.IsTrue(TriGrabCardsView.TryCardPosition(card, state, track, myHook, "me", 107.0, 130.0, out var before, out bool carriedBefore));
            Assert.IsFalse(carriedBefore, "그리는 시각엔 아직 손이 닿기 전 — 손끝으로 순간이동하지 않는다");
            Assert.Less(Vector2.Distance(new Vector2(1f, 1f), before), 1e-4f);

            Assert.IsTrue(TriGrabCardsView.TryCardPosition(card, state, track, myHook, "me", 112.0, 130.0, out var after, out bool carriedAfter));
            Assert.IsTrue(carriedAfter);
            Assert.AreEqual(TriGrabHookPath.TipAt(state.HookOf("b"), 112.0), after);
        }

        [Test]
        public void 사라진_카드는_사라진_틱까지_손끝에_붙어_그린다()
        {
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1);
            m.Cards.Add(new TriGrabRingCardWire { Id = 5, CarriedBy = "b" });
            m.Hooks.Add(CarryHook(105));
            state.Apply(m);
            var hook = state.HookOf("b");
            var track = new TriGrabCardTrack(state);
            var myHook = new TriGrabMyHook(state);

            //  손이 몸에 닿아 점수가 났다 — 손은 지워지고 카드는 Gone, 정답 연출이 그 틱(118)을 알린다.
            var done = TriGrabClientStateTests.Msg(2);
            done.Cards.Add(new TriGrabRingCardWire { Id = 5, Gone = true });
            done.Fx.Add(new TriGrabRingFxWire { Kind = (int)TG.TriGrabFxKind.Correct, OwnerId = "b", X = 8f, Z = 0f, Tick = 118 });
            state.Apply(done);
            state.TryGetCard(5, out var card);

            Assert.IsTrue(TriGrabCardsView.TryCardPosition(card, state, track, myHook, "me", 110.0, 130.0, out var p, out bool carried),
                "그리는 시각(110)엔 아직 끌려오는 중");
            Assert.IsTrue(carried);
            Assert.AreEqual(TriGrabHookPath.TipAt(hook, 110.0), p);
            Assert.IsFalse(TriGrabCardsView.TryCardPosition(card, state, track, myHook, "me", 118.0, 130.0, out _, out _), "사라진 틱부터 안 그린다");
        }

        [Test]
        public void 연출이_없으면_사라진_틱은_끌던_손이_돌아온_틱()
        {
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1);
            m.Cards.Add(new TriGrabRingCardWire { Id = 5, CarriedBy = "b" });
            m.Hooks.Add(CarryHook(105));
            state.Apply(m);
            long end = TriGrabHookPath.EndTick(state.HookOf("b"));
            var track = new TriGrabCardTrack(state);
            var myHook = new TriGrabMyHook(state);
            var done = TriGrabClientStateTests.Msg(2);
            done.Cards.Add(new TriGrabRingCardWire { Id = 5, Gone = true });
            state.Apply(done);
            state.TryGetCard(5, out var card);
            Assert.IsTrue(TriGrabCardsView.TryCardPosition(card, state, track, myHook, "me", end - 1, 200.0, out _, out _));
            Assert.IsFalse(TriGrabCardsView.TryCardPosition(card, state, track, myHook, "me", end, 200.0, out _, out _));
        }

        [Test]
        public void 서버에서_지워진_남의_손은_돌아오는_틱까지_계속_그린다()
        {
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1);
            m.Cards.Add(new TriGrabRingCardWire { Id = 5, CarriedBy = "b" });
            m.Hooks.Add(CarryHook(105));
            state.Apply(m);
            var myHook = new TriGrabMyHook(state);

            var done = TriGrabClientStateTests.Msg(2);
            done.Cards.Add(new TriGrabRingCardWire { Id = 5, Gone = true });
            done.Fx.Add(new TriGrabRingFxWire { Kind = (int)TG.TriGrabFxKind.Correct, OwnerId = "b", X = 8f, Z = 0f, Tick = 118 });
            state.Apply(done);
            Assert.IsNull(state.HookOf("b"), "서버 상태에선 이미 지워졌다");

            var list = new List<TriGrabHookView.Drawn>();
            TriGrabHookView.Collect(state, myHook, "me", 110.0, 200.0, list);
            Assert.AreEqual(1, list.Count, "그리는 시각(110)엔 아직 카드를 끌고 오는 중 — 사슬 없이 카드만 날지 않게");
            Assert.AreEqual("b", list[0].Hook.Owner);
            TriGrabHookView.Collect(state, myHook, "me", 118.0, 200.0, list);
            Assert.AreEqual(0, list.Count, "돌아온 틱부터 안 그린다");
        }

        // ── 손끝 식(서버 StepOut·StepBack과 같은 틱) ──

        [Test]
        public void 나가는_손은_쏜_틱에_한_걸음_사거리_끝에서_돌아선다()
        {
            var h = TG.TriGrabHook.Fire("a", new System.Numerics.Vector2(0f, -8f), 0f, 100);
            float step = TG.TriGrabConfig.HookOutSpeed * TG.TriGrabConfig.TickSeconds;
            Assert.AreEqual(step, TriGrabHookPath.LengthAt(h, 100), 1e-4f, "서버는 쏜 틱 끝에도 한 걸음 나간다");
            Assert.AreEqual(0f, TriGrabHookPath.LengthAt(h, 99));

            //  서버 식을 그대로 돌려 사거리 끝 틱을 맞춘다(카드·두더지 없음).
            var server = TG.TriGrabHook.Fire("a", new System.Numerics.Vector2(0f, -8f), 0f, 100);
            var none = new List<TG.TriGrabCard>();
            var moles = new List<TG.TriGrabMole>();
            long tick = 100;
            for (int i = 0; i < 100 && server.State == TG.TriGrabHookState.Out; i++, tick++)
            {
                TG.TriGrabHook.StepOut(server, none, moles, tick, TG.TriGrabConfig.TickSeconds);
                Assert.AreEqual(server.Length, TriGrabHookPath.LengthAt(h, tick), 1e-3f, $"틱 {tick}");
            }
            TriGrabHookPath.Turn(h, out long turnTick, out float turnLength);
            Assert.AreEqual(server.TurnTick, turnTick);
            Assert.AreEqual(TG.TriGrabConfig.HookRange, turnLength, 1e-4f);

            //  돌아오기도 서버 StepBack과 같은 틱에 도착한다(몸은 쏜 자리에 서 있다).
            var cards = new Dictionary<int, TG.TriGrabCard>();
            long arrived = -1;
            for (int i = 0; i < 100; i++, tick++)
            {
                if (TG.TriGrabHook.StepBack(server, server.Origin, cards, TG.TriGrabConfig.TickSeconds)) { arrived = tick; break; }
                Assert.AreEqual(server.Length, TriGrabHookPath.LengthAt(h, tick), 0.6f, $"돌아오는 틱 {tick}");
            }
            Assert.AreEqual(arrived, TriGrabHookPath.EndTick(h));
        }

        [Test]
        public void 서버가_잡았다고_알린_손은_그_틱에서_돌아선다()
        {
            var h = new TG.TriGrabHook
            {
                Owner = "a", FireTick = 100, Origin = System.Numerics.Vector2.Zero, Dir = new System.Numerics.Vector2(1f, 0f),
                State = TG.TriGrabHookState.Back, TurnTick = 105, TurnLength = 4f,
            };
            Assert.AreEqual(4f, TriGrabHookPath.LengthAt(h, 105), 1e-4f, "돌아선 틱엔 돌아선 길이(나간 걸음보다 짧아도)");
            Assert.Less(TriGrabHookPath.LengthAt(h, 106), 4f);
            Assert.AreEqual((4f + TriGrabHookPath.LengthAt(h, 106)) * 0.5f, TriGrabHookPath.TipAt(h, 105.5).x, 1e-4f, "소수 틱은 이웃 틱 사이");
            Assert.IsTrue(TriGrabHookPath.IsOut(h, TriGrabHookPath.EndTick(h)));
            Assert.IsFalse(TriGrabHookPath.IsOut(h, TriGrabHookPath.EndTick(h) + 1));
        }

        [Test]
        public void 남의_손은_서버_것_내_것은_미리_그린_것을_그린다()
        {
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1);
            m.Hooks.Add(new TriGrabRingHookWire { OwnerId = "b", FireTick = 100, DirX = 1f, State = (int)TG.TriGrabHookState.Out });
            state.Apply(m);
            var mine = new TriGrabMyHook(state);
            var predicted = mine.Fire("me", Vector2.zero, 0f, 130);

            var list = new List<TriGrabHookView.Drawn>();
            TriGrabHookView.Collect(state, mine, "me", 110.0, 131.0, list);
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual("b", list[0].Hook.Owner);
            Assert.AreEqual(110.0, list[0].Tick, "남의 손은 원격 시각");
            Assert.AreSame(predicted, list[1].Hook);
            Assert.AreEqual(131.0, list[1].Tick, "내 손은 내 시각");

            TriGrabHookView.Collect(state, mine, "me", 99.0, 131.0, list);
            Assert.AreEqual(1, list.Count, "쏘기 전 시각이면 남의 손은 아직 안 그린다");
        }

        [Test]
        public void 서버가_같은_쏜_틱의_손을_보내면_서버_것으로_바꾼다()
        {
            var state = new TriGrabClientState();
            state.Apply(TriGrabClientStateTests.Msg(1));
            var mine = new TriGrabMyHook(state);
            var predicted = mine.Fire("me", Vector2.zero, 90f, 200);
            Assert.AreSame(predicted, mine.Current("me", 203));

            var m = TriGrabClientStateTests.Msg(2);
            m.Hooks.Add(new TriGrabRingHookWire { OwnerId = "me", FireTick = 201, DirX = 1f, State = (int)TG.TriGrabHookState.Back, TurnTick = 206, TurnLength = 3f, CardId = 4 });
            state.Apply(m);
            var current = mine.Current("me", 204);
            Assert.AreNotSame(predicted, current);
            Assert.AreEqual(4, current.CardId);
            Assert.IsNull(mine.Predicted);
        }

        [Test]
        public void 확인이_안_오면_기다림이_끝난_뒤_버리고_새_라운드면_바로_버린다()
        {
            var state = new TriGrabClientState();
            state.Apply(TriGrabClientStateTests.Msg(1));
            var mine = new TriGrabMyHook(state);
            mine.Fire("me", Vector2.zero, 0f, 200);
            Assert.IsNotNull(mine.Current("me", 200 + TriGrabMyHook.ConfirmWindowTicks));
            Assert.IsNull(mine.Current("me", 201 + TriGrabMyHook.ConfirmWindowTicks));

            mine.Fire("me", Vector2.zero, 0f, 300);
            var next = TriGrabClientStateTests.Msg(2, TG.TriGrabPhase.Prep);
            next.Round = 4;
            state.Apply(next);
            Assert.IsNull(mine.Current("me", 301));
        }

        // ── 두더지 ──

        [Test]
        public void MoleView_HeightFollowsTick()
        {
            var mole = new TG.TriGrabMole { Id = 1, SpawnTick = 100, StandTicks = 60 };
            Assert.AreEqual(TriGrabMoleView.SunkOffset, TriGrabMoleView.BodyY(mole, 100.0), 1e-4f, "막 생기면 땅속");
            Assert.AreEqual(TriGrabMoleView.SunkOffset + TriGrabMoleView.RiseSpan * 0.5f,
                            TriGrabMoleView.BodyY(mole, 100 + TG.TriGrabMole.RiseTicks * 0.5), 1e-4f, "솟는 중엔 소수 틱 사이를 잇는다");
            Assert.AreEqual(TriGrabMoleView.SunkOffset + TriGrabMoleView.RiseSpan, TriGrabMoleView.BodyY(mole, 130.0), 1e-4f, "서 있다");
            Assert.AreEqual(TriGrabMoleView.SunkOffset, TriGrabMoleView.BodyY(mole, 160 + TG.TriGrabMole.SinkTicks), 1e-4f, "다시 숨었다");
            Assert.AreEqual("ㅎㅎ", TriGrabMoleView.SpeechOf(new TG.TriGrabMole { SpawnTick = 100, StandTicks = 60, SayIndex = 3 }, 130.0));
            Assert.IsNull(TriGrabMoleView.SpeechOf(mole, 101.0), "덜 솟았으면 말이 없다");

            mole.BonkTick = 130;
            Assert.IsTrue(TriGrabMoleView.Bonked(mole, 131.0));
            Assert.AreEqual("★ ★", TriGrabMoleView.SpeechOf(mole, 131.0));
            Assert.IsFalse(TriGrabMoleView.Bonked(mole, 129.0));
            Assert.IsFalse(TriGrabMoleView.Bonked(mole, 130 + TG.TriGrabMole.BonkedStandTicks));
        }

        // ── 주문·연출 글 ──

        [Test]
        public void 원판_주문은_종류_목표_꼬리로_색_목표만_미끼_색()
        {
            var ink = new TG.TriGrabRule(TG.TriGrabRuleType.Ink, 2, 0);
            Assert.AreEqual("글씨 색이", TriGrabOverlayView.RuleKind(ink));
            Assert.AreEqual("파랑", TriGrabOverlayView.RuleTarget(ink));
            Assert.AreEqual("인 카드", TriGrabOverlayView.RuleSuffix(ink));
            Assert.AreEqual(TriGrabPalette.Ink(0), TriGrabOverlayView.RuleTargetColor(ink), "파랑을 빨강 글씨로 — 속임");

            var word = new TG.TriGrabRule(TG.TriGrabRuleType.Word, 3, 1);
            Assert.AreEqual("쓰인 말이", TriGrabOverlayView.RuleKind(word));
            Assert.AreEqual("초록", TriGrabOverlayView.RuleTarget(word));
            Assert.AreEqual("「초록」", TriGrabOverlayView.RuleTargetText(word));

            var wordAnimal = new TG.TriGrabRule(TG.TriGrabRuleType.Word, 2, TG.TriGrabWordType.Animal, 1, 0);
            Assert.AreEqual("「돼지」", TriGrabOverlayView.RuleTargetText(wordAnimal));
            Assert.AreEqual(Color.white, TriGrabOverlayView.RuleTargetColor(wordAnimal), "동물 이름은 칠하지 않는다");

            var pic = new TG.TriGrabRule(TG.TriGrabRuleType.Pic, 1, TG.TriGrabWordType.Animal, 0, 3);
            Assert.AreEqual("그림이", TriGrabOverlayView.RuleKind(pic));
            Assert.AreEqual("강아지", TriGrabOverlayView.RuleTarget(pic));

            var match = new TG.TriGrabRule(TG.TriGrabRuleType.Match, 0, 1);
            Assert.AreEqual("그림과 글자가", TriGrabOverlayView.RuleKind(match));
            Assert.AreEqual("같은", TriGrabOverlayView.RuleTarget(match));
            Assert.AreEqual("카드", TriGrabOverlayView.RuleSuffix(match));
            Assert.AreEqual(Color.white, TriGrabOverlayView.RuleTargetColor(match));
        }

        [Test]
        public void 얼굴_글자는_색_이름_또는_동물_이름()
        {
            Assert.AreEqual("파랑", TriGrabCardFace.WordText(TG.TriGrabWordType.Color, 2));
            Assert.AreEqual("개구리", TriGrabCardFace.WordText(TG.TriGrabWordType.Animal, 3));
            Assert.AreEqual("고양이", TriGrabCardFace.WordText(TG.TriGrabWordType.Animal, 0));
        }

        [Test]
        public void 그림_번호는_파일_이름_순서()
        {
            Assert.AreEqual("TriGrab/Critters/Cat", TriGrabCritters.ResourcePath(0));
            Assert.AreEqual("TriGrab/Critters/Toilet", TriGrabCritters.ResourcePath(6));
            Assert.IsNull(TriGrabCritters.ResourcePath(7));
            Assert.IsNull(TriGrabCritters.ResourcePath(-1));
        }

        [Test]
        public void 삼디는_켰을_때만_카드마다_모델_번호를_준다()
        {
            Assert.AreEqual(2, TriGrabCardsView.ModelIndexFor(true, 2), "켜면 그림 번호의 모델");
            Assert.AreEqual(-1, TriGrabCardsView.ModelIndexFor(false, 2), "끄면 동전");
            Assert.AreEqual(-1, TriGrabCardsView.ModelIndexFor(true, 9), "그림 번호가 이상하면 동전");
            Assert.IsTrue(TriGrabCardsView.Use3D, "기본은 켬(트랙 설계)");
        }

        [Test]
        public void 연출_글은_정답_초록_오답_빨강_빗나감은_내_것만_두더지는_대사()
        {
            Assert.AreEqual("+1", TriGrabOverlayView.FxText(Fx(TG.TriGrabFxKind.Correct, "b"), "me", out var c1));
            Assert.AreEqual(TriGrabPalette.Correct, c1);
            Assert.AreEqual("땡! −1", TriGrabOverlayView.FxText(Fx(TG.TriGrabFxKind.Wrong, "b"), "me", out var c2));
            Assert.AreEqual(TriGrabPalette.Wrong, c2);
            Assert.AreEqual("빗나감", TriGrabOverlayView.FxText(Fx(TG.TriGrabFxKind.Range, "me"), "me", out _));
            Assert.IsNull(TriGrabOverlayView.FxText(Fx(TG.TriGrabFxKind.Range, "b"), "me", out _), "남의 빗나감은 안 띄운다");
            Assert.AreEqual(TG.TriGrabMoles.BonkLines[4], TriGrabOverlayView.FxText(Fx(TG.TriGrabFxKind.MoleBonk, "b", 4), "me", out _));
        }

        static TriGrabFxEvent Fx(TG.TriGrabFxKind kind, string owner, int line = 0)
            => new TriGrabFxEvent(kind, Vector2.zero, owner, line, 100);

        [Test]
        public void 카드_면은_4색_이름과_진한_바탕()
        {
            Assert.AreEqual(new[] { "빨강", "노랑", "파랑", "초록" },
                new[] { TriGrabPalette.ColorName(0), TriGrabPalette.ColorName(1), TriGrabPalette.ColorName(2), TriGrabPalette.ColorName(3) });
            ColorUtility.TryParseHtmlString(TG.TriGrabColors.FillHex[3], out var fill);
            Assert.AreEqual(fill, TriGrabPalette.Fill(3));
            ColorUtility.TryParseHtmlString(TG.TriGrabColors.InkHex[1], out var ink);
            Assert.AreEqual(ink, TriGrabPalette.Ink(1));
        }

        // ── 로봇 ──

        [Test]
        public void 팔은_손_방향_끄는_중엔_조준_없으면_가운데를_본다()
        {
            Assert.AreEqual(new Vector2(1f, 0f), TriGrabRobotView.ArmDirection(new Vector2(0f, -7f), new Vector2(2f, 0f), false, Vector2.zero));
            Assert.AreEqual(new Vector2(0f, 1f), TriGrabRobotView.ArmDirection(new Vector2(0f, -7f), null, false, Vector2.zero));
            Assert.AreEqual(new Vector2(-1f, 0f), TriGrabRobotView.ArmDirection(new Vector2(0f, -7f), null, true, new Vector2(-3f, 0f)));
        }

        [Test]
        public void 기절_고리는_기절_끝_틱까지_차오른다()
        {
            Assert.IsFalse(TriGrabRobotView.StunRing(300, 300, 50, out _));
            Assert.IsTrue(TriGrabRobotView.StunRing(275, 300, 50, out float half));
            Assert.AreEqual(0.5f, half, 1e-4f);
        }

        // ── 카메라 ──

        [TestCase(2532f / 1170f)]
        [TestCase(1920f / 1080f)]
        [TestCase(4f / 3f)]
        public void Camera_TopDown_트랙_전체가_화면에_든다(float aspect)
        {
            var go = new GameObject("trigrab-camera-fit");
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.fieldOfView = 40f;
                camera.aspect = aspect;
                go.transform.rotation = TriGrabCameraFit.TopDown;
                go.transform.position = TriGrabCameraFit.FitPosition(camera);
                Assert.IsTrue(TriGrabCameraFit.Fits(camera));
                Assert.AreEqual(0f, go.transform.position.x, 1e-3f);
                Assert.AreEqual(0f, go.transform.position.z, 1e-3f, "트랙 가운데 바로 위");
                Assert.Less(Vector3.Distance(Vector3.down, go.transform.forward), 1e-4f, "바로 아래를 본다");
                Assert.Less(Vector3.Distance(Vector3.forward, go.transform.up), 1e-4f, "화면 위 = 월드 +z");
                Assert.AreEqual(TG.TriGrabTrack.WallInner, TriGrabCameraFit.ArenaRadius);
                //  트랙 네 끝(바깥 벽 안쪽 면)이 모두 화면 안이다.
                float x = TG.TriGrabTrack.HalfLength + TG.TriGrabTrack.WallInner, z = TG.TriGrabTrack.WallInner;
                foreach (var p in new[] { new Vector3(x, 0, 0), new Vector3(-x, 0, 0), new Vector3(0, 0, z), new Vector3(0, 0, -z) })
                {
                    var v = camera.WorldToViewportPoint(p);
                    Assert.That(v.x, Is.InRange(0f, 1f), p.ToString());
                    Assert.That(v.y, Is.InRange(0f, 1f - TriGrabCameraFit.TopReserve), p.ToString());
                }
                //  가로로 긴 트랙이 가로 화면을 채운다(양옆이 많이 비지 않는다).
                Assert.Less(camera.WorldToViewportPoint(new Vector3(x, 0, 0)).x, 1f - TriGrabCameraFit.SideMargin + 1e-3f);
                Assert.Greater(Mathf.Max(camera.WorldToViewportPoint(new Vector3(x, 0, 0)).x, 1f - camera.WorldToViewportPoint(new Vector3(0, 0, z)).y), 0.85f, "어느 한 방향은 화면에 딱 맞는다");
                //  딱 맞는 거리다 — 조금만 당기면 넘친다(너무 멀리 두지 않았다).
                go.transform.position *= 0.95f;
                Assert.IsFalse(TriGrabCameraFit.Fits(camera));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // 이름표 글씨: 폭은 동물 폭(패널 120px) 그대로, 세 글자가 안쪽 폭을 거의 꽉 채운다(12-03 사람 판: 글자가 눈에 안 들어온다).
        // 글자 폭 몫 0.76 = 판 스크린샷에서 잰 값(39px에서 "고양이" 잉크 폭 73px ÷ 패널 배율 0.82 ÷ 3글자 ÷ 39).
        [Test]
        public void 이름표_세_글자가_안쪽_폭을_꽉_채운다()
        {
            string uss = System.IO.File.ReadAllText("Assets/Resources/UI/TriGrabCard.uss");
            var word = System.Text.RegularExpressions.Regex.Match(uss, @"\.card\.tag > \.word \{[^}]*font-size:\s*(\d+)px");
            var tag = System.Text.RegularExpressions.Regex.Match(uss, @"\.card\.tag \{[^}]*height:\s*(\d+)px");
            Assert.IsTrue(word.Success && tag.Success);
            float font = float.Parse(word.Groups[1].Value), height = float.Parse(tag.Groups[1].Value);
            float inner = TriGrabCardFace.PanelPixels.x - 2f * TriGrabCardFace.TagBorder;
            float threeChars = 3f * 0.76f * font;
            Assert.LessOrEqual(threeChars, inner, "세 글자가 이름표 밖으로 넘치지 않는다");
            Assert.GreaterOrEqual(threeChars, 0.9f * inner, "세 글자가 안쪽 폭의 90% 이상");
            Assert.That(height - 2f * TriGrabCardFace.TagBorder, Is.InRange(font * 0.95f, font * 1.25f), "이름표 높이는 글씨에 맞춘다");
            Assert.AreEqual(TriGrabCardsView.CritterScale, TriGrabCardsView.CritterSignScale, "이름표 폭 = 동물 폭");
        }

        [Test]
        public void 깡총은_그림만_들썩이고_카드마다_박자가_다르다()
        {
            float maxA = 0f;
            bool differ = false;
            for (int i = 0; i < 200; i++)
            {
                double t = i * 0.05;
                float a = TriGrabCardsView.Hop(0.3f, t), b = TriGrabCardsView.Hop(4.7f, t);
                Assert.That(a, Is.InRange(0f, TriGrabCardsView.HopHeight + 1e-5f));
                Assert.That(b, Is.InRange(0f, TriGrabCardsView.HopHeight + 1e-5f));
                maxA = Mathf.Max(maxA, a);
                if (Mathf.Abs(a - b) > 0.02f) differ = true;
            }
            Assert.Greater(maxA, TriGrabCardsView.HopHeight * 0.9f, "실제로 들썩인다");
            Assert.IsTrue(differ, "카드마다 박자가 다르다");

            //  판정 자리는 대형 식 그대로 — 그리는 자리(바닥)는 깡총과 상관없다.
            var state = new TriGrabClientState();
            var m = TriGrabClientStateTests.Msg(1, formStart: 100);
            m.Cards.Add(TriGrabClientStateTests.Placed(new TriGrabRingCardWire { Id = 1 }, 2f, -1f));
            state.Apply(m);
            var track = new TriGrabCardTrack(state);
            Assert.IsTrue(track.TryGet(1, 100.0, out var p));
            Assert.AreEqual(2f, p.x, 1e-4f);
            Assert.AreEqual(-1f, p.y, 1e-4f);
        }

        [Test]
        public void 트랙_띠_메시는_위를_보고_트랙_식_안에_있다()
        {
            var mesh = TriGrabCardsView.BandMesh(TG.TriGrabTrack.FenceOuter, TG.TriGrabTrack.WallInner, 0.01f);
            try
            {
                var v = mesh.vertices;
                var t = mesh.triangles;
                Assert.Greater(t.Length, 3 * 4 * TriGrabCardsView.ArcSteps);
                for (int i = 0; i < t.Length; i += 3)
                {
                    var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    Assert.Greater(n.y, 0f, "위에서 보인다");
                }
                foreach (var p in v)
                {
                    float d = TG.TriGrabTrack.SpineDistance(new System.Numerics.Vector2(p.x, p.z));
                    Assert.That(d, Is.InRange(TG.TriGrabTrack.FenceOuter - 1e-3f, TG.TriGrabTrack.WallInner + 1e-3f));
                }
                Assert.AreEqual(TG.TriGrabTrack.HalfLength + TG.TriGrabTrack.WallInner, mesh.bounds.max.x, 1e-3f);
                Assert.AreEqual(TG.TriGrabTrack.WallInner, mesh.bounds.max.z, 1e-3f);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [TestCase(90f, 0f)]
        [TestCase(45f, 30f)]
        [TestCase(45f, -120f)]
        public void CoinFace_LiesFlat_TextUpIsScreenUp(float pitch, float yaw)
        {
            var go = new GameObject("trigrab-face-facing");
            try
            {
                var camera = go.AddComponent<Camera>();
                go.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
                var f = TriGrabCardsView.CoinFaceFacing(camera);
                Assert.Less(Vector3.Distance(Vector3.down, f * Vector3.forward), 1e-4f, "윗면에 눕는다");
                var screenUp = Vector3.ProjectOnPlane(go.transform.up, go.transform.forward);
                Assert.Greater(Vector3.Dot(f * Vector3.up, screenUp), 0.5f, "글자 위쪽 = 화면 위");
                if (pitch >= 89f) Assert.Less(Vector3.Distance(go.transform.rotation * Vector3.up, f * Vector3.up), 1e-3f, "바로 위 카메라에선 전과 같다");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
        [Test]
        public void Critter_바로_위_카메라에선_누워서_얼굴이_위_머리는_화면_위()
        {
            var go = new GameObject("trigrab-critter-top");
            try
            {
                var camera = go.AddComponent<Camera>();
                go.transform.rotation = TriGrabCameraFit.TopDown;
                var rot = TriGrabCardsView.CritterRotation(camera);
                Assert.Greater(Vector3.Dot(rot * Vector3.forward, Vector3.up), 0.95f, "얼굴이 카메라(위)를 본다");
                Assert.Greater(Vector3.Dot(rot * Vector3.up, go.transform.up), 0.95f, "머리는 화면 위쪽");
                Assert.Greater((rot * Vector3.up).y, 0f, "누워도 머리는 바닥 위");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [TestCase(45f, 30f)]
        [TestCase(45f, -120f)]
        [TestCase(60f, 0f)]
        public void Critter_FacesCamera_HeadLeansAway(float pitch, float yaw)
        {
            var go = new GameObject("trigrab-critter-pose");
            try
            {
                var camera = go.AddComponent<Camera>();
                go.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
                var rot = TriGrabCardsView.CritterRotation(camera);
                var toCamera = -go.transform.forward;
                Assert.Greater(Vector3.Dot(rot * Vector3.forward, toCamera), 0.95f, "얼굴이 카메라를 본다");
                var groundAway = Vector3.ProjectOnPlane(go.transform.forward, Vector3.up).normalized;
                Assert.Greater(Vector3.Dot(rot * Vector3.up, groundAway), 0.3f, "머리는 카메라 반대쪽으로 젖힌다");
                Assert.Greater((rot * Vector3.up).y, 0f, "누워도 머리는 바닥 위");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
