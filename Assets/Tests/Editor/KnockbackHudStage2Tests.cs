using System.Linq;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>넉백 HUD 2단계 + 머리 위 표시 단순화의 순수 식.</summary>
    public class KnockbackHudStage2Tests
    {
        // ── 위험도 색: 0~49 흰색, 50 노랑, 100 주황, 150 빨강 (계단) ──

        [Test]
        public void 위험도_색은_50_100_150에서_계단으로_바뀐다()
        {
            Assert.AreEqual(Color.white, KnockbackDamageLabel.ColorFor(0));
            Assert.AreEqual(Color.white, KnockbackDamageLabel.ColorFor(49));
            Assert.AreEqual(KnockbackDamageLabel.YellowColor, KnockbackDamageLabel.ColorFor(50));
            Assert.AreEqual(KnockbackDamageLabel.YellowColor, KnockbackDamageLabel.ColorFor(99));
            Assert.AreEqual(KnockbackDamageLabel.OrangeColor, KnockbackDamageLabel.ColorFor(100));
            Assert.AreEqual(KnockbackDamageLabel.OrangeColor, KnockbackDamageLabel.ColorFor(149));
            Assert.AreEqual(KnockbackDamageLabel.RedColor, KnockbackDamageLabel.ColorFor(150));
            Assert.AreEqual(KnockbackDamageLabel.RedColor, KnockbackDamageLabel.ColorFor(400));
        }

        [Test]
        public void 위험도_색은_시안의_색이다()
        {
            Assert.AreEqual(KnockbackTheme.Hex(0xFFD23F), KnockbackDamageLabel.YellowColor);
            Assert.AreEqual(KnockbackTheme.Hex(0xFF8A1F), KnockbackDamageLabel.OrangeColor);
            Assert.AreEqual(KnockbackTheme.Hex(0xFF3B30), KnockbackDamageLabel.RedColor);
        }

        [Test]
        public void 위험도_150부터_뜨거운_구간()
        {
            Assert.IsFalse(KnockbackDamageLabel.IsHot(149));
            Assert.IsTrue(KnockbackDamageLabel.IsHot(150));
            Assert.IsTrue(KnockbackDamageLabel.IsHot(999));
        }

        [Test]
        public void 뜨거운_구간의_빨간_빛은_천천히_오르내리고_꺼지지_않는다()
        {
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i <= 240; i++)
            {
                float a = KnockbackDamageLabel.HotGlowAlpha(i * 0.01f);
                min = Mathf.Min(min, a);
                max = Mathf.Max(max, a);
            }
            Assert.Greater(min, 0.2f, "숫자 뒤 빛은 꺼지지 않는다(깜박임이 아니다)");
            Assert.LessOrEqual(max, 1f);
            Assert.Greater(max - min, 0.3f, "눈에 보이게 오르내린다");
            Assert.AreEqual(KnockbackDamageLabel.HotGlowAlpha(0f), KnockbackDamageLabel.HotGlowAlpha(KnockbackDamageLabel.HotPulseSeconds), 1e-4f, "한 주기");
            Assert.GreaterOrEqual(KnockbackDamageLabel.HotPulseSeconds, 1f, "천천히 — 1초 이상");
        }

        [Test]
        public void 몸_가장자리_빛은_150에서_가득()
        {
            Assert.AreEqual(0f, KnockbackDamageLabel.BodyTintAmount(0), 0f);
            Assert.AreEqual(0.5f, KnockbackDamageLabel.BodyTintAmount(75), 1e-4f);
            Assert.AreEqual(1f, KnockbackDamageLabel.BodyTintAmount(150), 0f);
            Assert.AreEqual(1f, KnockbackDamageLabel.BodyTintAmount(500), 0f);
        }

        // ── 머리 위: 이름 ──

        [Test]
        public void 내_머리_위에도_이름을_띄운다_브롤스타즈_브롤할라처럼()
        {
            Assert.AreEqual("플레이어", KnockbackHeadDisplay.NameFor("플레이어"));
        }

        [Test]
        public void 내_이름은_초록색_개인전도_팀전도()
        {
            Assert.AreEqual(KnockbackHeadDisplay.SelfColor, KnockbackHeadDisplay.NameColor(0, 0, 0, isMe: true));
            Assert.AreEqual(KnockbackHeadDisplay.SelfColor, KnockbackHeadDisplay.NameColor(2, 1, 1, isMe: true), "우리 팀 하늘색보다 내가 먼저");
            Assert.AreEqual(KnockbackTheme.Hex(0x6BE36B), KnockbackHeadDisplay.SelfColor);
        }

        [Test]
        public void 이름이_8자를_넘으면_줄임표로_자른다()
        {
            Assert.AreEqual("가나다라마바사아", KnockbackHeadDisplay.NameFor("가나다라마바사아"));
            Assert.AreEqual("가나다라마바사아..", KnockbackHeadDisplay.NameFor("가나다라마바사아자"));
        }

        [Test]
        public void 이름의_꺾쇠는_빼서_서식으로_읽히지_않게()
        {
            Assert.AreEqual("b봇", KnockbackHeadDisplay.NameFor("<b>봇"));
        }

        [Test]
        public void 이름_색은_개인전_흰색_팀전_우리팀_하늘색_상대_흰색()
        {
            Assert.AreEqual(Color.white, KnockbackHeadDisplay.NameColor(teamCount: 0, myTeam: 0, bodyTeam: 0, isMe: false));
            Assert.AreEqual(KnockbackHeadDisplay.AllyColor, KnockbackHeadDisplay.NameColor(2, 1, 1, isMe: false));
            Assert.AreEqual(Color.white, KnockbackHeadDisplay.NameColor(2, 1, 2, isMe: false));
            Assert.AreEqual(Color.white, KnockbackHeadDisplay.NameColor(2, 0, 1, isMe: false), "내 팀을 모르면 흰색");
            Assert.AreEqual(KnockbackTheme.Hex(0x4AA8FF), KnockbackHeadDisplay.AllyColor);
        }

        // ── 머리 위: 배지 (폭탄 > 필살기 준비 > 든 스킬, 많아야 2개) ──

        [Test]
        public void 배지는_폭탄_필살기_든_스킬_순서()
        {
            CollectionAssert.IsEmpty(KnockbackHeadDisplay.Badges(KnockbackSkill.None, false));
            CollectionAssert.AreEqual(new[] { KnockbackHeadBadge.Bomb }, KnockbackHeadDisplay.Badges(KnockbackSkill.Bomb, false));
            CollectionAssert.AreEqual(new[] { KnockbackHeadBadge.Bomb, KnockbackHeadBadge.Super }, KnockbackHeadDisplay.Badges(KnockbackSkill.Bomb, true));
            CollectionAssert.AreEqual(new[] { KnockbackHeadBadge.Super, KnockbackHeadBadge.Spread }, KnockbackHeadDisplay.Badges(KnockbackSkill.Spread, true));
            CollectionAssert.AreEqual(new[] { KnockbackHeadBadge.Shield }, KnockbackHeadDisplay.Badges(KnockbackSkill.Shield, false));
        }

        [Test]
        public void 몸에서_배지를_읽는다()
        {
            var entity = new GameFramework.World.Entity("e");
            entity.Add(new KnockbackLoadout { SuperGauge = KnockbackLoadout.MaxSuperGauge });
            entity.Add(new KnockbackGun(3) { Skill = KnockbackSkill.Shield });
            CollectionAssert.AreEqual(new[] { KnockbackHeadBadge.Super, KnockbackHeadBadge.Shield }, KnockbackHeadDisplay.BadgesOf(entity));
            entity.Get<KnockbackLoadout>().SuperGauge = KnockbackLoadout.MaxSuperGauge - 1;
            CollectionAssert.AreEqual(new[] { KnockbackHeadBadge.Shield }, KnockbackHeadDisplay.BadgesOf(entity), "게이지가 덜 차면 별이 없다");
            CollectionAssert.IsEmpty(KnockbackHeadDisplay.BadgesOf(null));
            Assert.LessOrEqual(KnockbackHeadDisplay.MaxBadges, 2);
        }

        // ── 위쪽 중계판: 원 상태 + 남은 시간 막대 ──

        const float Interval = 0.02f;
        static readonly ZoneStage[] Stages =
        {
            new ZoneStage(1, 400, 700, 960, Vector2.zero, 17f, Vector2.zero, 11f, 0f),
            new ZoneStage(2, 960, 1260, 1520, Vector2.zero, 11f, Vector2.zero, 0f, 0f),
        };

        static KnockbackZoneStatus Status(long tick, ZoneStage[] stages = null)
            => KnockbackHudViewModel.ZoneStatusFor(stages ?? Stages, tick, Interval, gameplayStartTick: 0, firstRevealTick: 400,
                                                   lastStageIndex: 2, hazardEdge: true);

        [Test]
        public void 첫_공개_전_막대는_남은_시간만큼()
        {
            var s = Status(0, new ZoneStage[0]);
            Assert.AreEqual(KnockbackZoneTone.Calm, s.Tone);
            Assert.AreEqual(1f, s.Remaining01, 1e-4f);
            Assert.AreEqual(0.5f, Status(200, new ZoneStage[0]).Remaining01, 1e-4f);
            StringAssert.Contains("8초", s.Text);
        }

        [Test]
        public void 공개_뒤_축소_전은_차분_축소_중은_주황()
        {
            var waiting = Status(550);
            Assert.AreEqual(KnockbackZoneTone.Calm, waiting.Tone);
            Assert.AreEqual(0.5f, waiting.Remaining01, 1e-4f);

            var shrinking = Status(830);
            Assert.AreEqual(KnockbackZoneTone.Shrinking, shrinking.Tone);
            Assert.AreEqual(0.5f, shrinking.Remaining01, 1e-4f);
        }

        [Test]
        public void 마지막_원_축소와_그_뒤는_빨강()
        {
            var last = Status(1390);
            Assert.AreEqual(KnockbackZoneTone.Final, last.Tone);
            Assert.AreEqual(0.5f, last.Remaining01, 1e-4f);
            var sudden = Status(1600);
            Assert.AreEqual(KnockbackZoneTone.Final, sudden.Tone);
            Assert.AreEqual(1f, sudden.Remaining01, 1e-4f, "서든데스는 막대가 가득");
        }

        [Test]
        public void 판_전엔_빈_글자()
        {
            var s = KnockbackHudViewModel.ZoneStatusFor(new ZoneStage[0], 0, Interval, long.MaxValue, long.MaxValue, 2, true);
            Assert.AreEqual("", s.Text);
        }

        [Test]
        public void 원_상태_글자는_기존_문구와_같다()
        {
            foreach (long tick in new long[] { 0, 550, 830, 1100, 1390, 1600 })
                Assert.AreEqual(KnockbackHudViewModel.ZoneTextFor(Stages, tick, Interval, 400, 2, true), Status(tick).Text, $"tick {tick}");
        }

        [Test]
        public void 원_상태_색()
        {
            Assert.AreEqual(Color.white, KnockbackHudViewModel.ZoneToneColor(KnockbackZoneTone.Calm));
            Assert.AreEqual(KnockbackDamageLabel.OrangeColor, KnockbackHudViewModel.ZoneToneColor(KnockbackZoneTone.Shrinking));
            Assert.AreEqual(KnockbackDamageLabel.RedColor, KnockbackHudViewModel.ZoneToneColor(KnockbackZoneTone.Final));
        }

        // ── 왼쪽 위 숫자: 맞으면 흔들림 ──

        [Test]
        public void 위험도가_오를_때만_흔든다()
        {
            Assert.IsTrue(KnockbackHudViewModel.IsHit(12, 24));
            Assert.IsFalse(KnockbackHudViewModel.IsHit(24, 24));
            Assert.IsFalse(KnockbackHudViewModel.IsHit(24, 0), "되살아나 0이 되는 건 맞은 게 아니다");
            Assert.IsFalse(KnockbackHudViewModel.IsHit(-1, 12), "몸이 처음 생길 때는 흔들지 않는다");
            Assert.IsFalse(KnockbackHudViewModel.IsHit(30, 31), "위험 지대에서 0.1초마다 +1 오르는 건 맞은 게 아니다 — 흔들면 서든데스 내내 떤다");
            Assert.IsFalse(KnockbackHudViewModel.IsHit(30, 32), "틱 따라잡기로 한 프레임에 +2가 와도 마찬가지");
        }

        [Test]
        public void 흔들림은_처음과_끝이_제자리이고_중간에_커진다()
        {
            var start = KnockbackHudMotion.ShakePose(0f);
            Assert.AreEqual(0f, start.x, 1e-4f);
            Assert.AreEqual(1f, start.scale, 1e-4f);
            var peak = KnockbackHudMotion.ShakePose(KnockbackHudMotion.ShakeSeconds * 0.15f);
            Assert.AreEqual(1.18f, peak.scale, 1e-3f);
            Assert.AreEqual(-9f, peak.x, 1e-3f);
            Assert.AreEqual(-6f, peak.rotation, 1e-3f);
            var end = KnockbackHudMotion.ShakePose(KnockbackHudMotion.ShakeSeconds + 1f);
            Assert.AreEqual(0f, end.x, 1e-4f);
            Assert.AreEqual(0f, end.rotation, 1e-4f);
            Assert.AreEqual(1f, end.scale, 1e-4f);
            Assert.AreEqual(0.42f, KnockbackHudMotion.ShakeSeconds, 1e-4f);
        }

        // ── 발사 버튼 위 탄 칸 ──

        [Test]
        public void 탄_칸은_찬_칸_가득_다음_칸_충전만큼_나머지_빈칸()
        {
            Assert.AreEqual(1f, KnockbackPadViewModel.PipFill(0, ammo: 2, reload01: 0.4f));
            Assert.AreEqual(1f, KnockbackPadViewModel.PipFill(1, 2, 0.4f));
            Assert.AreEqual(0.4f, KnockbackPadViewModel.PipFill(2, 2, 0.4f), 1e-4f);
            Assert.AreEqual(0f, KnockbackPadViewModel.PipFill(3, 2, 0.4f));
        }

        // ── 중계판 남은 사람 ──

        [Test]
        public void 남은_사람은_개인전_숫자_하나_팀전_우리팀_하늘색_대_상대()
        {
            Assert.AreEqual("5", KnockbackHudViewModel.AliveNumberText(myTeam: 0, alive: 5, mine: 0, theirs: 0));
            Assert.AreEqual("<color=#4AA8FF>3</color> : 2", KnockbackHudViewModel.AliveNumberText(myTeam: 1, alive: 5, mine: 3, theirs: 2));
            Assert.AreEqual("", KnockbackHudViewModel.AliveNumberText(0, alive: -1, mine: 0, theirs: 0), "사람 수를 모르면 빈 글자");
        }

        // ── 내 발밑 고리 ──

        [Test]
        public void 발밑_고리는_내_이름과_같은_초록이다_브롤스타즈처럼()
        {
            Assert.AreEqual(KnockbackHeadDisplay.SelfColor, KnockbackSelfRingView.RingColor);
            Color.RGBToHSV(KnockbackSelfRingView.RingColor, out float h, out _, out _);
            Assert.That(h * 360f, Is.InRange(100f, 140f), "초록 — 위험도 50 노랑(0xFFD23F)과 갈라져야 한다");
        }

        [Test]
        public void 발밑_고리는_어두운_테두리로_감싸_무지개_바닥_초록에도_묻히지_않는다()
        {
            Assert.Less(KnockbackSelfRingView.EdgeInnerRadius, KnockbackSelfRingView.InnerRadius);
            Assert.Greater(KnockbackSelfRingView.EdgeOuterRadius, KnockbackSelfRingView.OuterRadius);
            Color.RGBToHSV(KnockbackSelfRingView.EdgeColor, out _, out _, out float v);
            Assert.Less(v, 0.3f, "바닥 칸은 밝다(L 0.70 이상) — 테두리는 어두워야 대비가 난다");
        }

        [Test]
        public void 발밑_고리는_안쪽과_바깥쪽_반지름에_꼭짓점이_있다()
        {
            var mesh = KnockbackSelfRingView.Annulus(0.66f, 0.84f, 24);
            Assert.AreEqual(48, mesh.vertexCount);
            Assert.AreEqual(24 * 6, mesh.triangles.Length);
            Assert.IsTrue(mesh.vertices.All(v => Mathf.Abs(v.y) < 1e-5f), "바닥에 눕혀져 있다");
            Assert.IsTrue(mesh.vertices.Select((v, i) => Mathf.Abs(v.magnitude - (i % 2 == 0 ? 0.66f : 0.84f)) < 1e-4f).All(ok => ok));
            Object.DestroyImmediate(mesh);
            Assert.Less(KnockbackSelfRingView.InnerRadius, 0.7f, "고리가 팀 원판(반지름 0.7) 가장자리에 걸친다 — 원판과 고리 사이에 틈이 없게");
            Assert.Greater(KnockbackSelfRingView.OuterRadius, 0.7f, "그리고 원판 밖으로 나와 보인다");
        }

        [Test]
        public void 이름이_비면_플레이어로_띄운다_공용_이름표와_같게()
        {
            Assert.AreEqual("플레이어", KnockbackHeadDisplay.NameFor(""));
            Assert.AreEqual("플레이어", KnockbackHeadDisplay.NameFor(null));
            Assert.AreEqual("플레이어", KnockbackHeadDisplay.NameFor("<>"), "꺾쇠만 있던 이름도");
        }
    }
}
