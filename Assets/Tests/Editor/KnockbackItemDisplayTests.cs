using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class KnockbackItemDisplayTests
    {
        const float Interval = 0.02f;

        [Test]
        public void 아이템은_종류마다_기능_이름을_가진다()
        {
            Assert.AreEqual("속도", KnockbackItemDisplay.NameOf(KnockbackItemKind.Speed));
            Assert.AreEqual("사거리", KnockbackItemDisplay.NameOf(KnockbackItemKind.Range));
            Assert.AreEqual("탄 +1", KnockbackItemDisplay.NameOf(KnockbackItemKind.Ammo));
            Assert.AreEqual("폭탄", KnockbackItemDisplay.NameOf(KnockbackItemKind.Bomb));
            Assert.AreEqual("산탄", KnockbackItemDisplay.NameOf(KnockbackItemKind.Spread));
            Assert.AreEqual("방패", KnockbackItemDisplay.NameOf(KnockbackItemKind.Shield));
            Assert.AreEqual("", KnockbackItemDisplay.NameOf((KnockbackItemKind)4), "4는 옛 되살아남 자리 — 비어 있다");
        }

        [Test]
        public void 마지막_3초만_깜박인다()
        {
            long expire = 1000;
            Assert.IsTrue(KnockbackItemDisplay.BlinkOn(1000 - 200, expire, Interval), "4초 전 — 항상 켜짐");
            Assert.IsTrue(KnockbackItemDisplay.BlinkOn(1000 - 151, expire, Interval), "3.02초 전 — 항상 켜짐");
            bool anyOff = false, anyOn = false;
            for (int t = 850; t < 1000; t++)
            {
                if (KnockbackItemDisplay.BlinkOn(t, expire, Interval)) anyOn = true; else anyOff = true;
            }
            Assert.IsTrue(anyOn && anyOff, "마지막 3초엔 꺼지는 순간이 있다");
        }

        [Test]
        public void 바닥에_있는_구간은_떨어진_틱부터_사라지는_틱_전까지()
        {
            Assert.IsFalse(KnockbackItemDisplay.IsOnFloor(99, 100, 700));
            Assert.IsTrue(KnockbackItemDisplay.IsOnFloor(100, 100, 700));
            Assert.IsTrue(KnockbackItemDisplay.IsOnFloor(699.9, 100, 700));
            Assert.IsFalse(KnockbackItemDisplay.IsOnFloor(700, 100, 700));
        }

        // 남의 필살기는 남의 몸과 같은 시계(보간 재생, 과거)로 그린다. 내 예측 시계로 그리면 사건이 왕복만큼 늦게 와서
        // 예고(0.3초)를 거의 다 건너뛴다.
        [Test]
        public void 남의_필살기는_보간_시계로_그린다()
        {
            //  내 시계 120틱, 남을 그리는 시계 2.0초(간격 0.02 → 100틱). 사건은 100틱에 들어 115틱에 터진다.
            double mine = KnockbackItemDisplay.SuperRenderTick(true, 120.0, 2.0, 0.02);
            double other = KnockbackItemDisplay.SuperRenderTick(false, 120.0, 2.0, 0.02);
            Assert.AreEqual(120.0, mine, 1e-6);
            Assert.AreEqual(100.0, other, 1e-6);
            Assert.AreEqual(0f, KnockbackItemDisplay.WindupProgress01(other, 100, 115), 1e-4f, "남에겐 예고가 처음부터 보인다");
            Assert.AreEqual(1f, KnockbackItemDisplay.WindupProgress01(mine, 100, 115), 1e-4f, "대조 — 내 시계로는 이미 다 지났다");
            Assert.AreEqual(120.0, KnockbackItemDisplay.SuperRenderTick(false, 120.0, 2.0, 0.0), 1e-6, "간격을 모르면 내 시계");
        }

        [Test]
        public void 드는_진행은_든_틱에서_터지는_틱까지_0에서_1()
        {
            Assert.AreEqual(0f, KnockbackItemDisplay.WindupProgress01(5, 10, 25), 1e-4f);
            Assert.AreEqual(0f, KnockbackItemDisplay.WindupProgress01(10, 10, 25), 1e-4f);
            Assert.AreEqual(0.5f, KnockbackItemDisplay.WindupProgress01(17.5, 10, 25), 1e-4f);
            Assert.AreEqual(1f, KnockbackItemDisplay.WindupProgress01(40, 10, 25), 1e-4f);
        }

        [Test]
        public void 터진_번쩍임은_터진_뒤에만_있고_줄어든다()
        {
            Assert.AreEqual(0f, KnockbackItemDisplay.SlamFlash01(24, 25, Interval), 1e-4f);
            Assert.AreEqual(1f, KnockbackItemDisplay.SlamFlash01(25, 25, Interval), 1e-4f);
            Assert.Greater(KnockbackItemDisplay.SlamFlash01(30, 25, Interval), KnockbackItemDisplay.SlamFlash01(40, 25, Interval));
            Assert.AreEqual(0f, KnockbackItemDisplay.SlamFlash01(25 + 30, 25, Interval), 1e-4f);
        }

        [Test]
        public void 머리_위_표시는_폭탄_필살기_순서()
        {
            Assert.AreEqual("", KnockbackItemDisplay.HeadMarks(KnockbackSkill.None, false));
            Assert.AreEqual("●", KnockbackItemDisplay.HeadMarks(KnockbackSkill.Bomb, false));
            Assert.AreEqual("★", KnockbackItemDisplay.HeadMarks(KnockbackSkill.None, true));
            Assert.AreEqual("●★", KnockbackItemDisplay.HeadMarks(KnockbackSkill.Bomb, true));
        }

        [Test]
        public void 스탯_점은_찬_만큼_채운다()
        {
            Assert.AreEqual("○○○", KnockbackItemDisplay.Pips(0, 3));
            Assert.AreEqual("●●○", KnockbackItemDisplay.Pips(2, 3));
            Assert.AreEqual("●●●", KnockbackItemDisplay.Pips(9, 3), "최대를 넘기지 않는다");
            Assert.AreEqual("●", KnockbackItemDisplay.Pips(1, 1));
        }

        [Test]
        public void 머리_위_글자는_위험도_뒤에_표시가_붙는다()
        {
            Assert.AreEqual("24%", KnockbackDamageLabel.TextFor(24, ""));
            Assert.AreEqual("24% ●★", KnockbackDamageLabel.TextFor(24, "●★"));

            var entity = new GameFramework.World.Entity("e");
            entity.Add(new KnockbackLoadout { SuperGauge = 100 });
            entity.Add(new KnockbackGun(3) { Skill = KnockbackSkill.Bomb });
            Assert.AreEqual("●★", KnockbackDamageLabel.MarksOf(entity));
            entity.Get<KnockbackLoadout>().SuperGauge = 99;
            Assert.AreEqual("●", KnockbackDamageLabel.MarksOf(entity), "게이지가 덜 차면 ★이 없다");
            Assert.AreEqual("", KnockbackDamageLabel.MarksOf(null));
        }
    
        [Test]
        public void HeadIcon_OnlySpreadAndShield()
        {
            Assert.AreEqual(KnockbackItemKind.Spread, KnockbackDamageLabel.HeadIconOf(KnockbackSkill.Spread));
            Assert.AreEqual(KnockbackItemKind.Shield, KnockbackDamageLabel.HeadIconOf(KnockbackSkill.Shield));
            Assert.IsNull(KnockbackDamageLabel.HeadIconOf(KnockbackSkill.Bomb), "폭탄은 ● 글자");
            Assert.IsNull(KnockbackDamageLabel.HeadIconOf(KnockbackSkill.None));
        }

        [Test]
        public void Pull_MovesFromItemToBody_Shrinking_Accelerating()
        {
            var from = new Vector3(0f, 1f, 0f);
            var to = new Vector3(4f, 1f, 0f);
            var start = KnockbackItemDisplay.PullPose(from, to, 0f);
            var mid = KnockbackItemDisplay.PullPose(from, to, 0.5f);
            var end = KnockbackItemDisplay.PullPose(from, to, 1f);
            Assert.AreEqual(from, start.position);
            Assert.AreEqual(1f, start.scale, 1e-5f);
            Assert.Less(Vector3.Distance(end.position, to), 1e-4f);
            Assert.Less(end.scale, 0.2f, "몸에 닿으면 거의 사라진다");
            Assert.Less(mid.position.x, 2f, "처음엔 천천히, 끝에 빨리 — 빨려 드는 느낌");
            Assert.Less(mid.scale, 1f);
        }
}
}
