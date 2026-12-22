using NUnit.Framework;
using Fixture = LOP.Tests.SkydiveCorrectionFixture;

namespace LOP.Tests
{
    public class SkydiveServerCorrectionHandlerTests
    {
        //  헬퍼(TryGetSavedPosture)만 검사하면 "값은 맞는데 핸들러가 엉뚱하게 비교한다"를 못 잡는다.
        //  Flappy가 FlappyCorrectionFixture로 핸들러 자체를 돌리는 것과 같은 이유로, 여기서도
        //  실물 SkydiveWorld를 굴려 Matches/ApplyAuthoritative를 직접 테스트한다.

        [Test]
        public void 저장이_없는_틱은_비교하지_않고_통과시킨다()
        {
            //  앵커 틱 기록이 없으면 "그때 내가 뭘 예측했는지"를 모른다. 모르는 걸 불일치로
            //  단정하면 매치 시작 직후처럼 기록이 아직 없는 구간에서 매 틱 되돌리게 된다.
            var handler = Fixture.Handler(out _, out var diver);

            //  SaveState를 한 번도 부르지 않았다 → 그 틱 기록이 없다.
            Assert.IsTrue(handler.Matches(10, Fixture.Snap(diver.Id, tick: 10, postureAxis: 0.9f)));
        }

        [Test]
        public void 축_차이가_허용범위_안이면_맞는다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            diver.Get<InputBuffer>().Current = new InputCommand { Posture = 1f };
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);
            float predictedAxis = diver.Get<Posture>().Axis;   // PostureRate=4 → 0.08

