using System.Collections.Generic;
using LOP.EditorTools;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>넉백 HUD 다듬기 1단계 — 아이콘 스티커 테두리, 칸이 튀는 움직임, 무엇이 바뀌었는지 가려내기.</summary>
    public class KnockbackHudPolishTests
    {
        // 32×32 그림 가운데 8×8 빨간 네모.
        static Color32[] Square(int size, int from, int to)
        {
            var px = new Color32[size * size];
            for (int y = from; y < to; y++)
                for (int x = from; x < to; x++)
                    px[y * size + x] = new Color32(255, 0, 0, 255);
            return px;
        }

        static Color32 At(Color32[] px, int size, int x, int y) => px[y * size + x];

        // 실제 아이콘처럼 그림이 원본의 대부분을 차지하게 — 크게 키우면 가장자리가 흐려져 테두리를 잴 수 없다.
        const int Src = 64, Out = 64, Outline = 4, Shadow = 4;
        static Color32[] Baked() => KnockbackItemIconBaker.Sticker(Square(Src, 14, 50), Src, Src, Out, Outline, Shadow);
        static bool IsWhite(Color32 c) => c.a > 200 && c.r > 230 && c.g > 230 && c.b > 230;
        static bool IsRed(Color32 c) => c.a > 200 && c.r > 200 && c.g < 80;

        [Test]
        public void 스티커는_그림을_키워_칸을_채우고_흰_테두리를_두른다()
        {
            var result = Baked();
            Assert.AreEqual(Out * Out, result.Length);
            int row = Out / 2;
            int left = -1, right = -1, firstOpaque = -1;
            for (int x = 0; x < Out; x++)
            {
                var c = At(result, Out, x, row);
                if (firstOpaque < 0 && c.a > 200) firstOpaque = x;
                if (IsRed(c)) { if (left < 0) left = x; right = x; }
            }
            Assert.Greater(right - left + 1, Out * 0.7f, "원본은 36/64 — 여백을 잘라 칸의 70% 넘게 채운다");
            Assert.IsTrue(IsWhite(At(result, Out, firstOpaque, row)), "바깥에서 처음 만나는 것은 흰 테두리");
            Assert.Less(firstOpaque, left, "테두리는 그림 바깥에 있다");
            Assert.Less(At(result, Out, 0, Out - 1).a, 10, "모서리는 투명");
        }

        [Test]
        public void 스티커_그림자는_아래로만_어둡게_비친다()
        {
            var result = Baked();
            int cx = Out / 2;
            // 텍스처 y는 아래에서 위로. 아래 끝에서 올라오면 그림자(어두움)를 먼저 만나고,
            Color32 fromBottom = default;
            for (int y = 0; y < Out; y++) { var c = At(result, Out, cx, y); if (c.a > 100) { fromBottom = c; break; } }
            Assert.Less(fromBottom.r, 90, "아래쪽 바깥은 어두운 그림자");
            // 위 끝에서 내려오면 그림자 없이 곧바로 흰 테두리.
            Color32 fromTop = default;
            for (int y = Out - 1; y >= 0; y--) { var c = At(result, Out, cx, y); if (c.a > 100) { fromTop = c; break; } }
            Assert.IsTrue(IsWhite(fromTop), "위로는 그림자가 비치지 않는다");
        }

        [Test]
        public void 빈_그림은_빈_채로_둔다()
        {
            var result = KnockbackItemIconBaker.Sticker(new Color32[16 * 16], 16, 16, 32, 2, 2);
            foreach (var c in result) Assert.AreEqual(0, c.a);
        }

        [TestCase(0f, 0.45f)]
        [TestCase(0.11f, 1.3f)]
        [TestCase(0.21f, 0.93f)]
        [TestCase(0.34f, 1f)]
        [TestCase(5f, 1f)]
        public void 새_아이템은_작게_나타나_크게_튀었다_자리잡는다(float t, float scale)
        {
            Assert.AreEqual(scale, KnockbackHudMotion.PickupScale(t), 1e-3f);
        }

        [Test]
        public void 새_아이템은_기울었다가_바로_선다()
        {
            Assert.AreEqual(-14f, KnockbackHudMotion.PickupRotation(0f), 1e-3f);
            Assert.AreEqual(7f, KnockbackHudMotion.PickupRotation(0.11f), 1e-3f);
            Assert.AreEqual(0f, KnockbackHudMotion.PickupRotation(0.34f), 1e-3f);
            Assert.IsTrue(KnockbackHudMotion.PickupDone(0.34f));
            Assert.IsFalse(KnockbackHudMotion.PickupDone(0.2f));
        }

        [TestCase(0f, 1f)]
        [TestCase(0.5f, 1.14f)]
        [TestCase(1f, 1f)]
        [TestCase(2f, 1f)]
        public void 톡_튀기는_한_번_올라갔다_돌아온다(float progress, float scale)
        {
            Assert.AreEqual(scale, KnockbackHudMotion.Pop(progress, 1.14f), 1e-3f);
        }

        static KnockbackItemSlot S(KnockbackItemKind k, int level, int max = 3) => new KnockbackItemSlot(k, level, max);

        [Test]
        public void 처음_본_아이템은_새것으로_오른_단계는_레벨업으로()
        {
            var before = new List<KnockbackItemSlot> { S(KnockbackItemKind.Speed, 1), S(KnockbackItemKind.Range, 2) };
            var after = new List<KnockbackItemSlot> { S(KnockbackItemKind.Speed, 2), S(KnockbackItemKind.Range, 2), S(KnockbackItemKind.Ammo, 0, 0) };
            var changes = KnockbackHudMotion.Changes(before, after);
            Assert.AreEqual(KnockbackHudMotion.SlotChange.LevelUp, changes[0], "속도 1→2");
            Assert.AreEqual(KnockbackHudMotion.SlotChange.None, changes[1], "사거리 그대로");
            Assert.AreEqual(KnockbackHudMotion.SlotChange.New, changes[2], "탄 새로");
        }

        [Test]
        public void 판_첫_화면_그리기에선_튀지_않는다()
        {
            var after = new List<KnockbackItemSlot> { S(KnockbackItemKind.Speed, 2) };
            Assert.AreEqual(KnockbackHudMotion.SlotChange.None, KnockbackHudMotion.Changes(null, after)[0],
                "다시 들어오거나 되감아 처음 그릴 때는 '주웠다'가 아니다");
        }

        [Test]
        public void 내_몸이_생기기_전의_빈_칸은_기준이_아니다_다시_들어오면_가진_칸이_튀지_않는다()
        {
            var tracker = new KnockbackHudMotion.SlotTracker();
            var empty = new List<KnockbackItemSlot>();
            var owned = new List<KnockbackItemSlot> { S(KnockbackItemKind.Speed, 2), S(KnockbackItemKind.Range, 1) };
            tracker.Observe(false, empty);                       // HUD가 먼저 떴고 내 몸은 아직
            tracker.Observe(true, owned);                        // 스냅샷으로 몸이 생기며 이미 가진 아이템이 같이 온다
            var changes = tracker.Changes(owned);
            Assert.AreEqual(KnockbackHudMotion.SlotChange.None, changes[0]);
            Assert.AreEqual(KnockbackHudMotion.SlotChange.None, changes[1]);
        }

        [Test]
        public void 몸이_생긴_뒤_처음_주운_것은_튄다()
        {
            var tracker = new KnockbackHudMotion.SlotTracker();
            var empty = new List<KnockbackItemSlot>();
            tracker.Observe(true, empty);
            var after = new List<KnockbackItemSlot> { S(KnockbackItemKind.Speed, 1) };
            Assert.AreEqual(KnockbackHudMotion.SlotChange.New, tracker.Changes(after)[0]);
            Assert.AreEqual(KnockbackHudMotion.SlotChange.None, tracker.Changes(after)[0], "같은 칸을 다시 받으면 또 튀지 않는다");
        }

        [Test]
        public void 필살기_팝은_게이지가_막_찬_순간만_기절이_풀릴_땐_아니다()
        {
            var edge = new KnockbackHudMotion.RisingEdge();
            Assert.IsFalse(edge.Next(true), "처음 본 값이 이미 가득이면(다시 들어옴) 튀지 않는다");
            var fresh = new KnockbackHudMotion.RisingEdge();
            Assert.IsFalse(fresh.Next(false));
            Assert.IsTrue(fresh.Next(true), "비었다가 찼다");
            Assert.IsFalse(fresh.Next(true), "가득 찬 채로는 다시 안 튄다");
        }

        [Test]
        public void 산탄_아이콘은_가운데_한_발이_위로_양옆이_같은_각도로_벌어진다()
        {
            var shots = KnockbackShotView.SpreadIconShots(34f, 1.55f, 1.9f);
            Assert.AreEqual(3, shots.Length);
            Assert.AreEqual(0f, shots[1].head.x, 1e-4f, "가운데는 곧장 위");
            Assert.AreEqual(1.55f, shots[1].head.y, 1e-4f);
            Assert.AreEqual(-shots[0].head.x, shots[2].head.x, 1e-4f, "양옆은 거울처럼");
            Assert.Less(shots[0].head.x, 0f, "첫 발은 왼쪽");
            float angle = Vector2.Angle(shots[0].head, shots[1].head);
            Assert.AreEqual(34f, angle, 1e-3f);
            foreach (var (head, tail) in shots)
            {
                Assert.AreEqual(1.55f, head.magnitude, 1e-4f, "머리는 원점에서 같은 거리");
                Assert.AreEqual(1.9f, (head - tail).magnitude, 1e-4f);
                Assert.Less(tail.magnitude, 0.4f, "꼬리는 원점 근처로 모인다");
            }
        }
    }
}
