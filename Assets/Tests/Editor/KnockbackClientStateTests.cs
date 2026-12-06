using NUnit.Framework;

namespace LOP.Tests
{
    public class KnockbackClientStateTests
    {
        static KnockbackStateToC Msg(int version, string id, long eliminatedTick, int percent)
        {
            var m = new KnockbackStateToC { Version = version };
            m.Players.Add(new KnockbackPlayerWire { EntityId = id, EliminatedTick = eliminatedTick, DamagePercent = percent });
            return m;
        }

        static KnockbackStateToC WithCrack(int version, int tile, int cracks, long collapseTick)
        {
            var m = new KnockbackStateToC { Version = version };
            m.Cracks.Add(new KnockbackCrackWire { Tile = tile, Cracks = cracks, CollapseTick = collapseTick });
            return m;
        }

        static KnockbackFloor Floor() => new KnockbackFloor(6f, 1.5f, 0f, false, 0, 50);

        [Test]
        public void 금_목록은_상태에_실린다()
        {
            var state = new KnockbackClientState();
            state.Apply(WithCrack(1, 3, 1, -1));
            Assert.AreEqual(1, state.CrackCountOf(3));
            Assert.AreEqual(0, state.CrackCountOf(4));
            state.Apply(new KnockbackStateToC { Version = 2 });
            Assert.AreEqual(0, state.CrackCountOf(3));
        }

        [Test]
        public void 무너지는_틱은_바닥_사실에_들어간다()
        {
            var state = new KnockbackClientState();
            var floor = Floor();
            state.Apply(WithCrack(1, 2, 2, 500));
            KnockbackStateHandler.ApplyCracks(floor, state.Cracks);
            var (x, z) = floor.Tiles[2];
            Assert.AreEqual(500L, floor.CollapseTickOf(2));
            Assert.IsTrue(floor.IsTileSolid(x, z, 499));
            Assert.IsFalse(floor.IsTileSolid(x, z, 500));
            Assert.IsTrue(floor.IsWarning(x, z, 460, 50));
        }

        [Test]
        public void 무너질_때가_안_정해진_금은_바닥을_안_건드리고_빠진_칸은_지워진다()
        {
            var state = new KnockbackClientState();
            var floor = Floor();
            state.Apply(WithCrack(1, 1, 1, -1));
            KnockbackStateHandler.ApplyCracks(floor, state.Cracks);
            Assert.AreEqual(KnockbackFloor.NoCollapse, floor.CollapseTickOf(1));

            state.Apply(WithCrack(2, 1, 2, 300));
            KnockbackStateHandler.ApplyCracks(floor, state.Cracks);
            Assert.AreEqual(300L, floor.CollapseTickOf(1));

            state.Apply(new KnockbackStateToC { Version = 3 });
            KnockbackStateHandler.ApplyCracks(floor, state.Cracks);
            Assert.AreEqual(KnockbackFloor.NoCollapse, floor.CollapseTickOf(1));
        }

        [Test]
        public void 상태는_판본이_낮으면_버린다()
        {
            var state = new KnockbackClientState();
            Assert.IsTrue(state.Apply(Msg(5, "a", -1, 40)));
            Assert.IsFalse(state.Apply(Msg(4, "a", 100, 90)));
            Assert.IsFalse(state.Apply(Msg(5, "a", 100, 90)));
            Assert.AreEqual(40, state.DamageOf("a"));
            Assert.IsFalse(state.IsEliminated("a"));
        }

        [Test]
        public void 새_판본은_적용되고_알린다()
        {
            var state = new KnockbackClientState();
            int changed = 0;
            state.Changed += () => changed++;
            state.Apply(Msg(1, "a", -1, 0));
            Assert.IsTrue(state.Apply(Msg(2, "a", 77, 60)));
            Assert.IsTrue(state.IsEliminated("a"));
            Assert.AreEqual(60, state.DamageOf("a"));
            Assert.AreEqual(2, changed);
        }

        [Test]
        public void 모르는_사람은_탈락_아님_0퍼()
        {
            var state = new KnockbackClientState();
            Assert.IsFalse(state.IsEliminated("x"));
            Assert.AreEqual(0, state.DamageOf("x"));
            Assert.AreEqual(0, state.DamageOf(null));
        }