            //  0.05 차이 — 한 틱치(0.08)보다도 작다.
            Assert.IsTrue(handler.Matches(0, Fixture.Snap(diver.Id, tick: 0,
                postureAxis: predictedAxis + 0.05f, gliding: false)));
        }

        [Test]
        public void 축_차이가_허용범위_밖이면_틀리다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            diver.Get<InputBuffer>().Current = new InputCommand { Posture = 1f };
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);
            float predictedAxis = diver.Get<Posture>().Axis;

            //  0.15 차이 — 허용치(0.1)를 넘는다.
            Assert.IsFalse(handler.Matches(0, Fixture.Snap(diver.Id, tick: 0,
                postureAxis: predictedAxis + 0.15f, gliding: false)));
        }

        [Test]
        public void Gliding이_다르면_축이_같아도_틀리다()
        {
            //  Gliding은 켜짐/꺼짐 자체가 다른 항력 계수라, 축이 아무리 가까워도 봐주지 않는다.
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);
            float predictedAxis = diver.Get<Posture>().Axis;   // 입력 없음 → 0

            Assert.IsFalse(handler.Matches(0, Fixture.Snap(diver.Id, tick: 0,
                postureAxis: predictedAxis, gliding: true)));   // 예측은 false, 스냅은 true
        }

        [Test]
        public void 스태미나가_많이_달라도_Matches는_틀리지_않는다()
        {
            //  스태미나는 연속값이라 넣으면 거의 매 틱 되돌린다 — Matches는 축·활공만 본다.
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);
            float predictedAxis = diver.Get<Posture>().Axis;

            Assert.IsTrue(handler.Matches(0, Fixture.Snap(diver.Id, tick: 0,
                postureAxis: predictedAxis, gliding: false, stamina: 999f)));
        }

        //  재접속하면 내 몸이 탈진 없이 새로 만들어진다. 위치·자세가 맞으면 보정이 영영 안 걸려
        //  고리가 탈진을 모르므로, 탈진(켜짐/꺼짐 — 바뀌는 순간에만 다르다)이 다르면 되감는다.
        [Test]
        public void 탈진이_다르면_틀리다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);
            float predictedAxis = diver.Get<Posture>().Axis;

            Assert.IsFalse(handler.Matches(0, Fixture.Snap(diver.Id, tick: 0,
                postureAxis: predictedAxis, gliding: false, staminaExhausted: true)));
            Assert.IsTrue(handler.Matches(0, Fixture.Snap(diver.Id, tick: 0,
                postureAxis: predictedAxis, gliding: false, staminaExhausted: false)), "양성 대조");
        }

        //  남의 몸은 입력으로 굴리는데 낙하→자세 전이는 슬라이더를 잡은 틱에만 일어난다. 그 틱 입력이
        //  늦게 와 되감기 범위 밖이면 남의 몸이 영영 낙하로 남는다 — 이동 상태가 다르면 되감고 서버 값으로 덮는다.
        [Test]
        public void 이동_상태가_다르면_틀리다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);
            var predicted = diver.Get<MotionState>().Value;
            var other = predicted == SkydiveMotionState.Skydiving ? SkydiveMotionState.Falling : SkydiveMotionState.Skydiving;

            var differ = Fixture.Snap(diver.Id, tick: 0, motion: other);
            var same = Fixture.Snap(diver.Id, tick: 0, motion: predicted);

            Assert.IsFalse(handler.Matches(0, differ));
            Assert.IsTrue(handler.Matches(0, same), "양성 대조");
        }

        [Test]
        public void ApplyAuthoritative가_이동_상태를_스냅값으로_덮는다()
        {
            var handler = Fixture.Handler(out _, out var diver);
            diver.Get<MotionState>().Value = SkydiveMotionState.Falling;
            var snap = Fixture.Snap(diver.Id, tick: Fixture.SnapTick, motion: SkydiveMotionState.Skydiving);

            handler.ApplyAuthoritative(diver, snap, Fixture.TickInterval);

            Assert.AreEqual(SkydiveMotionState.Skydiving, diver.Get<MotionState>().Value);
        }

        //  0은 "서버가 이 칸을 안 보냈다"(옛 게임서버 이미지 등). 0을 걷기로 읽으면 공중에서 매 스냅 되감고
        //  걷기로 덮어 패러세일이 매번 접힌다 — 비교도 덮기도 하지 않는다.
        [Test]
        public void 이동_상태가_안_왔으면_비교도_덮기도_안_한다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);
            var unknown = Fixture.Snap(diver.Id, tick: 0);
            unknown.motionState = 0;

            Assert.IsTrue(handler.Matches(0, unknown));
            Assert.IsTrue(handler.MatchesRemote(0, unknown));

            diver.Get<MotionState>().Value = SkydiveMotionState.Skydiving;
            handler.ApplyAuthoritative(diver, unknown, Fixture.TickInterval);
            Assert.AreEqual(SkydiveMotionState.Skydiving, diver.Get<MotionState>().Value);
        }

        [Test]
        public void 남의_몸은_이동_상태만_본다()
        {
            //  남의 자세 축·활공은 입력이 늘 늦게 와 자주 어긋난다 — 그걸로 되감으면 매 스냅 되감는다.
            //  이동 상태는 드물게 바뀌고, 놓치면 영영 안 고쳐지므로 이것만 본다.
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);
            var predicted = diver.Get<MotionState>().Value;
            var other = predicted == SkydiveMotionState.Skydiving ? SkydiveMotionState.Falling : SkydiveMotionState.Skydiving;

            Assert.IsFalse(handler.MatchesRemote(0, Fixture.Snap(diver.Id, tick: 0, motion: other)));
            Assert.IsTrue(handler.MatchesRemote(0, Fixture.Snap(diver.Id, tick: 0,
                postureAxis: 0.9f, gliding: true, motion: predicted)), "자세가 달라도 이동 상태가 같으면 통과");
        }

        [Test]
        public void ApplyAuthoritative가_자세_스태미나_탈진을_스냅값으로_덮는다()
        {
            var handler = Fixture.Handler(out _, out var diver);

            handler.ApplyAuthoritative(diver, Fixture.Snap(diver.Id, tick: Fixture.SnapTick,
                postureAxis: 0.7f, gliding: true, stamina: 42f, staminaExhausted: true), Fixture.TickInterval);

            Assert.AreEqual(0.7f, diver.Get<Posture>().Axis, 1e-4f);
            Assert.IsTrue(diver.Get<Posture>().Gliding);
            Assert.AreEqual(42f, diver.Get<Stamina>().Current, 1e-4f);
            //  탈진(활공 잠금·고리 빨강)도 스태미나와 함께 덮는다 — 재접속 등으로 로컬이 모르는 경우.
            Assert.IsTrue(diver.Get<Stamina>().Exhausted);
        }

        [Test]
        public void 컴포넌트가_없는_엔티티에는_아무_일도_안_한다()
        {
            //  Posture/Stamina를 안 붙이는 캐릭터가 같은 배치에 섞여 와도 터지면 안 된다.
            var handler = Fixture.Handler(out _, out _);
            var plain = new GameFramework.World.Entity("no-posture");

            Assert.DoesNotThrow(() => handler.ApplyAuthoritative(plain,
                Fixture.Snap("no-posture", tick: Fixture.SnapTick, postureAxis: 0.5f, gliding: true),
                Fixture.TickInterval));
        }

        //  태풍의 눈 몸개그 장애물: 기절·떠오름은 끝나는 틱으로 싣는다(ADR-0015). 서버만 맞은 경우(남의 몸 예측이
        //  빗나간 경우 등) 클라는 그 사실을 스냅샷으로만 안다 — 다르면 되감고, 서버 값으로 덮어야 한다.

        [Test]
        public void 서버만_기절했으면_틀리다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);

            var snap = Fixture.Snap(diver.Id, tick: 0);
            snap.stormStunEndTick = 70;
            Assert.IsFalse(handler.Matches(0, snap));
        }

        [Test]
        public void 남의_몸도_기절_끝_틱이_다르면_되감는다()
        {
            //  남의 엉덩방아는 남의 자세(늦게 오는 입력)로 정해진다 — 예측과 서버가 갈리고, 상대가 제자리면
            //  위치가 같아 위치 문이 안 열린다. 기절 끝 틱은 드물게 바뀌므로 이것으로 문을 연다.
            var handler = Fixture.Handler(out var world, out _, out var other);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);

            var snap = Fixture.Snap(other.Id, tick: 0);
            snap.stormStunEndTick = 70;
            Assert.IsFalse(handler.MatchesRemote(0, snap));
            Assert.IsTrue(handler.MatchesRemote(0, Fixture.Snap(other.Id, tick: 0)), "양성 대조");
        }

        //  남의 몸 기절은 서버 값으로만 보인다(스펙 §8.8). 클라는 그 사이 조작만 잠가 둔다(PendingStun) —
        //  서버가 "기절 없음"이라고 하면 잠금을 풀어야 하고, 기절을 보내면 그 값이 잠금을 맡는다.

        [Test]
        public void 남의_몸을_기다리게_했는데_서버가_기절이_없다고_하면_되감는다()
        {
            var handler = Fixture.Handler(out var world, out _, out var other);
            var s = other.Get<StormState>();
            s.PendingStunStartTick = -20;
            s.PendingStunEndTick = 70;
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);

            Assert.IsFalse(handler.MatchesRemote(0, Fixture.Snap(other.Id, tick: 0)), "기다린 지 20틱 — 서버가 아니라면 풀어야 한다");
        }

        [Test]
        public void 남의_몸_기다림이_막_시작됐으면_서버의_기절_없음은_아직_답이_아니다()
        {
            var handler = Fixture.Handler(out var world, out _, out var other);
            var s = other.Get<StormState>();
            s.PendingStunStartTick = -5;
            s.PendingStunEndTick = 70;
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);

            Assert.IsTrue(handler.MatchesRemote(0, Fixture.Snap(other.Id, tick: 0)), "서버는 몇 틱 늦게 맞을 수 있다");
        }

        [Test]
        public void 서버가_기절이_없다고_하면_남의_몸_기다림을_푼다()
        {
            var handler = Fixture.Handler(out _, out _, out var other);
            var s = other.Get<StormState>();
            s.PendingStunStartTick = 100;
            s.PendingStunEndTick = 170;

            handler.ApplyAuthoritative(other, Fixture.Snap(other.Id, tick: 115), Fixture.TickInterval);

            Assert.AreEqual(0, s.PendingStunEndTick);
            Assert.IsFalse(s.ControlLocked(116), "다시 움직인다");
        }

        [Test]
        public void 서버_기절이_오면_남의_몸_기다림은_서버_기절에_넘긴다()
        {
            var handler = Fixture.Handler(out _, out _, out var other);
            var s = other.Get<StormState>();
            s.PendingStunStartTick = 100;
            s.PendingStunEndTick = 170;
            var snap = Fixture.Snap(other.Id, tick: 103);
            snap.stormStunEndTick = 160;
            snap.stormLastHitKind = (int)StormHazardKind.StormCloud;
            snap.stormLastHitTick = 101;

            handler.ApplyAuthoritative(other, snap, Fixture.TickInterval);

            Assert.AreEqual(0, s.PendingStunEndTick, "서버 기절보다 길게 잠그지 않는다");
            Assert.AreEqual(160, s.StunEndTick, "기절 장면은 서버 값으로 보인다");
            Assert.AreEqual(StormHazardKind.StormCloud, s.LastHitKind);
        }

        [Test]
        public void 서버가_움직이는_물체에_맞혔으면_재생에서_다시_맞지_않게_쉬는_시간을_되살린다()
        {
            //  리뷰 M-2: 쉬는 시간(ImpactReadyTick)은 와이어에 없다. 서버가 더 일찍 맞힌 틱으로 되감으면 재생에서 또 맞아
            //  두 번 밀리고, 남의 몸은 서버 기절보다 긴 기다림이 남았다.
            var handler = Fixture.Handler(out _, out _, out var other);
            var snap = Fixture.Snap(other.Id, tick: 102);
            snap.stormLastHitKind = (int)StormHazardKind.MovingImpact;
            snap.stormLastHitTick = 100;

            handler.ApplyAuthoritative(other, snap, Fixture.TickInterval);

            Assert.AreEqual(100 + StormHazardSystem.Ticks(MovingImpact.CooldownSeconds, Fixture.TickInterval),
                            other.Get<StormState>().ImpactReadyTick);
        }

        [Test]
        public void 다른_것에_맞았으면_물체_쉬는_시간은_그대로다()
        {
            var handler = Fixture.Handler(out _, out _, out var other);
            var snap = Fixture.Snap(other.Id, tick: 102);
            snap.stormLastHitKind = (int)StormHazardKind.StormCloud;
            snap.stormLastHitTick = 100;

            handler.ApplyAuthoritative(other, snap, Fixture.TickInterval);

            Assert.AreEqual(0, other.Get<StormState>().ImpactReadyTick);
        }

        [Test]
        public void 기절_끝_틱이_같으면_맞는다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            diver.Get<StormState>().StunEndTick = 70;
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);

            var snap = Fixture.Snap(diver.Id, tick: 0);
            snap.stormStunEndTick = 70;
            Assert.IsTrue(handler.Matches(0, snap), "양성 대조 — 같으면 되감지 않는다");
        }

        [Test]
        public void 서버만_떠올랐으면_틀리다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);

            var snap = Fixture.Snap(diver.Id, tick: 0);
            snap.stormLiftEndTick = 110;
            Assert.IsFalse(handler.Matches(0, snap));
        }

        [Test]
        public void 서버의_몸개그_상태로_덮는다()
        {
            var handler = Fixture.Handler(out _, out var diver);
            var snap = Fixture.Snap(diver.Id, tick: 0);
            snap.stormStunEndTick = 70; snap.stormLiftEndTick = 110; snap.stormEjectX = 0.6f; snap.stormEjectZ = -0.8f;
            snap.stormGullOnHeadEndTick = 250; snap.stormCushionReadyTick = 12; snap.stormCloudReadyTick = 60;
            snap.stormGullReadyTick = 75; snap.stormUpdraftReadyTick = 260;
            snap.stormLastHitKind = (int)StormHazardKind.Updraft; snap.stormLastHitTick = 3;

            handler.ApplyAuthoritative(diver, snap, Fixture.TickInterval);

            var s = diver.Get<StormState>();
            Assert.AreEqual(70, s.StunEndTick);
            Assert.AreEqual(110, s.LiftEndTick);
            Assert.AreEqual(0.6f, s.EjectX, 1e-6f);
            Assert.AreEqual(-0.8f, s.EjectZ, 1e-6f);
            Assert.AreEqual(250, s.GullOnHeadEndTick);
            Assert.AreEqual(12, s.CushionReadyTick);
            Assert.AreEqual(60, s.CloudReadyTick);
            Assert.AreEqual(75, s.GullReadyTick);
            Assert.AreEqual(260, s.UpdraftReadyTick);
            Assert.AreEqual(StormHazardKind.Updraft, s.LastHitKind);
            Assert.AreEqual(3, s.LastHitTick);
        }

        //  쓰러짐은 서버만 정한다 — 예측과 서버의 있음/없음·끝 틱이 다르면 되감아 서버 값으로 덮는다.
        private static void Down(GameFramework.World.Entity e, long end)
            => e.Add(new SkydiveDowned { StartTick = 0, EndTick = end, Cause = SkydiveRespawnCause.Landing });

        private static EntitySnap DownedSnap(string id, long end, int cause = (int)SkydiveRespawnCause.Landing + 1)
        {
            var snap = Fixture.Snap(id, tick: 0);
            snap.downedStartTick = 0; snap.downedEndTick = end; snap.downedCause = cause;
            return snap;
        }

        [Test]
        public void 서버만_쓰러졌으면_되감는다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);

            Assert.IsFalse(handler.Matches(0, DownedSnap(diver.Id, 50)));
            Assert.IsTrue(handler.Matches(0, Fixture.Snap(diver.Id, tick: 0)), "양성 대조");
        }

        [Test]
        public void 둘_다_같은_쓰러짐이면_맞다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            Down(diver, 50);
            world.SaveState(0);

            Assert.IsTrue(handler.Matches(0, DownedSnap(diver.Id, 50)));
        }

        [Test]
        public void 서버는_풀렸는데_예측은_쓰러져_있으면_되감는다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            Down(diver, 50);
            world.SaveState(0);

            Assert.IsFalse(handler.Matches(0, Fixture.Snap(diver.Id, tick: 0)));
        }

        [Test]
        public void 끝_틱이_다르면_되감는다()
        {
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            Down(diver, 50);
            world.SaveState(0);

            Assert.IsFalse(handler.Matches(0, DownedSnap(diver.Id, 51)));
        }

        [Test]
        public void 끝_틱이_같아도_원인이_다르면_되감는다()
        {
            //  같은 틱에 착지·레이저·셔터가 갈리면 끝 틱이 같다 — 원인을 안 보면 엉뚱한 장면과 보호가 남는다.
            var handler = Fixture.Handler(out var world, out var diver);
            world.Tick(0, Fixture.TickInterval);
            Down(diver, 50);   // 예측: 착지
            world.SaveState(0);

            Assert.IsFalse(handler.Matches(0, DownedSnap(diver.Id, 50, cause: (int)SkydiveRespawnCause.Laser + 1)));
            Assert.IsTrue(handler.Matches(0, DownedSnap(diver.Id, 50, cause: (int)SkydiveRespawnCause.Landing + 1)), "양성 대조");
        }

        [Test]
        public void 서버가_예측한_레이저_쓰러짐을_부정하면_보호도_뗀다()
        {
            var handler = Fixture.Handler(out _, out var diver);
            diver.Add(new SkydiveDowned { StartTick = 0, EndTick = 50, Cause = SkydiveRespawnCause.Laser });
            diver.Add(new SkydiveLaserGrace { EndTick = 150 });

            handler.ApplyAuthoritative(diver, Fixture.Snap(diver.Id, tick: 0), Fixture.TickInterval);

            Assert.IsNull(diver.Get<SkydiveLaserGrace>(), "서버엔 없는 보호가 남으면 내 레이저 예측이 3초 동안 꺼진다");
        }

        [Test]
        public void 서버도_레이저로_쓰러뜨렸으면_보호는_남는다()
        {
            var handler = Fixture.Handler(out _, out var diver);
            diver.Add(new SkydiveDowned { StartTick = 0, EndTick = 50, Cause = SkydiveRespawnCause.Laser });
            diver.Add(new SkydiveLaserGrace { EndTick = 150 });

            handler.ApplyAuthoritative(diver, DownedSnap(diver.Id, 50, cause: (int)SkydiveRespawnCause.Laser + 1), Fixture.TickInterval);

            Assert.AreEqual(150, diver.Get<SkydiveLaserGrace>()?.EndTick);
        }

        [Test]
        public void 쓰러짐이_끝난_뒤의_보호는_서버_스냅이_와도_남는다()
        {
            //  부활한 뒤 2초는 서버도 같은 보호를 갖는다 — 쓰러짐이 없는 스냅이라고 떼면 안 된다.
            var handler = Fixture.Handler(out _, out var diver);
            diver.Add(new SkydiveLaserGrace { EndTick = 150 });

            handler.ApplyAuthoritative(diver, Fixture.Snap(diver.Id, tick: 0), Fixture.TickInterval);

            Assert.AreEqual(150, diver.Get<SkydiveLaserGrace>()?.EndTick);
        }

        [Test]
        public void 남의_몸도_쓰러짐이_다르면_되감는다()
        {
            var handler = Fixture.Handler(out var world, out _, out var other);
            world.Tick(0, Fixture.TickInterval);
            world.SaveState(0);

            Assert.IsFalse(handler.MatchesRemote(0, DownedSnap(other.Id, 50)));
            Assert.IsTrue(handler.MatchesRemote(0, Fixture.Snap(other.Id, tick: 0)), "양성 대조");
        }

        [Test]
        public void 적용하면_붙이고_원인을_읽는다()
        {
            var handler = Fixture.Handler(out _, out var diver);

            handler.ApplyAuthoritative(diver, DownedSnap(diver.Id, 77, cause: (int)SkydiveRespawnCause.Landing + 1), Fixture.TickInterval);

            var d = diver.Get<SkydiveDowned>();
            Assert.IsNotNull(d);
            Assert.AreEqual(77, d.EndTick);
            Assert.AreEqual(SkydiveRespawnCause.Landing, d.Cause);
        }

        [Test]
        public void 서버가_쓰러졌다면_내가_예측한_완주는_지운다()
        {
            //  남의 반죽은 클라가 안 건다 — 그 사이 다음 틱에 "살아서 접지 = 완주"로 적혀 남는다.
            //  서버의 쓰러진 몸은 완주가 아니다(TryBeginDown이 완주한 몸을 거른다).
            var handler = Fixture.Handler(out _, out var diver);
            if (diver.Get<FinishState>() == null) diver.Add(new FinishState());
            diver.Get<FinishState>().FinishedTick = 12;
            Assert.IsTrue(diver.Get<FinishState>().Finished, "실제로 완주로 적힌 채 시작한다");

            handler.ApplyAuthoritative(diver, DownedSnap(diver.Id, 77, cause: (int)SkydiveRespawnCause.Landing + 1), Fixture.TickInterval);

            Assert.IsFalse(diver.Get<FinishState>().Finished);
        }

        [Test]
        public void 서버가_쓰러지지_않았다면_완주는_그대로다()
        {
            var handler = Fixture.Handler(out _, out var diver);
            if (diver.Get<FinishState>() == null) diver.Add(new FinishState());
            diver.Get<FinishState>().FinishedTick = 12;

            handler.ApplyAuthoritative(diver, Fixture.Snap(diver.Id, tick: 0), Fixture.TickInterval);

            Assert.AreEqual(12, diver.Get<FinishState>().FinishedTick);
        }

        [Test]
        public void 남의_몸을_멈춰_세웠는데_서버가_충분히_지나도_안_쓰러졌다면_멈춤을_푼다()
        {
            var handler = Fixture.Handler(out _, out var diver);
            diver.Add(new SkydiveLandingHold { StartTick = 100, EndTick = 175 });

            handler.ApplyAuthoritative(diver, Fixture.Snap(diver.Id, tick: 110), Fixture.TickInterval);

            Assert.IsNull(diver.Get<SkydiveLandingHold>());
        }

        [Test]
        public void 서버_착지가_조금_늦은_스냅이면_멈춤을_둔다()
        {
            var handler = Fixture.Handler(out _, out var diver);
            diver.Add(new SkydiveLandingHold { StartTick = 100, EndTick = 175 });

            handler.ApplyAuthoritative(diver, Fixture.Snap(diver.Id, tick: 103), Fixture.TickInterval);

            Assert.IsNotNull(diver.Get<SkydiveLandingHold>());
        }

        [Test]
        public void 서버가_없다면_뗀다()
        {
            var handler = Fixture.Handler(out _, out var diver);
            Down(diver, 50);

            handler.ApplyAuthoritative(diver, Fixture.Snap(diver.Id, tick: 0), Fixture.TickInterval);

            Assert.IsNull(diver.Get<SkydiveDowned>());
        }
    }
}
