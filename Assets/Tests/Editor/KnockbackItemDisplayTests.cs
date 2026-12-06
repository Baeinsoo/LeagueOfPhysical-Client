using NUnit.Framework;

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
            Assert.AreEqual("되살아남", KnockbackItemDisplay.NameOf(KnockbackItemKind.OneUp));
            Assert.AreEqual("폭탄", KnockbackItemDisplay.NameOf(KnockbackItemKind.Bomb));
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
        public void 머리_위_표시는_되살아남_폭탄_필살기_순서()
        {
            Assert.AreEqual("", KnockbackItemDisplay.HeadMarks(false, false, false));
            Assert.AreEqual("✚", KnockbackItemDisplay.HeadMarks(true, false, false));
            Assert.AreEqual("●", KnockbackItemDisplay.HeadMarks(false, true, false));
            Assert.AreEqual("★", KnockbackItemDisplay.HeadMarks(false, false, true));
            Assert.AreEqual("✚★", KnockbackItemDisplay.HeadMarks(true, false, true));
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
            Assert.AreEqual("24% ✚★", KnockbackDamageLabel.TextFor(24, "✚★"));

            var entity = new GameFramework.World.Entity("e");
            entity.Add(new KnockbackLoadout { OneUp = true, SuperGauge = 100 });
            entity.Add(new KnockbackGun(3) { HasBomb = true });
            Assert.AreEqual("✚●★", KnockbackDamageLabel.MarksOf(entity));
            entity.Get<KnockbackLoadout>().SuperGauge = 99;
            Assert.AreEqual("✚●", KnockbackDamageLabel.MarksOf(entity), "게이지가 덜 차면 ★이 없다");
            Assert.AreEqual("", KnockbackDamageLabel.MarksOf(null));
        }
    }
}