        [Test]
        public void 위험도_색은_0_흰색_40_노랑_80_주황_120_빨강()
        {
            Assert.AreEqual(UnityEngine.Color.white, KnockbackDamageLabel.ColorFor(0));
            Assert.AreEqual(KnockbackDamageLabel.YellowColor, KnockbackDamageLabel.ColorFor(40));
            Assert.AreEqual(KnockbackTheme.Hex(0xFFD54A), KnockbackDamageLabel.YellowColor);
            Assert.AreEqual(KnockbackTheme.Hex(0xFF8C1A), KnockbackDamageLabel.OrangeColor);
            Assert.AreEqual(KnockbackTheme.Hex(0xFF3B30), KnockbackDamageLabel.RedColor);
            Assert.AreEqual(KnockbackDamageLabel.OrangeColor, KnockbackDamageLabel.ColorFor(80));
            Assert.AreEqual(KnockbackDamageLabel.RedColor, KnockbackDamageLabel.ColorFor(120));
            Assert.AreEqual(KnockbackDamageLabel.RedColor, KnockbackDamageLabel.ColorFor(400));
        }

        [Test]
        public void 위험도_색은_단계_사이를_보간한다()
        {
            var mid = KnockbackDamageLabel.ColorFor(60);
            var expected = UnityEngine.Color.Lerp(KnockbackDamageLabel.YellowColor, KnockbackDamageLabel.OrangeColor, 0.5f);
            Assert.AreEqual(expected.g, mid.g, 1e-4f);
            Assert.AreNotEqual(KnockbackDamageLabel.YellowColor, mid);
            Assert.AreNotEqual(KnockbackDamageLabel.OrangeColor, mid);
            var low = KnockbackDamageLabel.ColorFor(20);
            Assert.AreEqual(UnityEngine.Color.Lerp(UnityEngine.Color.white, KnockbackDamageLabel.YellowColor, 0.5f).b, low.b, 1e-4f);
        }

        [Test]
        public void 위험도_150부터_깜박인다()
        {
            Assert.IsFalse(KnockbackDamageLabel.IsBlinking(149));
            Assert.IsTrue(KnockbackDamageLabel.IsBlinking(150));
            Assert.IsTrue(KnockbackDamageLabel.IsBlinking(999));
        }

        [Test]
        public void 몸_가장자리_빛은_0이면_원래_그대로_높을수록_강해진다()
        {
            Assert.AreEqual(0f, KnockbackDamageLabel.BodyTintAmount(0), 0f);
            Assert.Greater(KnockbackDamageLabel.BodyTintAmount(40), 0f);
            Assert.Greater(KnockbackDamageLabel.BodyTintAmount(80), KnockbackDamageLabel.BodyTintAmount(40));
            Assert.AreEqual(1f, KnockbackDamageLabel.BodyTintAmount(120), 0f);
            Assert.AreEqual(1f, KnockbackDamageLabel.BodyTintAmount(500), 0f);
        }

        [Test]
        public void 팀은_상태에서_저장되고_모르면_0()
        {
            var state = new KnockbackClientState();
            Assert.AreEqual(0, state.TeamCount);
            var m = new KnockbackStateToC { Version = 1, TeamCount = 2 };
            m.Players.Add(new KnockbackPlayerWire { EntityId = "a", EliminatedTick = -1, Team = 2 });
            Assert.IsTrue(state.Apply(m));
            Assert.AreEqual(2, state.TeamOf("a"));
            Assert.AreEqual(2, state.TeamCount);
            Assert.AreEqual(0, state.TeamOf("x"));
            Assert.AreEqual(0, state.TeamOf(null));
        }

