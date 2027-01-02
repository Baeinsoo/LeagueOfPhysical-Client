using System.Collections.Generic;
using LOP.TriGrab;
using LOP.TriGrab.Brick;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>장독 와장창 그림 — 탑·깨짐·되살아남·글자·정답 보기·예시·카메라.</summary>
    public class BrickJarViewTests
    {
        private const float Dt = 0.02f;

        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static BrickWallClientState StateWith(int n, int mySeat, uint seed = 42)
        {
            var state = new BrickWallClientState(new Store());
            var m = new BrickMatch(seed);
            for (int i = 0; i < n; i++) m.AddPlayer(i == mySeat ? "me" : "p" + i);
            m.Start(0);
            state.Apply(BrickWallWire.ToWire(m, 1));
            return state;
        }

        /// <summary>그림과 그리는 시각을 함께 굴린다.</summary>
        private sealed class Stage : System.IDisposable
        {
            public readonly BrickWallClientState State;
            public readonly BrickJarView View;
            public readonly List<BrickJarEvent> Events = new List<BrickJarEvent>();
            public double Tick = 10;
            private float now = 1f;

            public Stage(int n = 2, int mySeat = 0, uint seed = 42)
            {
                State = StateWith(n, mySeat, seed);
                View = new BrickJarView(State);
                View.Happened += Events.Add;
                View.Start();
                Run(0.1f);
            }

            public void Run(float seconds)
            {
                for (float t = 0f; t < seconds - 1e-4f; t += Dt)
                {
                    Tick += 1;
                    now += Dt;
                    View.Refresh(now, Dt, Tick, Tick);
                }
            }

            /// <summary>규칙으로 한 번 친다. 맞는 쪽이면 right.</summary>
            public BrickStrikeResult Strike(BrickPlayer p, bool right)
            {
                int answer = State.Match.Sequence.At(p).Answer;
                long at = (long)Tick;
                return BrickMatch.ApplyStrike(State.Match.Sequence, p, right ? answer : 1 - answer, at, at);
            }

            public int Count(BrickJarHappening kind) => Events.FindAll(e => e.Kind == kind).Count;
            public void Dispose() => View.Dispose();
        }

        [Test]
        public void 메시는_비지_않고_재질은_분홍이_아니다()
        {
            using var s = new Stage(3);
            s.Strike(s.State.Me, true);
            s.Run(0.3f);
            int meshes = 0;
            foreach (var root in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (root.parent != null || !root.name.StartsWith("BrickJar")) continue;
                foreach (var f in root.GetComponentsInChildren<MeshFilter>())
                {
                    if (!f.gameObject.activeInHierarchy) continue;
                    var r = f.GetComponent<MeshRenderer>();
                    if (r == null || !r.enabled) continue;
                    Assert.IsNotNull(f.sharedMesh, f.name);
                    Assert.Greater(f.sharedMesh.vertexCount, 0, f.name);
                    foreach (var m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m, f.name);
                        Assert.IsTrue(m.shader.isSupported, m.name);
                        StringAssert.DoesNotContain("Error", m.shader.name, m.name);
                    }
                    meshes++;
                }
            }
            Assert.Greater(meshes, 60, "양성 대조: 실제로 훑었다");
        }

        [Test]
        public void 큰_장독_속빛은_제_색_그대로다()
        {
            using var look = new BrickJarLook();
            Assert.AreEqual(look.Core.vertexCount, look.Core.colors.Length);
            foreach (var c in look.Core.colors) Assert.AreEqual(Color.white, c);
        }

        [Test]
        public void 글자와_글자판은_내_탑_앞_장독에만_있다()
        {
            using var s = new Stage(3);
            Assert.AreEqual(3, s.View.Mine.Tower.WordCount, "큰 글자 하나 + 좌우 보기 둘");
            Assert.AreEqual(3, s.View.Mine.Tower.PlateCount);
            foreach (var id in new[] { "p1", "p2" })
            {
                Assert.AreEqual(0, s.View.SeatOf(id).Tower.WordCount, id);
                Assert.AreEqual(0, s.View.SeatOf(id).Tower.PlateCount, id);
            }
        }

        [Test]
        public void 맞히면_한_층_깨지고_탑이_한_층_내려앉는다()
        {
            using var s = new Stage();
            Assert.AreEqual(BrickStrikeResult.Hit, s.Strike(s.State.Me, true));
            s.Run(0.02f);
            Assert.AreEqual(0, s.Count(BrickJarHappening.Break), "망치가 닿기 전");
            s.Run(0.1f);
            Assert.AreEqual(1, s.Count(BrickJarHappening.Break));
            Assert.AreEqual(1, s.View.Mine.Tower.Floor);
            Assert.Greater(s.View.Pieces.ShardsAlive, 0, "조각이 튄다");
            s.Run(1f);
            Assert.AreEqual(0f, s.View.Mine.Tower.Drop, 0.01f, "내려앉았다");
        }

        [Test]
        public void 모아_치면_여러_층이_한꺼번에_깨진다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            me.Combo = 10;
            me.Charge = BrickConfig.StarsAt(10);
            me.FuseUntilTick = 10000;
            s.Run(0.4f);
            Assert.AreEqual(0, me.Idx);
            s.Strike(me, true);
            Assert.AreEqual(4, me.Idx, "준비: 규칙이 네 층을 깼다");
            s.Run(0.6f);
            var breaks = s.Events.FindAll(e => e.Kind == BrickJarHappening.Break);
            Assert.AreEqual(1, breaks.Count);
            Assert.AreEqual(4, breaks[0].Floors);
            Assert.AreEqual(4, s.View.Mine.Tower.Floor);
            Assert.Greater(s.View.Pieces.ShardsAlive, 60);
        }

        [Test]
        public void 예측이_틀려_되감기면_깨졌던_층이_되살아난다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            s.Strike(me, true);
            s.Run(0.5f);
            Assert.AreEqual(1, s.View.Mine.Tower.Floor, "준비: 한 층 깨졌다");
            me.Idx = 0;
            s.Run(0.3f);
            Assert.AreEqual(0, s.View.Mine.Tower.Floor, "서버가 아니라고 하면 다시 세운다");
            Assert.AreEqual(1, s.Count(BrickJarHappening.Break), "또 깨진 것으로 치지 않는다");
        }

        [Test]
        public void 틀리면_기절하고_방금_틀린_문제의_정답을_보여_준다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            var missed = s.State.Match.Sequence.At(0, 0);
            Assert.AreEqual(BrickStrikeResult.Miss, s.Strike(me, false));
            var after = s.State.Match.Sequence.At(0, me.MissHere);
            s.Run(0.5f);
            var seat = s.View.Mine;
            Assert.IsTrue(seat.Stunned);
            Assert.IsTrue(s.View.Stun.IsShown("me"));
            Assert.Greater(seat.Reveal, 0.5f, "정답 보기");
            Assert.AreEqual(missed.Ink, seat.Tower.Cell.Ink);
            Assert.AreEqual(missed.Word, seat.Tower.Cell.Word);
            Assert.AreEqual(missed.Answer, seat.Tower.Cell.Answer);
            Assert.AreEqual(0, s.Count(BrickJarHappening.Break), "틀리면 안 깨진다");
            s.Run(1f);
            Assert.IsFalse(seat.Stunned, "풀렸다");
            Assert.IsFalse(s.View.Stun.IsShown("me"));
            Assert.AreEqual(after.Ink, seat.Tower.Cell.Ink, "풀리면 새 문제");
            Assert.AreEqual(after.Word, seat.Tower.Cell.Word);
        }

        [Test]
        public void 큰_장독은_열여섯_번에_깨지고_앞에_있는_동안_글자가_없다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            me.Idx = 20;
            me.BigHp = BrickConfig.BigHits;
            s.Run(0.5f);
            Assert.IsTrue(s.View.Mine.Tower.IsBigFront);
            Assert.IsFalse(s.View.Mine.Tower.WordsShown);
            for (int i = 0; i < BrickConfig.BigHits; i++)
            {
                s.Strike(me, i % 2 == 0);
                s.Run(0.12f);
            }
            Assert.AreEqual(21, me.Idx, "준비: 규칙이 깼다");
            s.Run(0.5f);
            Assert.AreEqual(1, s.Count(BrickJarHappening.BigBreak));
            Assert.AreEqual(BrickConfig.BigHits - 1, s.Count(BrickJarHappening.BigHit));
            Assert.IsFalse(s.View.Mine.Tower.IsBigFront);
            Assert.IsTrue(s.View.Mine.Tower.WordsShown, "다음 문제");
        }

        [Test]
        public void 가득_모이면_별이_다_켜지고_식으면_꺼진다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            me.Charge = BrickConfig.FullCharge;
            me.Combo = 4;
            me.FuseUntilTick = (long)s.Tick + 40;
            s.Run(0.5f);
            Assert.AreEqual(BrickConfig.FullCharge, s.View.Mine.Maul.StarsLit);
            s.Run(0.6f);
            Assert.AreEqual(BrickConfig.FullCharge, me.Charge, "준비: 상태의 충전은 그대로");
            Assert.AreEqual(0, s.View.Mine.Maul.StarsLit, "식었다");
            Assert.AreEqual(1, s.Count(BrickJarHappening.BurnOut));
        }

        [Test]
        public void 조각은_여덟_명이_한꺼번에_깨도_상한을_넘지_않는다()
        {
            using var s = new Stage(8);
            for (int round = 0; round < 6; round++)
            {
                foreach (var p in s.State.Match.Players)
                {
                    var who = p.EntityId == "me" ? s.State.Me : p;
                    who.Combo = 17;
                    who.Charge = BrickConfig.MaxCharge;
                    who.FuseUntilTick = 100000;
                    who.LockUntilTick = 0;
                    s.Strike(who, true);
                }
                s.Run(0.4f);
                Assert.LessOrEqual(s.View.Pieces.ShardsAlive, BrickJarFx.ShardLimit);
            }
            Assert.Greater(s.View.Pieces.ShardsAlive, 100, "양성 대조: 조각이 있다");
        }

        [Test]
        public void 나간_선수의_탑과_별은_사라지고_Dispose하면_남지_않는다()
        {
            int before = Count("BrickJars");
            var s = new Stage(2);
            Assert.IsNotNull(s.View.SeatOf("p1"));
            var root = s.View.SeatOf("p1").Root.gameObject;
            var one = new BrickMatch(42);
            one.AddPlayer("me");
            one.Start(0);
            s.State.Apply(BrickWallWire.ToWire(one, 2));
            s.Run(0.1f);
            Assert.IsNull(s.View.SeatOf("p1"));
            Assert.IsTrue(root == null, "그림도 지운다");
            Assert.AreEqual(before + 1, Count("BrickJars"));
            s.Dispose();
            Assert.AreEqual(before, Count("BrickJars"));
        }

        private static void Mega(Stage s, int combo)
        {
            var me = s.State.Me;
            me.Combo = combo;
            me.Charge = BrickConfig.StarsAt(combo);
            me.FuseUntilTick = 100000;
            s.Run(0.2f);
            Assert.AreEqual(BrickStrikeResult.Mega, s.Strike(me, true), "준비");
        }

        [TestCase(4, 1)]
        [TestCase(10, 2)]
        [TestCase(17, 3)]
        [TestCase(24, 3)]
        public void 콤보를_이어_터뜨릴수록_단계가_오르고_쾅이_늦춰진다(int comboBefore, int tier)
        {
            using var s = new Stage();
            Mega(s, comboBefore);
            float boom = new[] { 0.16f, 0.18f, 0.2f }[tier - 1];
            s.Run(boom - 0.03f);
            Assert.AreEqual(0, s.Count(BrickJarHappening.Break), "아직 숨을 멈춘 때");
            s.Run(0.08f);
            var e = s.Events.Find(x => x.Kind == BrickJarHappening.Break);
            Assert.AreEqual((tier * 2, tier), (e.Floors, e.Tier));
            Assert.IsTrue(s.View.Mine.Tower.WordsShown, "터지자마자 다음 문제가 보인다");
            s.Run(1f);
            Assert.AreEqual(tier * 2, s.View.Mine.Tower.Floor);
            Assert.IsTrue(s.View.Mine.Tower.WordsShown);
        }

        [Test]
        public void 콤보를_채워_터뜨리면_탑_뒤에_무지갯빛이_나고_이을수록_는다()
        {
            int Lit(Stage s)
            {
                int count = 0;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (r.sharedMaterial != s.View.Look.RainbowRays && r.sharedMaterial != s.View.Look.RainbowRing) continue;
                    count++;
                    //  카메라가 없으면 +z를 본다.
                    var off = r.transform.position - s.View.Mine.Root.position;
                    Assert.IsTrue(off.z > 1f || off.y < 0.2f, "탑 뒤나 바닥에서만 난다");
                }
                return count;
            }
            int last = 0;
            foreach (int combo in new[] { 4, 10, 17 })
            {
                using var s = new Stage();
                Mega(s, combo);
                s.Run(0.15f);
                Assert.AreEqual(0, Lit(s), "터지기 전");
                s.Run(0.4f);
                int lit = Lit(s);
                Assert.Greater(lit, last, $"콤보 {combo}");
                last = lit;
                s.Run(0.6f);
                Assert.AreEqual(0, Lit(s), "금방 걷힌다");
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 큰_장독과_한_층은_무지갯빛이_없다(bool big)
        {
            using var s = new Stage();
            var me = s.State.Me;
            if (big)
            {
                me.Idx = 20;
                me.BigHp = 1;
                me.Combo = 18;
                s.Run(0.5f);
            }
            s.Strike(me, true);
            s.Run(0.3f);
            Assert.AreEqual(1, s.Count(big ? BrickJarHappening.BigBreak : BrickJarHappening.Break), "준비");
            var look = s.View.Look;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                Assert.IsFalse(r.sharedMaterial == look.RainbowRays || r.sharedMaterial == look.RainbowRing || r.sharedMaterial == look.HueRing);
        }

        [TestCase(0, 4)]
        [TestCase(5, 5)]
        [TestCase(11, 6)]
        [TestCase(30, 6)]
        public void 망치에는_모아야_할_만큼만_별이_보인다(int combo, int stars)
        {
            using var s = new Stage();
            s.State.Me.Combo = combo;
            s.State.Me.FuseUntilTick = 100000;
            s.Run(0.1f);
            Assert.AreEqual(stars, s.View.Mine.Maul.StarsShown);
        }

        [Test]
        public void 별은_몇_개든_서로_안_겹치고_쇠테_사이에_있다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            me.FuseUntilTick = 100000;
            foreach (int combo in new[] { 1, 5, 11 })
            {
                me.Combo = combo;
                s.Run(0.1f);
                var at = new List<Vector3>();
                foreach (var t in s.View.Mine.Root.GetComponentsInChildren<Transform>()) if (t.name == "ChargeStar") at.Add(t.localPosition);
                Assert.AreEqual(BrickConfig.StarsAt(combo), at.Count);
                for (int i = 0; i < at.Count; i++)
                {
                    Assert.Less(Mathf.Abs(at[i].x), 0.25f, "쇠테(0.30) 안쪽");
                    for (int k = 0; k < i; k++) Assert.Greater(Vector3.Distance(at[i], at[k]), 0.14f, $"콤보 {combo}: {k}와 {i}");
                }
            }
        }

        [Test]
        public void 터뜨릴_때마다_쇠테가_늘고_터지기_전에는_그대로다가_식으면_튕겨_나간다()
        {
            using var s = new Stage();
            Assert.AreEqual(0, s.View.Mine.Maul.Bands);
            Mega(s, 4);
            s.Run(0.12f);
            Assert.AreEqual(0, s.View.Mine.Maul.Bands, "아직 쾅 전");
            s.Run(0.2f);
            Assert.AreEqual(2, s.View.Mine.Maul.Bands);
            Mega(s, 10);
            s.Run(0.5f);
            Assert.AreEqual(4, s.View.Mine.Maul.Bands);
            Mega(s, 17);
            s.Run(0.5f);
            Assert.AreEqual(4, s.View.Mine.Maul.Bands, "더는 안 는다");
            s.State.Me.FuseUntilTick = 100000;
            s.Run(6f);
            int before = s.View.Pieces.ShardsAlive;
            s.State.Me.FuseUntilTick = (long)s.Tick;
            s.Run(0.1f);
            Assert.AreEqual(0, s.View.Mine.Maul.Bands);
            Assert.AreEqual(before + 4, s.View.Pieces.ShardsAlive, "쇠테 넷이 날아간다");
        }

        [Test]
        public void 터뜨리며_다_깨도_쇠테는_남는다()
        {
            using var s = new Stage();
            Mega(s, 10);
            s.Run(0.5f);
            Assert.AreEqual(4, s.View.Mine.Maul.Bands);
            s.State.Me.Idx = BrickConfig.Height - 2;
            Mega(s, 17);
            Assert.IsTrue(s.State.Me.Done, "준비");
            s.Run(0.1f);
            Assert.AreEqual(4, s.View.Mine.Maul.Bands, "쾅 전");
            s.Run(3f);
            Assert.AreEqual(4, s.View.Mine.Maul.Bands, "다 깬 뒤");
        }

        [Test]
        public void 다_찬_망치는_깨질_층만_달아오르게_한다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            foreach (var (combo, floors) in new[] { (4, 2), (10, 4), (17, 6) })
            {
                me.Combo = combo;
                me.Charge = BrickConfig.StarsAt(combo);
                me.FuseUntilTick = 100000;
                s.Run(0.6f);
                Assert.AreEqual(floors, s.View.Mine.Tower.Glowing, $"콤보 {combo}");
                me.Combo = me.Charge = 0;
                s.Run(0.1f);
                Assert.AreEqual(0, s.View.Mine.Tower.Glowing);
            }
        }

        [Test]
        public void 터진_조각은_잠깐_느려졌다_풀리고_탑은_안_느려진다()
        {
            using var s = new Stage();
            Mega(s, 17);
            s.Run(BrickJarTiming.BoomAt(3) + 0.14f);
            Assert.IsTrue(s.View.Pieces.Slowed);
            s.Run(0.2f);
            Assert.IsFalse(s.View.Pieces.Slowed, "금방 풀린다");
            s.Run(0.2f);
            Assert.AreEqual(0f, s.View.Mine.Tower.Drop, 0.01f, "탑은 제때 내려앉는다");
        }

        [Test]
        public void 식기_직전에만_촉박하고_세_번_똑딱인다()
        {
            using var s = new Stage();
            int ticks = 0;
            s.View.Sounded += (sfx, _, _) => { if (sfx == BrickWallSfx.Clock) ticks++; };
            var me = s.State.Me;
            s.Strike(me, true);
            s.Run(BrickConfig.FuseTicks(1) * BrickConfig.TickSeconds - 0.6f);
            Assert.AreEqual(0, ticks, "넉넉할 때는 조용하다");
            s.Run(0.7f);
            Assert.AreEqual(3, ticks);
            s.Run(1f);
            Assert.AreEqual(3, ticks, "식은 뒤엔 안 운다");
        }

        [Test]
        public void 틱이_조금_되감겨도_똑딱_소리를_되풀이하지_않는다()
        {
            using var s = new Stage();
            int ticks = 0;
            s.View.Sounded += (sfx, _, _) => { if (sfx == BrickWallSfx.Clock) ticks++; };
            s.Strike(s.State.Me, true);
            s.Run(BrickConfig.FuseTicks(1) * BrickConfig.TickSeconds - 0.2f);
            Assert.AreEqual(2, ticks);
            s.Tick -= 12;
            s.Run(0.6f);
            Assert.AreEqual(3, ticks);
        }

        [Test]
        public void 촉박한_가장자리는_주황이고_막판의_검붉은색과_다르다()
        {
            Assert.AreEqual(BrickWallAlive.RushColor, BrickWallAlive.EdgeColor(0.1f, 0.5f));
            Assert.AreEqual(BrickWallAlive.VignetteColor, BrickWallAlive.EdgeColor(0.4f, 0f));
            Color.RGBToHSV(BrickWallAlive.RushColor, out float hue, out _, out _);
            Assert.That(hue * 360f, Is.InRange(18f, 40f), "빨강(답 색)으로 읽히면 안 된다");
        }

        private sealed class CountingHaptics : IHaptics
        {
            public readonly List<HapticPulse> Pulses = new List<HapticPulse>();
            public void Play(HapticPulse pulse) => Pulses.Add(pulse);
        }

        [Test]
        public void 여러_층을_터뜨리면_진동이_한_번_울리고_정리한_뒤엔_안_울린다()
        {
            using var s = new Stage();
            var hands = new CountingHaptics();
            var haptics = new BrickJarHaptics(s.View, hands);
            haptics.Start();
            Mega(s, 10);
            s.Run(1f);
            Assert.AreEqual(new[] { HapticPulse.Heavy }, hands.Pulses);
            haptics.Dispose();
            Mega(s, 17);
            s.Run(1f);
            Assert.AreEqual(1, hands.Pulses.Count);
        }

        [Test]
        public void 남은_초는_안_식는_때와_식은_뒤에_무한대다()
        {
            var p = new BrickPlayer { Combo = 3, FuseUntilTick = 100, LastTick = 50 };
            Assert.AreEqual(1f, BrickJarRead.FuseSeconds(p, 50), 1e-4f);
            Assert.AreEqual(1f, BrickJarRead.Rush(BrickJarRead.FuseSeconds(p, 100)), 1e-4f);
            Assert.AreEqual(0f, BrickJarRead.Rush(BrickJarRead.FuseSeconds(p, 102)), "이미 식었다");
            p.FuseUntilTick = -1;
            Assert.AreEqual(0f, BrickJarRead.Rush(BrickJarRead.FuseSeconds(p, 50)), "큰 장독 앞");
            Assert.AreEqual(0f, BrickWallAlive.RushAlpha(0, 1f), "처음 터뜨리기 전에는 가장자리가 안 물든다");
            Assert.Greater(BrickWallAlive.RushAlpha(3, 1f), BrickWallAlive.RushAlpha(1, 1f));
        }

        [Test]
        public void 진동은_내가_크게_터뜨릴_때만()
        {
            HapticPulse Of(BrickJarHappening kind, bool mine, int tier) => BrickJarHaptics.PulseOf(new BrickJarEvent { Kind = kind, Mine = mine, Tier = tier });
            Assert.AreEqual(HapticPulse.Medium, Of(BrickJarHappening.Break, true, 1));
            Assert.AreEqual(HapticPulse.Heavy, Of(BrickJarHappening.Break, true, 2));
            Assert.AreEqual(HapticPulse.Heavy, Of(BrickJarHappening.BigBreak, true, 0));
            Assert.AreEqual(HapticPulse.None, Of(BrickJarHappening.Break, true, 0), "한 층");
            Assert.AreEqual(HapticPulse.None, Of(BrickJarHappening.Break, false, 3), "남의 것");
            Assert.AreEqual(4, IOSHaptics.NativeCode(HapticPulse.Heavy));
        }

        [Test]
        public void 장면이_먼저_사라져도_Dispose가_끝까지_정리한다()
        {
            //  판을 나갈 때 유니티가 그림을 먼저 지우고 컨테이너가 나중에 정리한다. 여기서 예외가 나면 뒤에 정리할 것들이 통째로 남는다.
            var before = new HashSet<GameObject>(UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects());
            var s = new Stage(4);
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                if (!before.Contains(go)) Object.DestroyImmediate(go);
            Assert.IsTrue(s.View.SeatOf("me").Root == null, "양성 대조: 그림이 먼저 사라졌다");
            Assert.DoesNotThrow(() => s.Dispose());
        }

        private static int Count(string name)
        {
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == name) n++;
            return n;
        }

        [Test]
        public void 입장_예시는_켜져_있을_때만_그리고_실제_상태를_건드리지_않는다()
        {
            using var s = new Stage();
            var lesson = new BrickJarLesson(s.State, s.View);
            try
            {
                lesson.Refresh(1f, Dt, false);
                Assert.IsNull(lesson.Image, "꺼져 있으면 만들지도 않는다");
                bool broke = false;
                for (int i = 0; i < 200; i++)
                {
                    lesson.Refresh(1f + i * Dt, Dt, true);
                    if (lesson.Seat != null && lesson.Seat.Tower.Floor > 0) broke = true;
                }
                Assert.IsNotNull(lesson.Image);
                Assert.AreEqual(3, lesson.Seat.Tower.WordCount);
                Assert.IsTrue(broke, "치는 모습이 나온다");
                Assert.AreEqual(0, s.State.Me.Idx);
                Assert.AreEqual(0, s.Events.Count, "예시의 깨짐은 판의 일이 아니다");
            }
            finally
            {
                lesson.Dispose();
            }
        }

        [TestCase(2, 0, 20f / 9f)] [TestCase(4, 1, 16f / 9f)] [TestCase(8, 5, 20f / 9f)]
        [TestCase(8, 2, 9f / 16f)] [TestCase(4, 3, 9f / 20f)]
        public void 좌우_작은_장독과_앞_장독이_가로와_세로_화면에_다_들어온다(int n, int seat, float aspect)
        {
            using var s = new Stage(n, seat);
            var go = new GameObject("TestCam");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.aspect = aspect;
                cam.fieldOfView = BrickWallCameraPose.FieldOfViewFor(aspect, 0f, 0f);
                BrickWallCameraPose.Place(seat, n, Vector2.zero, 0f, 0f, out var pos, out var rot);
                cam.transform.SetPositionAndRotation(pos, rot);
                var right = cam.transform.right * BrickJarShape.SmallRadius;
                var left = cam.WorldToViewportPoint(s.View.Mine.Tower.SmallJarAt(0) - right);
                var far = cam.WorldToViewportPoint(s.View.Mine.Tower.SmallJarAt(1) + right);
                foreach (var v in new[] { left, far })
                {
                    Assert.Greater(v.z, 0f);
                    Assert.That(v.x, Is.InRange(0.01f, 0.99f));
                    Assert.That(v.y, Is.InRange(0.05f, 0.95f));
                }
                Assert.Less(left.x, 0.5f, "0번이 왼쪽");
                Assert.Greater(far.x, 0.5f, "1번이 오른쪽");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>틀린 뒤 다시 낸 문제의 정답 쪽이 처음과 뒤바뀌는 판을 고른다.</summary>
        private static bool AnswerFlips(BrickMatch match) =>
            match.Sequence.At(0, 0).Answer != match.Sequence.At(0, 1).Answer && match.Sequence.At(0, 0).Ink != match.Sequence.At(0, 1).Ink;

        // 한 번 틀리면 문제가 바뀐다. 그 뒤 맞힌 작은 장독은 깨지고, 반대쪽이 무쇠로 튕겨야 한다.
        [Test]
        public void 틀린_뒤_맞히면_내가_친_쪽이_깨지고_반대쪽이_무쇠다()
        {
            int tried = 0;
            for (uint seed = 1; seed < 40 && tried < 3; seed++)
            {
                var probe = new BrickMatch(seed);
                if (!AnswerFlips(probe)) continue;
                tried++;
                using var s = new Stage(2, 0, seed);
                s.Strike(s.State.Me, false);
                s.Run(BrickJarTiming.Stun + 0.6f);
                Assert.AreEqual(BrickStrikeResult.Hit, s.Strike(s.State.Me, true), "준비");
                s.Run(BrickJarTiming.Hit + 0.04f);
                int right = probe.Sequence.At(0, 1).Answer, iron = 0;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (r.name != "Shard" || r.sharedMaterial != s.View.Look.Iron) continue;
                    iron++;
                    float x = s.View.Mine.Root.InverseTransformPoint(r.transform.position).x;
                    Assert.AreEqual(BrickJarShape.Side(1 - right), (int)Mathf.Sign(x), $"씨앗 {seed}");
                }
                Assert.AreEqual(1, iron, $"씨앗 {seed}");
            }
            Assert.AreEqual(3, tried, "양성 대조");
        }

        // 새 문제가 눈에 보이기 전에 댄 손가락은 그 문제에 답하지 못한다.
        [Test]
        public void 새_문제가_보일_때만_답을_받는다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            Assert.IsTrue(s.View.Mine.Asks(me));
            s.Strike(me, true);
            Assert.IsFalse(s.View.Mine.Asks(me), "앞 장독이 아직 서 있다");
            s.Run(0.12f);
            Assert.IsTrue(s.View.Mine.Asks(me));
            s.Strike(me, false);
            s.Run(0.3f);
            Assert.IsFalse(s.View.Mine.Asks(me), "기절해서 앞 문제의 정답을 보고 있다");
            s.Run(BrickJarTiming.Stun);
            Assert.IsTrue(s.View.Mine.Asks(me), "풀리면 새 문제");
        }

        //  깨는 재미는 남기되 다음 문제를 붙잡지 않는다 — 길어지면 판의 맥이 끊긴다.
        [TestCase(4, 0.32f)]
        [TestCase(10, 0.34f)]
        [TestCase(17, 0.36f)]
        public void 여러_층을_터뜨려도_다음_글자가_금방_내려앉는다(int combo, float most)
        {
            using var s = new Stage();
            Mega(s, combo);
            s.Run(most + Dt);
            var tower = s.View.Mine.Tower;
            Assert.AreEqual(s.State.Me.Idx, tower.Floor);
            Assert.AreEqual(0f, tower.Drop, $"{most:0.00}초 뒤에도 떠 있다");
            Assert.IsTrue(s.View.Mine.Asks(s.State.Me));
        }

        //  빨라진 만큼 읽을 시간이 늘면 콤보 잇기가 쉬워진다. 글자가 내려앉을 때 남은 덤은 0.48~0.56초 걸리던 때와 같아야 한다.
        [TestCase(4, 0.04f)]
        [TestCase(10, 0f)]
        [TestCase(17, -0.04f)]
        [TestCase(-1, 0.37f)]
        public void 글자가_내려앉은_뒤_읽을_시간은_빨라지기_전과_같다(int combo, float spare)
        {
            using var s = new Stage();
            var me = s.State.Me;
            if (combo >= 0) Mega(s, combo);
            else
            {
                me.Idx = 20;
                me.BigHp = 1;
                me.Combo = 3;
                s.Run(0.5f);
                s.Strike(me, true);
            }
            s.Run(0.1f);
            for (int i = 0; i < 60 && (s.View.Mine.Tower.Drop > 0f || !s.View.Mine.Asks(me)); i++) s.Run(Dt);
            bool levelUp = me.FuseUntilTick - me.LastTick > BrickConfig.FuseTicks(me.Combo) + BrickConfig.LevelUpTicks;
            float extra = BrickJarRead.FuseSeconds(me, s.Tick) - BrickConfig.FuseTicks(me.Combo) * Dt - (levelUp ? BrickConfig.LevelUpTicks * Dt : 0f);
            Assert.AreEqual(spare, extra, 0.05f);
        }

        [Test]
        public void 큰_장독을_깨도_다음_글자가_금방_내려앉는다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            me.Idx = 20;
            me.BigHp = 1;
            s.Run(0.5f);
            Assert.AreEqual(BrickStrikeResult.BigBreak, s.Strike(me, true));
            s.Run(0.28f);
            Assert.AreEqual(0f, s.View.Mine.Tower.Drop);
            Assert.LessOrEqual(me.LockUntilTick, s.Tick, "보이면 바로 밀어 답할 수 있다");
            Assert.IsTrue(s.View.Mine.Tower.WordsInSight);
        }

        [Test]
        public void 여러_층을_깨는_동안에는_새_글자가_보일_때까지_답을_안_받는다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            for (int i = 0; i < BrickConfig.FullCharge; i++) { s.Strike(me, true); s.Run(0.2f); }
            Assert.AreEqual(BrickStrikeResult.Mega, s.Strike(me, true), "준비");
            s.Run(0.12f);
            Assert.IsFalse(s.View.Mine.Asks(me));
            s.Run(0.18f);
            Assert.IsTrue(s.View.Mine.Asks(me));
        }

        // 여섯 층이 빠지면 다음 글자는 화면 위 바깥에서 내려온다. 못 본 문제에 답하게 하면 안 된다.
        [TestCase(10)]
        [TestCase(17)]
        public void 높이서_내려오는_글자가_눈앞에_올_때까지_답을_안_받는다(int combo)
        {
            using var s = new Stage();
            Mega(s, combo);
            for (int i = 0; i < 60 && s.View.Mine.Tower.Drop <= 0f; i++) s.Run(Dt);
            Assert.IsTrue(s.View.Mine.Tower.WordsShown);
            Assert.Greater(s.View.Mine.Tower.Drop, 2.5f, "준비: 글자가 아직 한참 위");
            Assert.IsFalse(s.View.Mine.Asks(s.State.Me));
            for (int i = 0; i < 60 && !s.View.Mine.Asks(s.State.Me); i++) s.Run(Dt);
            Assert.Less(s.View.Mine.Tower.Drop, 1.5f);
            Assert.Greater(BrickJarRead.FuseSeconds(s.State.Me, s.Tick), BrickConfig.FuseTicks(combo + 1) * Dt - 0.1f, "그동안 식는 시간을 손해 보지 않는다");
        }

        [Test]
        public void 서버가_되돌린_콤보에는_쇠테가_날아가지_않는다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            Mega(s, 4);
            s.Run(0.5f);
            Assert.AreEqual(2, s.View.Mine.Maul.Bands, "준비");
            me.FuseUntilTick = 100000;
            s.Run(6f);
            int before = s.View.Pieces.ShardsAlive;
            me.Idx = 0;
            me.Combo = me.Charge = 3;
            s.Run(0.1f);
            Assert.AreEqual((0, before), (s.View.Mine.Maul.Bands, s.View.Pieces.ShardsAlive));
        }

        private static Stage AtBigJar(out BrickPlayer me)
        {
            var s = new Stage();
            me = s.State.Me;
            me.Idx = 20;
            me.BigHp = BrickConfig.BigHits;
            s.Run(0.5f);
            return s;
        }

        private static int CoinsOut()
        {
            int n = 0;
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)) if (f.sharedMesh != null && f.sharedMesh.name == "JarCoin") n++;
            return n;
        }

        [Test]
        public void 엽전은_칠_때_한두_개만_튀고_마지막에_몰아_쏟아진다()
        {
            using var s = AtBigJar(out var me);
            Assert.AreEqual(0, CoinsOut(), "준비");
            s.Strike(me, true);
            s.Run(0.04f);
            int first = CoinsOut();
            Assert.Greater(first, 0);
            while (me.BigHp > 2) { s.Strike(me, true); s.Run(0.12f); }
            int before = CoinsOut();
            s.Strike(me, true);
            s.Run(0.08f);
            Assert.AreEqual(1, first, "첫 대");
            Assert.AreEqual(2, CoinsOut() - before, "거의 깨졌을 때");
            before = CoinsOut();
            s.Strike(me, true);
            s.Run(BrickJarTiming.BigHush + 0.06f);
            Assert.That(CoinsOut() - before, Is.InRange(85, 95), "마지막");
        }

        [Test]
        public void 큰_장독의_마지막_한_대는_잠깐_숨을_죽였다가_터진다()
        {
            using var s = AtBigJar(out var me);
            while (me.BigHp > 1) { s.Strike(me, true); s.Run(0.12f); }
            float close = s.View.Feel.Close, spread = Spread(s);
            Assert.Greater(close, 0.5f, "준비: 다가가 있다");
            s.Strike(me, true);
            s.Run(BrickJarTiming.BigHush * 0.5f);
            Assert.AreEqual(21, me.Idx, "준비: 규칙은 이미 깼다");
            Assert.GreaterOrEqual(s.View.Feel.Close, close - 1e-3f, "숨죽이는 동안 화면이 물러나지 않는다");
            Assert.GreaterOrEqual(Spread(s), spread - 1e-3f, "숨죽이는 동안 틈이 도로 붙지 않는다");
            Assert.AreEqual(0, s.Count(BrickJarHappening.BigBreak));
            Assert.IsTrue(s.View.Mine.Tower.IsBigFront);
            s.Run(BrickJarTiming.BigHush);
            Assert.AreEqual(1, s.Count(BrickJarHappening.BigBreak));
            Assert.IsFalse(s.View.Mine.Tower.IsBigFront);
        }

        [Test]
        public void 판_도중에_그리는_것은_모두_미리_그려_둔_종류다()
        {
            var state = StateWith(2, 0, 42);
            var me = state.Me;
            me.Idx = 20;
            me.BigHp = BrickConfig.BigHits;
            var eye = new GameObject("Eye").AddComponent<CameraController>();
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(eye.transform, false);
            var fields = new UnityEditor.SerializedObject(eye);
            fields.FindProperty("mainCamera").objectReferenceValue = camera;
            fields.ApplyModifiedPropertiesWithoutUndo();
            using var view = new BrickJarView(state, eye);
            view.Start();
            double tick = 10;
            float now = 1f;
            var later = new HashSet<string>();
            void Play(float seconds)
            {
                for (float t = 0f; t < seconds; t += Dt)
                {
                    tick += 1;
                    now += Dt;
                    view.Refresh(now, Dt, tick, tick);
                    Drawn(later);
                }
            }
            void Strike(bool right)
            {
                int answer = state.Match.Sequence.At(me).Answer;
                BrickMatch.ApplyStrike(state.Match.Sequence, me, right ? answer : 1 - answer, (long)tick, (long)tick);
            }

            Play(0.2f);
            var ready = new HashSet<string>();
            foreach (var (mesh, material) in view.WarmUp.Pairs) ready.Add(KindOf(mesh, material));
            while (me.Idx == 20) { Strike(true); Play(0.12f); }
            Play(1f);
            while (me.Megas < 3) { Strike(true); Play(0.9f); }
            Strike(false);
            Play(2f);
            Object.DestroyImmediate(eye.gameObject);
            Assert.Greater(later.Count, 4, "양성 대조: 실제로 훑었다");
            later.ExceptWith(ready);
            Assert.IsEmpty(later);
        }

        //  지금 켜져 있는 장독 물건의 종류를 모은다.
        private static void Drawn(HashSet<string> into)
        {
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!f.transform.root.name.StartsWith("BrickJar") || f.sharedMesh == null) continue;
                foreach (var m in f.GetComponent<MeshRenderer>().sharedMaterials) into.Add(KindOf(f.sharedMesh, m));
            }
        }

        //  그래픽 장치가 그리는 방법을 따로 준비하는 단위: 꼭짓점 구성 + 셰이더 + 섞는 방식.
        private static string KindOf(Mesh mesh, Material m) =>
            string.Join(",", mesh.GetVertexAttributes()) + " / " + m.shader.name + " " + (m.HasProperty("_Dst") ? m.GetFloat("_Dst") : 0f) + " " + (m.HasProperty("_Cull") ? m.GetFloat("_Cull") : 0f);

        //  큰 장독 조각들이 제자리에서 벌어진 거리의 합.
        private static float Spread(Stage s)
        {
            var split = s.View.Mine.Root.Find("Stack/Big/Split");
            float sum = 0f;
            for (int i = 0; i < split.childCount; i++) sum += (split.GetChild(i).localPosition - s.View.Look.BigPieces[i].At).magnitude;
            return sum;
        }

        [Test]
        public void 엽전은_떨어질_때_도자기_소리를_안_낸다()
        {
            using var look = new BrickJarLook();
            using var fx = new BrickJarFx(look);
            var root = new GameObject("Root");
            int clacks = 0;
            fx.Clacked += (small, power) => clacks++;
            fx.Coins(root.transform, true, Vector3.up * 2f, 0, 20, 4f);
            for (int i = 0; i < 90; i++) fx.Step(Dt, null, null, false);
            Assert.AreEqual(0, clacks);
            fx.Crumbs(root.transform, Vector3.up * 2f, 0, 20, 4f);
            for (int i = 0; i < 60; i++) fx.Step(Dt, null, null, false);
            Object.DestroyImmediate(root);
            Assert.Greater(clacks, 0, "양성 대조: 도자기는 낸다");
        }

        [Test]
        public void 큰_장독은_앞쪽_조각부터_떨어지고_화면이_다가간다()
        {
            using var s = AtBigJar(out var me);
            Assert.AreEqual(0f, s.View.Feel.Close, 1e-3f);
            while (me.BigHp > 4) { s.Strike(me, true); s.Run(0.12f); }
            Assert.Greater(s.View.Feel.Close, 0.5f);
            var split = s.View.Mine.Root.Find("Stack/Big/Split");
            int gone = 0;
            for (int i = 0; i < split.childCount; i++)
            {
                if (split.GetChild(i).gameObject.activeSelf) continue;
                gone++;
                Assert.Less(s.View.Look.BigPieces[i].At.z, 0.2f, "뒤쪽 조각");
            }
            Assert.Greater(gone, 5);
            while (me.Idx == 20) { s.Strike(me, true); s.Run(0.12f); }
            s.Run(1.5f);
            Assert.AreEqual(0f, s.View.Feel.Close, 0.02f, "깨면 물러난다");
        }

        [Test]
        public void 큰_장독이_앞에_오면_앞_문제_글자가_속에_남지_않는다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            me.Idx = 19;
            s.Run(0.5f);
            Assert.Greater(WordsDrawn(s), 0, "양성 대조");
            s.Strike(me, true);
            s.Run(0.5f);
            Assert.IsTrue(s.View.Mine.Tower.IsBigFront, "준비");
            Assert.AreEqual(0, WordsDrawn(s));
        }

        private static int WordsDrawn(Stage s)
        {
            int n = 0;
            foreach (var d in s.View.Mine.Root.GetComponentsInChildren<UIDocument>())
                if (d.rootVisualElement.Q("face").style.display != DisplayStyle.None) n++;
            return n;
        }

        // 여덟 명 판: 남의 큰 장독을 조각 60개로 그리면 폰이 버티지 못한다.
        [Test]
        public void 멀쩡한_큰_장독과_남의_큰_장독은_통째로_그린다()
        {
            using var s = new Stage(3);
            var other = s.State.Match.Get("p1");
            foreach (var p in new[] { s.State.Me, other }) { p.Idx = 20; p.BigHp = BrickConfig.BigHits; }
            s.Run(0.5f);
            Assert.LessOrEqual(BigRenderers(s, "me"), 2, "아직 안 친 내 것");
            s.Strike(s.State.Me, true);
            s.Strike(other, true);
            s.Run(0.2f);
            Assert.Greater(BigRenderers(s, "me"), 30, "치면 틈이 벌어진다");
            Assert.LessOrEqual(BigRenderers(s, "p1"), 2);
        }

        private static int BigRenderers(Stage s, string id)
        {
            int n = 0;
            foreach (var r in s.View.SeatOf(id).Root.Find("Stack/Big").GetComponentsInChildren<MeshRenderer>()) if (r.enabled) n++;
            return n;
        }

        [Test]
        public void 식는_막대는_여러_층을_깬_뒤에도_바로_줄기_시작한다()
        {
            using var s = new Stage();
            var me = s.State.Me;
            for (int i = 0; i <= BrickConfig.FullCharge; i++) { s.Strike(me, true); if (i < BrickConfig.FullCharge) s.Run(0.2f); }
            Assert.AreEqual(1, me.Megas, "준비");
            Assert.AreEqual(1f, BrickJarRead.FuseLeft(me, me.LastTick), 1e-4f);
            Assert.AreEqual(0.5f, BrickJarRead.FuseLeft(me, (me.LastTick + me.FuseUntilTick) * 0.5), 1e-4f);
            Assert.AreEqual(0f, BrickJarRead.FuseLeft(me, me.FuseUntilTick), 1e-4f);
        }

        [Test]
        public void 장면이_먼저_사라져도_예시가_그림판을_남기지_않는다()
        {
            using var s = new Stage();
            var lesson = new BrickJarLesson(s.State, s.View);
            lesson.Refresh(1f, Dt, true);
            var image = lesson.Image;
            Object.DestroyImmediate(GameObject.Find("BrickJarLesson"));
            lesson.Dispose();
            Assert.IsTrue(image == null);
            Assert.IsNull(lesson.Image);
        }
    }
}
