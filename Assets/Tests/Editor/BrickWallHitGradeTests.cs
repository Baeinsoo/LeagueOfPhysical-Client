using System.Collections.Generic;
using LOP.TriGrab;
using LOP.TriGrab.Brick;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>벽 허물기 매 타격(시안 v7) — 빠르기 판정·번개 연속·열기·음 높이·빨아들이는 조각·궤적과 번개. 그림·소리만 바뀐다.</summary>
    public class BrickWallHitGradeTests
    {
        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static BrickWallClientState StateWith(int n, int mySeat)
        {
            var state = new BrickWallClientState(new Store());
            var m = new BrickMatch(42, 40);
            for (int i = 0; i < n; i++) m.AddPlayer(i == mySeat ? "me" : "p" + i);
            m.Start(0);
            state.Apply(BrickWallWire.ToWire(m, 1));
            return state;
        }

        private static Camera MyCamera(GameObject go, int seat, int n, float aspect)
        {
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = BrickWallCameraPose.FieldOfView;
            cam.aspect = aspect;
            BrickWallCameraPose.Place(seat, n, 0f, out var pos, out var rot);
            cam.transform.SetPositionAndRotation(pos, rot);
            return cam;
        }

        // ---------------------------------------------------------------- 판정

        [Test]
        public void 판정_경계는_0_5초와_0_8초이고_판_바뀐_첫_벽돌은_0_4초를_봐준다()
        {
            Assert.AreEqual(BrickWallHitGrade.Bolt, BrickWallHitGrade.Grade(0.499f, false));
            Assert.AreEqual(BrickWallHitGrade.Quick, BrickWallHitGrade.Grade(0.5f, false));
            Assert.AreEqual(BrickWallHitGrade.Quick, BrickWallHitGrade.Grade(0.799f, false));
            Assert.AreEqual(BrickWallHitGrade.Good, BrickWallHitGrade.Grade(0.8f, false));
            Assert.AreEqual(BrickWallHitGrade.Good, BrickWallHitGrade.Grade(0.85f, false), "양성 대조: 봐주지 않으면 좋음");
            Assert.AreEqual(BrickWallHitGrade.Bolt, BrickWallHitGrade.Grade(0.85f, true), "판 바뀐 첫 벽돌 0.85초 → 번개");
            Assert.AreEqual(BrickWallHitGrade.Quick, BrickWallHitGrade.Grade(0.9f, true));
            Assert.AreEqual(BrickWallHitGrade.Good, BrickWallHitGrade.Grade(1.2f, true));
            //  틱으로 잰 값(0.02초 × 틱)도 경계가 그대로다.
            Assert.AreEqual(BrickWallHitGrade.Quick, BrickWallHitGrade.Grade(25 * BrickConfig.TickSeconds, false), "틱 25 = 0.5초");
            Assert.AreEqual(BrickWallHitGrade.Bolt, BrickWallHitGrade.Grade(24 * BrickConfig.TickSeconds, false));
            Assert.AreEqual(BrickWallHitGrade.Good, BrickWallHitGrade.Grade(40 * BrickConfig.TickSeconds, false), "틱 40 = 0.8초");
        }

        [Test]
        public void 번개_연속은_번개마다_늘고_빠름_좋음_틀림에_처음으로()
        {
            Assert.AreEqual(1, BrickWallHitGrade.NextZap(0, BrickWallHitGrade.Bolt));
            Assert.AreEqual(5, BrickWallHitGrade.NextZap(4, BrickWallHitGrade.Bolt));
            Assert.AreEqual(0, BrickWallHitGrade.NextZap(4, BrickWallHitGrade.Quick));
            Assert.AreEqual(0, BrickWallHitGrade.NextZap(4, BrickWallHitGrade.Good));
            Assert.AreEqual(0, BrickWallHitGrade.NextZap(4, BrickWallHitGrade.None), "틀림");
        }

        [Test]
        public void 번개_연속_알림은_3_5_그리고_5마다만()
        {
            var said = new List<int>();
            for (int z = 0; z <= 31; z++) if (BrickWallHitGrade.AnnounceZap(z)) said.Add(z);
            CollectionAssert.AreEqual(new[] { 3, 5, 10, 15, 20, 25, 30 }, said);
            Assert.AreEqual("번개 연속 x5!", string.Format(BrickWallHitGrade.ZapAnnounceFormat, 5));
        }

        [Test]
        public void 열기는_빠를수록_더_오르고_상한_1_2_초당_0_22_식고_틀리면_30퍼센트만_남는다()
        {
            Assert.AreEqual(0.06f, BrickWallHitGrade.Heat(0f, BrickWallHitGrade.Good), 1e-5f);
            Assert.AreEqual(0.14f, BrickWallHitGrade.Heat(0f, BrickWallHitGrade.Quick), 1e-5f);
            Assert.AreEqual(0.28f, BrickWallHitGrade.Heat(0f, BrickWallHitGrade.Bolt), 1e-5f);
            Assert.AreEqual(1.2f, BrickWallHitGrade.Heat(1.1f, BrickWallHitGrade.Bolt), 1e-5f, "상한");
            float h = 0f;
            for (int i = 0; i < 20; i++) h = BrickWallHitGrade.Heat(h, BrickWallHitGrade.Bolt);
            Assert.AreEqual(1.2f, h, 1e-5f, "아무리 쳐도 1.2");
            Assert.AreEqual(0.78f, BrickWallHitGrade.Cool(1f, 1f), 1e-5f);
            Assert.AreEqual(0f, BrickWallHitGrade.Cool(0.1f, 1f), "0 아래로 안 간다");
            Assert.AreEqual(0.3f, BrickWallHitGrade.HeatAfterMiss(1f), 1e-5f);

            var orange = BrickWallHitGrade.HeatColor(1f, 0, true);
            var blue = BrickWallHitGrade.HeatColor(1f, BrickWallHitGrade.BlueZap, true);
            Assert.Greater(orange.r, orange.b, "주황");
            Assert.Greater(blue.b, blue.r, "번개 연속 3 이상 푸른빛");
            Assert.AreEqual(0.7f, orange.r, 1e-4f, "빛 세기 0.7(1.2여도 1로 자른다)");
            Assert.Less(BrickWallHitGrade.HeatColor(1f, 0, false).r, orange.r, "남의 망치는 약하게");
            Assert.AreEqual(0f, BrickWallHitGrade.HeatColor(0f, 0, true).r);
        }

        [Test]
        public void 타격음_높이는_콤보_0에서_1이고_12에서_반음_여섯_넘게_안_오른다()
        {
            Assert.AreEqual(1f, BrickWallHitGrade.PitchRatio(0), 1e-6f);
            float prev = 1f;
            for (int c = 1; c <= 12; c++)
            {
                float r = BrickWallHitGrade.PitchRatio(c);
                Assert.Greater(r, prev, "콤보 " + c);
                prev = r;
            }
            Assert.AreEqual(Mathf.Pow(2f, 0.5f), BrickWallHitGrade.PitchRatio(12), 1e-5f);
            Assert.AreEqual(Mathf.Pow(2f, 0.5f), BrickWallHitGrade.PitchRatio(40), 1e-5f, "더 안 오른다");
            Assert.AreEqual(1f, BrickWallHitGrade.PitchRatio(-3), 1e-6f);
        }

        [Test]
        public void 판정은_바닥에_온_틱부터_재고_틀리면_기절이_풀린_틱부터()
        {
            var t = new BrickGradeTracker();
            //  판은 틱 100에 열린다. 0.2초(10틱) 만에 첫 벽돌 → 번개.
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 0, 0, 110, -1, 100));
            Assert.AreEqual(1, t.ZapOf("me"));
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 0, 1, 120, -1, 100));
            Assert.AreEqual(2, t.ZapOf("me"));
            Assert.AreEqual(BrickWallHitGrade.Quick, t.OnSwing("me", true, true, false, 0, 2, 150, -1, 100), "0.6초");
            Assert.AreEqual(0, t.ZapOf("me"), "빠름에 번개 연속 처음으로");
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 0, 3, 160, -1, 100));
            Assert.AreEqual(BrickWallHitGrade.Good, t.OnSwing("me", true, true, false, 0, 4, 210, -1, 100), "1초");
            Assert.AreEqual(0, t.ZapOf("me"), "좋음에 처음으로");
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 0, 5, 215, -1, 100));
            float heat = t.HeatOf("me");
            Assert.Greater(heat, 0f);
            Assert.AreEqual(BrickWallHitGrade.None, t.OnSwing("me", false, false, false, 0, 6, 220, 250, 100), "틀림");
            Assert.AreEqual(0, t.ZapOf("me"), "틀림에 처음으로");
            Assert.AreEqual(heat * 0.3f, t.HeatOf("me"), 1e-5f);
            //  기절이 풀린 250에서 0.2초 → 번개(틀린 220부터 쟀다면 0.8초 = 좋음).
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 0, 6, 260, 250, 100));
            //  판 배치가 바뀐 첫 벽돌: 0.85초(42.5 → 43틱 = 0.86초)도 번개, 같은 판이면 좋음.
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 1, 7, 303, -1, 100));
            Assert.AreEqual(BrickWallHitGrade.Good, t.OnSwing("me", true, true, false, 1, 8, 346, -1, 100), "양성 대조: 같은 판");
            Assert.AreEqual(BrickWallHitGrade.Good, t.OnSwing("p1", true, true, false, 0, 0, 160, -1, 100), "남은 따로 — 판 연 뒤 1.2초");
            t.Cool(10f);
            Assert.AreEqual(0f, t.HeatOf("me"), "식는다");
        }

        [Test]
        public void 판_바뀐_첫_벽돌을_틀린_뒤_다시_맞혀도_유예가_남는다()
        {
            var t = new BrickGradeTracker();
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 0, 0, 110, -1, 100));
            //  판이 바뀐 첫 벽돌(배치 1, 순번 1)을 틀렸다 — 기절은 170에 풀린다.
            Assert.AreEqual(BrickWallHitGrade.None, t.OnSwing("me", false, false, false, 1, 1, 140, 170, 100));
            //  풀린 뒤 0.86초 — 유예(0.4초)가 남아 있으면 번개.
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 1, 1, 213, 170, 100));
            //  양성 대조: 같은 판의 다음 벽돌은 유예 없음(0.86초 → 좋음).
            Assert.AreEqual(BrickWallHitGrade.Good, t.OnSwing("me", true, true, false, 1, 2, 256, 170, 100));
        }

        [Test]
        public void 깨지_않은_맞힘은_번개_연속과_열기를_건드리지_않는다()
        {
            var t = new BrickGradeTracker();
            t.OnSwing("me", true, true, false, 0, 0, 110, -1, 100);
            float heat = t.HeatOf("me");
            Assert.AreEqual(BrickWallHitGrade.None, t.OnSwing("me", true, false, false, 0, 1, 115, -1, 100));
            Assert.AreEqual(1, t.ZapOf("me"));
            Assert.AreEqual(heat, t.HeatOf("me"), 1e-6f);
            //  바닥에 온 틱도 그대로(110) — 0.2초 뒤 맞히면 번개.
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 0, 1, 120, -1, 100));
        }

        [Test]
        public void 예측이_되감기면_그_맞힘의_번개_연속_열기_바닥_틱이_되돌아간다()
        {
            var t = new BrickGradeTracker();
            t.OnSwing("me", true, true, false, 0, 0, 110, -1, 100);
            float heat1 = t.HeatOf("me");
            t.OnSwing("me", true, true, false, 0, 1, 120, -1, 100);
            Assert.AreEqual(2, t.ZapOf("me"));
            t.Rewind("me", 1);   //  서버가 둘째 쓸기를 받지 않았다 — 맨 아래가 순번 1로 돌아감
            Assert.AreEqual(1, t.ZapOf("me"), "번개 연속 되돌림");
            Assert.AreEqual(heat1, t.HeatOf("me"), 1e-5f, "열기 되돌림");
            //  바닥에 온 틱은 110 — 150에 맞히면 0.8초 = 좋음(유령 120 기준이면 0.6초 = 빠름).
            Assert.AreEqual(BrickWallHitGrade.Good, t.OnSwing("me", true, true, false, 0, 1, 150, -1, 100));
            t.Rewind("me", 2);
            Assert.AreEqual(0, t.ZapOf("me"), "되감기지 않았으면 그대로");
        }

        /// <summary>번개 다섯(Zap 5) 뒤 틱 200에 예측 틀림 — 기절 끝 230.</summary>
        private static BrickGradeTracker FiveBoltsThenMiss(out float heatBefore)
        {
            var t = new BrickGradeTracker();
            for (int i = 0; i < 5; i++) t.OnSwing("me", true, true, false, 0, i, 110 + i * 10, -1, 100);
            Assert.AreEqual(5, t.ZapOf("me"));
            heatBefore = t.HeatOf("me");
            t.OnSwing("me", false, false, false, 0, 5, 200, 230, 100);
            Assert.AreEqual(0, t.ZapOf("me"));
            Assert.AreEqual(heatBefore * 0.3f, t.HeatOf("me"), 1e-5f);
            return t;
        }

        [Test]
        public void 서버가_받지_않은_예측_틀림은_번개_연속과_열기와_바닥_틱이_돌아온다()
        {
            var t = FiveBoltsThenMiss(out float heat);
            t.RewindMiss("me", 199, 0);
            Assert.AreEqual(0, t.ZapOf("me"), "서버가 아직 그 틱을 안 봤으면 기다린다");
            t.RewindMiss("me", 205, 0);   //  서버는 205까지 봤는데 기절이 없다 — 틀림을 받지 않았다
            Assert.AreEqual(5, t.ZapOf("me"), "번개 연속 되돌림");
            Assert.AreEqual(heat, t.HeatOf("me"), 1e-5f, "열기 되돌림");
            Assert.AreEqual(150, t.Of("me").ReadyTick, "바닥 틱은 마지막으로 깬 150");
            //  150에서 0.2초 뒤 → 번개(기절 끝 230 기준이면 좋음).
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 0, 5, 160, -1, 100));
            Assert.AreEqual(6, t.ZapOf("me"));
        }

        [Test]
        public void 거절된_틀림_뒤에_맞힘이_쌓였어도_번개_연속은_틀림_전_값_위에_이어진다()
        {
            var t = FiveBoltsThenMiss(out float heat);
            Assert.AreEqual(BrickWallHitGrade.Bolt, t.OnSwing("me", true, true, false, 0, 5, 240, -1, 100));
            Assert.AreEqual(1, t.ZapOf("me"), "틀림 뒤 맞힘 하나");
            t.RewindMiss("me", 245, 0);   //  서버는 틀림을 받지 않았다
            Assert.AreEqual(6, t.ZapOf("me"), "틀림 전 5 위에 맞힘 1");
            Assert.Greater(t.HeatOf("me"), heat * 0.3f + 0.01f, "열기도 틀림 손실이 돌아왔다");
            t.Rewind("me", 5);   //  그 맞힘도 되감기면 틀림 전 값으로
            Assert.AreEqual(5, t.ZapOf("me"));
            Assert.AreEqual(heat, t.HeatOf("me"), 1e-4f);
        }

        [Test]
        public void 틀림이_둘이면_앞_틀림은_거절_뒤_틀림은_수락으로_따로_가린다()
        {
            var t = FiveBoltsThenMiss(out float heat);
            t.OnSwing("me", false, false, false, 0, 5, 240, 270, 100);   //  둘째 틀림
            Assert.AreEqual(2, t.Of("me").History.FindAll(u => u.Miss).Count);
            int before = t.Of("me").History.Count - 2;
            t.RewindMiss("me", 250, 270);   //  서버 기절 끝은 둘째 것 — 첫째는 받지 않았다
            Assert.AreEqual(0, t.ZapOf("me"), "둘째 틀림은 받았다");
            Assert.AreEqual(heat * 0.3f, t.HeatOf("me"), 1e-4f, "첫째가 없었던 것처럼 둘째 틀림 하나만큼");
            Assert.AreEqual(270, t.Of("me").ReadyTick);
            Assert.AreEqual(0, t.Of("me").History.FindAll(u => u.Miss).Count, "둘 다 가려졌다");
            Assert.AreEqual(before, t.Of("me").History.Count, "맞힘 기록은 그대로");
        }

        [Test]
        public void 앞_틀림만_가려졌으면_뒤_틀림은_기다린다()
        {
            var t = FiveBoltsThenMiss(out _);
            t.OnSwing("me", false, false, false, 0, 5, 240, 270, 100);
            t.RewindMiss("me", 205, 230);   //  첫째만 지나갔고 받았다
            var misses = t.Of("me").History.FindAll(u => u.Miss);
            Assert.AreEqual(1, misses.Count, "둘째는 아직 모른다");
            Assert.AreEqual(270, misses[0].StunUntilTick);
        }

        [Test]
        public void 서버가_받은_예측_틀림은_그대로_두고_기록만_지운다()
        {
            var t = FiveBoltsThenMiss(out float heat);
            t.RewindMiss("me", 205, 230);
            Assert.AreEqual(0, t.ZapOf("me"));
            Assert.AreEqual(heat * 0.3f, t.HeatOf("me"), 1e-5f);
            Assert.AreEqual(230, t.Of("me").ReadyTick);
            t.RewindMiss("me", 300, 0);
            Assert.AreEqual(0, t.ZapOf("me"), "기록이 지워져 나중 값에 되돌리지 않는다");
        }

        [Test]
        public void 탑_그림은_서버가_받지_않은_내_예측_틀림을_되돌린다()
        {
            var state = StateWith(2, 0);
            var view = new BrickWallTowersView(state);
            try
            {
                view.Start();
                view.Refresh(0f, 0f);
                var me = state.Me;
                for (int i = 0; i < 3; i++)
                {
                    BrickMatch.ApplySwipe(me, me.Current.Answer, 10 + i * 10);
                    view.Refresh(0.02f * (i + 1), 0f);
                }
                Assert.AreEqual(3, view.Grades.ZapOf("me"));
                BrickMatch.ApplySwipe(me, (me.Current.Answer + 1) % 4, 40);
                view.Refresh(0.1f, 0f);
                Assert.AreEqual(0, view.Grades.ZapOf("me"), "예측 틀림");
                view.Refresh(0.12f, 0f);
                Assert.AreEqual(0, view.Grades.ZapOf("me"), "서버가 아직 40을 안 봤다");
                var server = state.Match.Get("me");
                server.InputTick = 40;   //  서버는 봤는데 기절이 없다(늦게 닿아 버렸다)
                view.Refresh(0.14f, 0f);
                Assert.AreEqual(3, view.Grades.ZapOf("me"));
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 남_탑이_스냅_하나에_많이_줄어도_깨짐_사건은_셋까지_판정_기록은_전부()
        {
            var state = StateWith(2, 0);
            var view = new BrickWallTowersView(state);
            var events = new List<BrickWallFxEvent>();
            view.Fx += e => events.Add(e);
            try
            {
                view.Start();
                view.Refresh(0f, 0f);
                var o = state.Match.Get("p1");
                for (int i = 0; i < 6; i++) BrickMatch.ApplySwipe(o, o.Current.Answer, 10 + i * 10);
                view.Refresh(0.02f, 0f);
                Assert.AreEqual(BrickWallTowersView.BreakFxMax, events.FindAll(e => e.Kind == BrickWallFxKind.Break && e.EntityId == "p1").Count, "깨짐 사건 상한");
                Assert.AreEqual(6, view.Grades.Of("p1").History.Count, "판정 집계는 전부");
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 남_탑이_스냅_하나에_두_칸_줄면_깨짐과_판정이_두_번()
        {
            var state = StateWith(2, 0);
            var view = new BrickWallTowersView(state);
            var events = new List<BrickWallFxEvent>();
            view.Fx += e => events.Add(e);
            try
            {
                view.Start();
                view.Refresh(0f, 0f);
                var o = state.Match.Get("p1");
                int ink2 = o.Queue[o.Idx + 1].Ink;
                BrickMatch.ApplySwipe(o, o.Current.Answer, 10);
                BrickMatch.ApplySwipe(o, o.Current.Answer, 20);
                view.Refresh(0.02f, 0f);
                var breaks = events.FindAll(e => e.Kind == BrickWallFxKind.Break && e.EntityId == "p1");
                Assert.AreEqual(2, breaks.Count, "깨짐 두 번");
                Assert.AreEqual(1, events.FindAll(e => e.Kind == BrickWallFxKind.Hit && e.EntityId == "p1").Count, "치는 소리는 한 번");
                Assert.LessOrEqual(breaks[1].Grade, BrickWallHitGrade.Good, "둘째는 좋음 이하");
                Assert.AreEqual(BrickWallHitGrade.Good, breaks[1].Grade);
                Assert.AreEqual(TriGrabPalette.Ink(ink2), breaks[1].Ink, "둘째 잉크는 큐의 다음 벽돌");
                Assert.AreEqual(2, view.Grades.Of("p1").History.Count, "판정 집계 두 번");

                events.Clear();
                BrickMatch.ApplySwipe(o, o.Current.Answer, 30);
                view.Refresh(0.04f, 0f);
                Assert.AreEqual(1, events.FindAll(e => e.Kind == BrickWallFxKind.Break && e.EntityId == "p1").Count, "양성 대조: 한 칸이면 한 번");
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 탑_그림은_예측_순번이_되돌아가면_판정_기록을_되돌린다()
        {
            var state = StateWith(2, 0);
            var view = new BrickWallTowersView(state);
            try
            {
                view.Start();
                view.Refresh(0f, 0f);
                var me = state.Me;
                BrickMatch.ApplySwipe(me, me.Current.Answer, 10);
                view.Refresh(0.02f, 0f);
                BrickMatch.ApplySwipe(me, me.Current.Answer, 20);
                view.Refresh(0.04f, 0f);
                Assert.AreEqual(2, view.Grades.ZapOf("me"));
                me.Idx--;   //  예측 되감기
                view.Refresh(0.06f, 0f);
                Assert.AreEqual(1, view.Grades.ZapOf("me"));
            }
            finally
            {
                view.Dispose();
            }
        }

        // ---------------------------------------------------------------- 빨아들이는 조각

        [Test]
        public void 날아가는_조각이_있으면_숫자는_실제보다_많고_0_36초에_닿으면_같아진다()
        {
            var chips = new BrickChipCounter();
            Assert.AreEqual(10, chips.Shown(10));
            chips.Launch(0f, 1, Color.red, 0f);
            chips.Launch(0.1f, -1, Color.blue, 0f);
            chips.Launch(0.2f, 1, Color.green, 0f);
            Assert.AreEqual(13, chips.Shown(10), "실제 남은 + 날아가는 3");
            Assert.AreEqual(0, chips.Step(0.35f));
            Assert.AreEqual(13, chips.Shown(10));
            Assert.AreEqual(1f, chips.Bump(0.35f), "닿기 전엔 숫자가 튀지 않는다");
            Assert.AreEqual(1, chips.Step(0.36f), "첫 조각이 0.36초에 닿는다");
            Assert.AreEqual(12, chips.Shown(10));
            Assert.Greater(chips.Bump(0.36f), 1f, "닿은 순간 숫자가 튄다");
            Assert.AreEqual(1f, chips.Bump(0.36f + BrickChipCounter.BumpSeconds), "0.18초 뒤 제 크기");
            Assert.AreEqual(2, chips.Step(0.6f));
            Assert.AreEqual(10, chips.Shown(10), "다 닿으면 실제와 같다");
            Assert.AreEqual(-1, chips.Shown(-1), "모르면 그대로");
        }

        [Test]
        public void 조각은_동시에_30개까지()
        {
            var chips = new BrickChipCounter();
            for (int i = 0; i < 45; i++) chips.Launch(i * 0.001f, 1, Color.white, 0f);
            Assert.AreEqual(BrickChipCounter.Max, chips.InFlight);
            Assert.AreEqual(30, BrickChipCounter.Max);
            Assert.AreEqual(5 + 30, chips.Shown(5));
            Assert.AreEqual(0.015f, chips.Chips[0].Start, 1e-5f, "넘치면 가장 오래된 것부터 빠진다");
        }

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 2, 16f / 9f)]
        [TestCase(8, 3, 2532f / 1170f)]
        [TestCase(8, 6, 16f / 9f)]
        public void 조각은_얼굴판_옆에서_출발해_숫자까지_가는_내내_얼굴판과_판_넷을_가리지_않는다(int n, int seat, float aspect)
        {
            var go = new GameObject("TestCam");
            try
            {
                var cam = MyCamera(go, seat, n, aspect);
                var size = BrickWallPopLayout.PanelSize(aspect);
                Vector2 v = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(seat, n));
                var brick = new Vector2(v.x * size.x, (1f - v.y) * size.y);
                //  '남은 벽돌' 숫자: 왼쪽 위 상자(왼쪽 14, 위 60)의 첫 줄.
                var target = new Vector2(14f + 12f + 22f, 60f + 8f + 24f);
                float lift = BrickChipCounter.Lift(size.y);
                var face = BrickWallPopLayout.FaceRect(cam, seat, n);
                int samples = 0;
                foreach (int side in new[] { -1, 1 })
                {
                    var start = BrickChipCounter.StartOf(brick, side, size.x, size.y);
                    for (float k = 0f; k <= 1f; k += 0.01f)
                    {
                        var at = BrickChipCounter.Path(start, target, lift, k);
                        float half = 0.5f * Mathf.Sqrt(28f * 28f + 20f * 20f) * (1f - 0.35f * k) + 1.5f;
                        var r = Rect.MinMaxRect((at.x - half) / size.x, 1f - (at.y + half) / size.y, (at.x + half) / size.x, 1f - (at.y - half) / size.y);
                        Assert.IsFalse(BrickWallPopLayout.Blocked(r, cam, seat, n), $"쪽 {side} {k:0.00}: 조각 {r}가 얼굴판 {face}·판을 가린다");
                        samples++;
                    }
                    //  양성: 얼굴판 바로 옆(가로 거리가 얼굴판 폭보다 짧다)에서 출발한다.
                    float startX = start.x / size.x;
                    Assert.Less(Mathf.Abs(startX - v.x), face.width, "얼굴판 옆에서 출발");
                    Assert.AreEqual(side, System.Math.Sign(startX - v.x));
                }
                Assert.Greater(samples, 150);
                var center = Rect.MinMaxRect(v.x - 0.01f, v.y - 0.01f, v.x + 0.01f, v.y + 0.01f);
                Assert.IsTrue(BrickWallPopLayout.Blocked(center, cam, seat, n), "양성 대조: 얼굴판 위 조각은 잡힌다");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------- 판정 글자·번개 줄기

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 2, 16f / 9f)]
        [TestCase(8, 3, 2532f / 1170f)]
        [TestCase(8, 7, 16f / 9f)]
        public void 판정_글자는_소리_글자_바로_아래_망치_쪽에_뜨고_얼굴판과_판_넷을_가리지_않는다(int n, int seat, float aspect)
        {
            var go = new GameObject("TestCam");
            try
            {
                var cam = MyCamera(go, seat, n, aspect);
                Vector2 brick = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(seat, n));
                foreach (int side in new[] { -1, 1 })
                    for (int g = BrickWallHitGrade.Good; g <= BrickWallHitGrade.Bolt; g++)
                    {
                        var c = BrickWallHitGrade.TextCenter(brick, side);
                        float font = BrickWallHitGrade.FontProto(g) * BrickWallPopLayout.ProtoToPanel;
                        //  번개는 앞에 번개 모양(글자 한 칸쯤)이 붙는다.
                        string measure = g == BrickWallHitGrade.Bolt ? "가" + BrickWallHitGrade.Text(g) : BrickWallHitGrade.Text(g);
                        var r = BrickWallPopLayout.Bounds(c, measure, font, aspect, rise: 12f * BrickWallPopLayout.ProtoToPanel);
                        Assert.IsFalse(BrickWallPopLayout.Blocked(r, cam, seat, n), $"{BrickWallHitGrade.Text(g)} {r}가 얼굴판·판을 가린다");
                        var sound = BrickWallPopLayout.MyPopCenter(brick, side);
                        Assert.Less(c.y, sound.y, "소리 글자보다 아래");
                        Assert.Less(sound.y - c.y, 0.1f, "바로 아래");
                        Assert.AreEqual(side, System.Math.Sign(c.x - brick.x), "망치가 친 쪽");
                    }
                Assert.IsTrue(BrickWallPopLayout.Blocked(BrickWallPopLayout.Bounds(brick, "빠름!", 40f, aspect), cam, seat, n), "양성 대조");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 판정_글자와_색_크기는_시안_그대로()
        {
            Assert.AreEqual("좋음", BrickWallHitGrade.Text(1));
            Assert.AreEqual("빠름!", BrickWallHitGrade.Text(2));
            Assert.AreEqual("번개!", BrickWallHitGrade.Text(3));
            Assert.AreEqual(17f, BrickWallHitGrade.FontProto(1));
            Assert.AreEqual(21f, BrickWallHitGrade.FontProto(2));
            Assert.AreEqual(24f, BrickWallHitGrade.FontProto(3));
            Assert.AreEqual("#E8E2FF", "#" + ColorUtility.ToHtmlStringRGB(BrickWallHitGrade.TextColor(1)));
            Assert.AreEqual("#8DFFB0", "#" + ColorUtility.ToHtmlStringRGB(BrickWallHitGrade.TextColor(2)));
            Assert.AreEqual("#9FE6FF", "#" + ColorUtility.ToHtmlStringRGB(BrickWallHitGrade.TextColor(3)));
        }

        [Test]
        public void 번개_줄기는_바깥쪽으로_뻗고_막힌_네모_앞에서_멈춘다()
        {
            uint seed = 7u;
            float Rand()
            {
                seed = seed * 1664525u + 1013904223u;
                return ((seed >> 8) & 0xFFFF) / 65536f;
            }
            var pts = new Vector2[BrickWallHitGrade.StreakSteps + 1];
            var hit = new Vector2(500f, 400f);
            for (int b = 0; b < BrickWallHitGrade.StreakBranches; b++)
                foreach (float outSign in new[] { -1f, 1f })
                {
                    int n = BrickWallHitGrade.Streak(hit, outSign, b, 1f, Rand, pts, null);
                    Assert.AreEqual(BrickWallHitGrade.StreakSteps + 1, n, "막는 게 없으면 다섯 마디");
                    for (int j = 1; j < n; j++) Assert.Greater((pts[j].x - pts[j - 1].x) * outSign, 0f, "늘 바깥쪽으로");
                }
            //  바로 바깥에 판이 있으면 그 앞에서 멈추고, 어떤 마디도 판에 닿지 않는다.
            var blocked = new List<Rect> { Rect.MinMaxRect(540f, 300f, 700f, 500f) };
            int stopped = 0;
            for (int i = 0; i < 50; i++)
                for (int b = 0; b < BrickWallHitGrade.StreakBranches; b++)
                {
                    int n = BrickWallHitGrade.Streak(hit, 1f, b, 1f, Rand, pts, blocked);
                    if (n < BrickWallHitGrade.StreakSteps + 1) stopped++;
                    for (int j = 1; j < n; j++) Assert.IsFalse(BrickWallHitGrade.SegmentHitsRect(pts[j - 1], pts[j], blocked[0]), "판 위로 안 들어간다");
                }
            Assert.Greater(stopped, 100, "양성: 실제로 멈췄다");
            Assert.IsTrue(BrickWallHitGrade.SegmentHitsRect(new Vector2(0f, 400f), new Vector2(1000f, 400f), blocked[0]), "가로지르는 선은 닿음");
            Assert.IsFalse(BrickWallHitGrade.SegmentHitsRect(new Vector2(0f, 200f), new Vector2(1000f, 200f), blocked[0]));
        }

        // ---------------------------------------------------------------- 3D 궤적·번개

        private static Rect ScreenRect(Camera cam, Matrix4x4 frame, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in new[] { a, b, c, d })
            {
                Vector2 v = cam.WorldToViewportPoint(frame.MultiplyPoint3x4(p));
                min = Vector2.Min(min, v);
                max = Vector2.Max(max, v);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 2, 16f / 9f)]
        [TestCase(8, 3, 2532f / 1170f)]
        [TestCase(8, 6, 16f / 9f)]
        public void 휘두른_궤적과_번개_줄기는_얼굴판과_판_넷을_가리지_않는다(int n, int seat, float aspect)
        {
            var go = new GameObject("TestCam");
            try
            {
                var cam = MyCamera(go, seat, n, aspect);
                var frame = Matrix4x4.TRS(BrickWallSeats.TowerPos(seat, n), BrickWallLayout.FrameRotation(seat, n), Vector3.one);
                var arc = new Vector3[(BrickWallFx.ArcSegments + 1) * 2];
                var bolt = new Vector3[BrickWallFx.BoltBranches(true) * BrickWallFx.BoltSteps * 2];
                uint seed = 3u;
                float Rand()
                {
                    seed = seed * 1664525u + 1013904223u;
                    return ((seed >> 8) & 0xFFFF) / 65536f;
                }
                int samples = 0;
                for (int dir = 0; dir < 4; dir++)
                {
                    BrickWallFx.ArcPoints(dir, BrickWallHammerPose.DefaultBody, arc);
                    for (int i = 0; i < BrickWallFx.ArcSegments; i++)
                    {
                        var r = ScreenRect(cam, frame, arc[i * 2], arc[i * 2 + 1], arc[i * 2 + 2], arc[i * 2 + 3]);
                        Assert.IsFalse(BrickWallPopLayout.Blocked(r, cam, seat, n), $"방향 {dir} 칸 {i}: 궤적 {r}가 얼굴판·판을 가린다");
                        samples++;
                    }
                    //  양성: 궤적 끝(친 쪽)이 망치 머리 자리 근처까지 온다.
                    var tip = (arc[BrickWallFx.ArcSegments * 2] + arc[BrickWallFx.ArcSegments * 2 + 1]) * 0.5f;
                    Assert.Less(Vector3.Distance(tip, BrickWallHammerPose.HitPoint(dir)), 0.25f, "궤적이 친 자리에서 끝난다");
                    for (int rep = 0; rep < 40; rep++)
                    {
                        var hit = BrickWallHammerPose.HitPoint(dir);
                        BrickWallFx.BoltPoints(hit, BrickWallFx.BoltBranches(true), Rand, bolt);
                        for (int i = 0; i < bolt.Length; i += 2)
                        {
                            Assert.GreaterOrEqual(Mathf.Abs(bolt[i + 1].x), Mathf.Abs(hit.x) - 0.12f, "벽돌 쪽으로 파고들지 않는다");
                            var r = ScreenRect(cam, frame, bolt[i], bolt[i + 1], bolt[i], bolt[i + 1]);
                            Assert.IsFalse(BrickWallPopLayout.Blocked(r, cam, seat, n), $"방향 {dir}: 번개 {r}가 얼굴판·판을 가린다");
                            samples++;
                        }
                    }
                }
                Assert.Greater(samples, 1000);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 빠르게_스무_번_깨도_궤적과_번개는_동시에_6개를_넘지_않고_다시_쓴다()
        {
            var state = StateWith(8, 0);
            var view = new BrickWallTowersView(state);
            var events = new List<BrickWallFxEvent>();
            view.Fx += e => events.Add(e);
            try
            {
                view.Start();
                view.Refresh(0f, 0f);
                float now = 0f;
                int arcPeak = 0, boltPeak = 0;
                for (int i = 0; i < 20; i++)
                {
                    long tick = 10 + i * 15;   //  0.3초 간격 — 늘 번개(바닥에 온 뒤 0.3초)
                    var me = state.Me;
                    BrickMatch.ApplySwipe(me, me.Current.Answer, tick);
                    //  남들도 같은 틱에 번개 — 그래야 상한이 일을 한다.
                    for (int s = 1; s < 8; s++)
                    {
                        var o = state.Match.Get("p" + s);
                        BrickMatch.ApplySwipe(o, o.Current.Answer, tick);
                    }
                    for (int f = 0; f < 18; f++)
                    {
                        now += 1f / 60f;
                        view.Refresh(now, 1f / 60f);
                        arcPeak = Mathf.Max(arcPeak, view.Pieces.LiveArcs);
                        boltPeak = Mathf.Max(boltPeak, view.Pieces.LiveBolts);
                        Assert.LessOrEqual(view.Pieces.LiveArcs, BrickWallFx.MaxArcs);
                        Assert.LessOrEqual(view.Pieces.LiveBolts, BrickWallFx.MaxBolts);
                    }
                }
                Assert.AreEqual(6, BrickWallFx.MaxArcs);
                Assert.AreEqual(6, BrickWallFx.MaxBolts);
                Assert.AreEqual(BrickWallFx.MaxArcs, arcPeak, "양성: 상한까지 찼다");
                Assert.AreEqual(BrickWallFx.MaxBolts, boltPeak);
                Assert.LessOrEqual(view.Pieces.MadeStreaks, BrickWallFx.MaxArcs + BrickWallFx.MaxBolts, "만든 물체도 상한 안 — 다시 쓴다");
                var mine = events.FindAll(e => e.Kind == BrickWallFxKind.Break && e.Mine);
                Assert.AreEqual(20, mine.Count);
                Assert.IsTrue(mine.TrueForAll(e => e.Grade == BrickWallHitGrade.Bolt), "0.3초 간격은 번개");
                Assert.AreEqual(20, mine[19].Zap, "번개 연속 20");
                Assert.AreEqual(20, mine[19].Combo);
                for (int f = 0; f < 60; f++) view.Refresh(now += 1f / 60f, 1f / 60f);
                Assert.AreEqual(0, view.Pieces.LiveArcs, "다 사라진다");
                Assert.AreEqual(0, view.Pieces.LiveBolts);
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 남의_빠름에는_궤적이_없고_남의_번개에만_작게_나온다()
        {
            var state = StateWith(2, 0);
            var view = new BrickWallTowersView(state);
            try
            {
                view.Start();
                view.Refresh(0f, 0f);
                var o = state.Match.Get("p1");
                BrickMatch.ApplySwipe(o, o.Current.Answer, 30);   //  0.6초 — 빠름
                view.Refresh(0.02f, 0.02f);
                view.Refresh(0.04f, 0.02f);
                Assert.AreEqual(0, view.Pieces.LiveArcs, "남의 빠름은 궤적 없음");
                var me = state.Me;
                BrickMatch.ApplySwipe(me, me.Current.Answer, 30);   //  내 빠름
                view.Refresh(0.06f, 0.02f);
                Assert.AreEqual(1, view.Pieces.LiveArcs, "양성 대조: 내 빠름은 궤적");
                Assert.AreEqual(0, view.Pieces.LiveBolts, "빠름은 번개 줄기 없음");
                BrickMatch.ApplySwipe(o, o.Current.Answer, 40);   //  남의 번개(0.2초)
                view.Refresh(0.08f, 0.02f);
                Assert.AreEqual(2, view.Pieces.LiveArcs);
                Assert.AreEqual(1, view.Pieces.LiveBolts);
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 망치_열기는_빠를수록_주황_번개_연속_3이면_푸르고_남의_것은_약하다()
        {
            var state = StateWith(2, 0);
            var towers = new BrickWallTowersView(state);
            var hammers = new BrickWallHammerView(state, null, null, new ActorRegistry(), towers);
            try
            {
                towers.Start();
                hammers.Start();
                towers.Refresh(0f, 0f);
                hammers.Refresh(0f, 0d, 0d);
                Assert.AreEqual(0f, hammers.HeatOf("me").r, "처음엔 차갑다");
                var me = state.Me;
                var o = state.Match.Get("p1");
                long tick = 10;
                for (int i = 0; i < 2; i++, tick += 10)
                {
                    BrickMatch.ApplySwipe(me, me.Current.Answer, tick);
                    BrickMatch.ApplySwipe(o, o.Current.Answer, tick);
                    towers.Refresh(0.01f * (i + 1), 0f);
                }
                hammers.Refresh(0.1f, tick, tick);
                var two = hammers.HeatOf("me");
                Assert.Greater(two.r, two.b, "번개 둘 — 아직 주황");
                Assert.Less(hammers.HeatOf("p1").r, two.r, "남의 망치는 약하게");
                Assert.Greater(hammers.HeatOf("p1").r, 0f, "남의 망치도 달아오른다");
                BrickMatch.ApplySwipe(me, me.Current.Answer, tick);
                towers.Refresh(0.2f, 0f);
                hammers.Refresh(0.2f, tick, tick);
                var three = hammers.HeatOf("me");
                Assert.Greater(three.b, three.r, "번개 연속 3 — 푸른빛");
                towers.Refresh(10f, 10f);
                hammers.Refresh(10f, tick, tick);
                Assert.AreEqual(0f, hammers.HeatOf("me").b, "식는다");
            }
            finally
            {
                hammers.Dispose();
                towers.Dispose();
            }
        }

        // ---------------------------------------------------------------- 소리·HUD

        [Test]
        public void 타격음은_콤보만큼_높아지고_빠름_번개_번개_연속에_소리가_난다()
        {
            var played = new List<AudioClip>();
            var audio = new BrickWallAudio(null);
            audio.playOneShot = (c, v) => played.Add(c);
            int frame = 1;
            audio.frame = () => frame;
            audio.isMuted = () => false;
            try
            {
                audio.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Hit, Mine = true, Combo = 0 });
                Assert.AreSame(audio.ClipOf(BrickWallSfx.Hit), played[0], "콤보 0은 기본 높이");
                frame++;
                audio.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Hit, Mine = true, Combo = 12 });
                frame++;
                audio.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Hit, Mine = true, Combo = 30 });
                Assert.AreNotSame(played[0], played[1], "높아진 클립");
                Assert.AreSame(played[1], played[2], "12 넘어선 안 오른다");
                var high = BrickWallAudio.Recipe(BrickWallSfx.Hit, BrickWallHitGrade.PitchRatio(12));
                var low = BrickWallAudio.Recipe(BrickWallSfx.Hit);
                Assert.AreEqual(low[3].Freq * Mathf.Pow(2f, 0.5f), high[3].Freq, 0.01f, "윗소리 반음 여섯");

                played.Clear();
                frame++;
                audio.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, Mine = true, Grade = BrickWallHitGrade.Quick });
                Assert.AreSame(audio.ClipOf(BrickWallSfx.Quick), played[0]);
                frame++;
                audio.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, Mine = true, Grade = BrickWallHitGrade.Bolt, Zap = 3 });
                Assert.AreSame(audio.ClipOf(BrickWallSfx.Fast), played[1]);
                Assert.AreSame(audio.ClipOf(BrickWallSfx.ZapUp), played[2], "번개 연속 3 알림");
                frame++;
                audio.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, Mine = true, Grade = BrickWallHitGrade.Bolt, Zap = 4 });
                Assert.AreEqual(4, played.Count, "번개 연속 4는 알림 없음");
                frame++;
                audio.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, Mine = true, Grade = BrickWallHitGrade.Good });
                audio.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, Mine = false, Grade = BrickWallHitGrade.Bolt, Zap = 5 });
                Assert.AreEqual(4, played.Count, "좋음·남의 번개는 조용히");
                frame++;
                audio.PlayTick(12);
                Assert.AreSame(audio.PitchedClipOf(BrickWallSfx.Tick, 12), played[4], "톡도 콤보만큼");
                audio.isMuted = () => true;
                frame++;
                audio.PlayTick(3);
                audio.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Hit, Mine = true, Combo = 5 });
                Assert.AreEqual(5, played.Count, "음소거를 따른다");
            }
            finally
            {
                audio.Dispose();
            }
        }

        [Test]
        public void HUD는_번개_연속과_조각을_세고_틀리면_번개_연속이_처음으로()
        {
            var state = StateWith(2, 0);
            var vm = new BrickWallHudViewModel(state, null, null, null, null, null, null, null);
            try
            {
                vm.Tick(0f);
                for (int z = 1; z <= 3; z++)
                    vm.OnGrade(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, Mine = true, Grade = BrickWallHitGrade.Bolt, Zap = z, Dir = 2, Ink = Color.red }, 1f);
                vm.Tick(1.01f);
                Assert.AreEqual(3, vm.Zap);
                Assert.IsTrue(vm.ZapCaption);
                Assert.AreEqual("연속 3", vm.ZapCaptionText);
                Assert.AreEqual("번개 연속 x3!", vm.ZapToastText);
                Assert.AreEqual(3, vm.Chips.Count, "조각 셋이 날아간다");
                Assert.AreEqual(BrickWallHammerPose.Side(2), vm.Chips[0].Side, "망치 반대쪽(조각이 튀는 쪽)에서 출발");
                Assert.AreEqual(state.Me.Remaining + 3, vm.ShownRemaining(state.Me.Remaining));
                Assert.AreEqual((state.Me.Remaining + 3).ToString(), vm.RemainingText, "숫자는 조각이 닿을 때까지 그대로");
                vm.Tick(1f + BrickWallHammerPose.HitSeconds + BrickChipCounter.FlightSeconds + 0.01f);
                Assert.AreEqual(state.Me.Remaining.ToString(), vm.RemainingText, "닿으면 실제와 같다");
                Assert.Greater(vm.RemainingBump, 1f);
                vm.Tick(3f);
                Assert.AreEqual("", vm.ZapToastText, "알림은 1초");
                vm.OnGrade(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, Mine = true, Grade = BrickWallHitGrade.Quick, Zap = 0, Dir = 0 }, 3f);
                vm.Tick(3.01f);
                Assert.IsFalse(vm.ZapCaption, "빠름에 번개 연속이 끊긴다");
            }
            finally
            {
                vm.Dispose();
            }
        }

        [Test]
        public void 예측이_되감기면_그_맞힘의_조각도_거둬_남은_수가_늘지_않는다()
        {
            //  실제 판(12-06): 첫 쓸기가 서버에 늦게 닿아 되감기자 남은 40에 날아가던 조각 1이 더해져 "41 / 40"이 떴다.
            var state = StateWith(2, 0);
            var vm = new BrickWallHudViewModel(state, null, null, null, null, null, null, null);
            try
            {
                vm.Tick(0f);
                var me = state.Me;
                int before = me.Remaining;
                BrickMatch.ApplySwipe(me, me.Current.Answer, 10);
                vm.OnGrade(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, Mine = true, Grade = BrickWallHitGrade.Bolt, Zap = 1, Dir = 0 }, 0.5f);
                vm.Tick(0.51f);
                Assert.AreEqual(before.ToString(), vm.RemainingText, "양성 대조: 맞힌 직후엔 조각이 날아가 숫자 그대로");
                me.Idx--;   //  예측 되감기 — 서버가 그 쓸기를 받지 않았다
                vm.Tick(0.52f);
                Assert.AreEqual(0, vm.Chips.Count, "되감긴 맞힘의 조각은 거둔다");
                Assert.AreEqual(before.ToString(), vm.RemainingText, "남은 수가 처음보다 많아지지 않는다");
            }
            finally
            {
                vm.Dispose();
            }
        }

        [Test]
        public void HUD_트리에_번개_연속_알림_불꽃_조각_자리가_있고_옛_번개_글자는_없다()
        {
            var tree = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/BrickWallHud/BrickWallHud.uxml").Instantiate();
            Assert.IsNotNull(tree.Q("zap-toast"));
            Assert.IsNotNull(tree.Q("hit-fx"));
            var flame = tree.Q("combo-flame");
            Assert.IsNotNull(flame);
            var box = tree.Q("combo-box");
            Assert.AreSame(box, flame.parent, "불꽃은 콤보 상자 안");
            Assert.Less(box.IndexOf(flame), box.IndexOf(tree.Q("combo-text")), "숫자 뒤에 그린다");
            Assert.IsNull(tree.Q("bolt-text"), "판정 글자는 소리 글자 아래로 옮겼다");
            Assert.Greater(BrickWallHudViewModel.LeftColumnClearance(1920f), 0f, "왼쪽 띠(알림 포함)는 판 넷 왼쪽 끝 안");
        }

        [Test]
        public void 거절된_예측_틀림_뒤_바로_맞혀도_가짜_번개가_아니다()
        {
            var t = new BrickGradeTracker();
            t.OnSwing("me", true, true, false, 0, 0, 100, -1, 100);
            //  틀린 쓸기(110) — 기절 끝 140. 서버가 늦게 닿은 이 쓸기를 버려 예측이 되감겼다.
            t.OnSwing("me", false, false, false, 0, 1, 110, 140, 100);
            Assert.AreEqual(BrickWallHitGrade.Good, t.OnSwing("me", true, true, false, 0, 1, 120, -1, 100), "기절 끝 전에 깬 맞힘은 번개가 아니다");
            //  양성 대조: 기절이 끝난 뒤 곧바로 맞히면 번개
            var u = new BrickGradeTracker();
            u.OnSwing("me", true, true, false, 0, 0, 100, -1, 100);
            u.OnSwing("me", false, false, false, 0, 1, 110, 140, 100);
            Assert.AreEqual(BrickWallHitGrade.Bolt, u.OnSwing("me", true, true, false, 0, 1, 145, -1, 100));
        }
    }
}