        [Test]
        public void State_ReplacesCapsulesInWorld()
        {
            var capsules = new KnockbackCapsules(0.55f);
            var m = new KnockbackStateToC { Version = 1 };
            m.Capsules.Add(new KnockbackCapsuleWire { Id = 1, X = 2f, Z = 3f, SpawnTick = 10, BrokenTick = -1 });
            m.Capsules.Add(new KnockbackCapsuleWire { Id = 2, X = -2f, Z = 1f, SpawnTick = 10, BrokenTick = 200 });
            KnockbackStateHandler.ApplyCapsules(capsules, m.Capsules);

            Assert.AreEqual(2, capsules.All.Count);
            Assert.IsTrue(capsules.IsAlive(1, 100000), "깨진 틱 -1은 안 깨진 것(MaxValue)");
            Assert.IsTrue(capsules.IsAlive(2, 199));
            Assert.IsFalse(capsules.IsAlive(2, 200), "깨진 틱부터 없다");
            Assert.IsFalse(capsules.IsAlive(1, 9), "생긴 틱 전엔 없다");

            //  전체 목록이라 빠진 캡슐은 지워진다.
            var next = new KnockbackStateToC { Version = 2 };
            next.Capsules.Add(new KnockbackCapsuleWire { Id = 2, X = -2f, Z = 1f, SpawnTick = 10, BrokenTick = 200 });
            KnockbackStateHandler.ApplyCapsules(capsules, next.Capsules);
            Assert.AreEqual(1, capsules.All.Count);
        }

        [Test]
        public void State_KeepsItemsAndReplacesThemEveryMessage()
        {
            var state = new KnockbackClientState();
            var m = new KnockbackStateToC { Version = 1 };
            m.Items.Add(new KnockbackItemWire { Id = 7, Kind = (int)KnockbackItemKind.Bomb, X = 1f, Z = 2f, DropTick = 50, ExpireTick = 650 });
            state.Apply(m);
            Assert.AreEqual(1, state.Items.Count);
            Assert.AreEqual(KnockbackItemKind.Bomb, state.Items[0].Kind);
            Assert.AreEqual(new UnityEngine.Vector2(1f, 2f), state.Items[0].Position);
            Assert.AreEqual(650L, state.Items[0].ExpireTick);

            state.Apply(new KnockbackStateToC { Version = 2 });
            Assert.AreEqual(0, state.Items.Count);
        }

        [Test]
        public void State_RecordsSuperAndCancelRemovesIt()
        {
            var state = new KnockbackClientState();
            state.OnSuper(new KnockbackSuperToC { UserId = "a", StartTick = 10, SlamTick = 25, X = 1f, Z = 2f });
            Assert.IsTrue(state.TryGetSuper("a", out var s));
            Assert.AreEqual(25L, s.SlamTick);
            Assert.IsFalse(state.TryGetSuper("b", out _));

            state.OnSuper(new KnockbackSuperToC { UserId = "a", StartTick = 10, SlamTick = 25, Cancelled = true });
            Assert.IsFalse(state.TryGetSuper("a", out _), "취소되면 그림이 남지 않는다");
        }

        // 내 필살기는 누른 순간 내 화면에 먼저 그린다(서버 사건은 왕복만큼 늦어 예고 0.3초를 다 놓친다).
        [Test]
        public void State_PredictsOwnSuperUntilServerSays()
        {
            var state = new KnockbackClientState();
            state.PredictOwnSuper("me", 100, 15, new UnityEngine.Vector2(3f, 4f));
            Assert.IsTrue(state.TryGetSuper("me", out var s), "누르자마자 생긴다");
            Assert.AreEqual(100L, s.StartTick);
            Assert.AreEqual(115L, s.SlamTick);

            state.OnSuper(new KnockbackSuperToC { UserId = "me", StartTick = 101, SlamTick = 116, X = 3f, Z = 4f });
            Assert.IsTrue(state.TryGetSuper("me", out s));
            Assert.AreEqual(116L, s.SlamTick, "서버 사실이 덮는다");

            state.PredictOwnSuper("me", 105, 15, UnityEngine.Vector2.zero);
            Assert.IsTrue(state.TryGetSuper("me", out s));
            Assert.AreEqual(116L, s.SlamTick, "진행 중인 기록이 있으면 예측이 덮지 않는다");

            state.OnSuper(new KnockbackSuperToC { UserId = "me", StartTick = 101, SlamTick = 116, Cancelled = true });
            Assert.IsFalse(state.TryGetSuper("me", out _), "취소되면 예측 그림도 지운다");
        }
    }
}
