namespace LOP
{
    /// <summary>
    /// Skydive의 서버 보정 — 자세(Axis/Gliding)·스태미나가 서버 권위다.
    ///
    /// 남의 자세를 클라가 예측(외삽)하게 되면서, 그 추측이 서버와 갈리는 순간이 생긴다
    /// (입력이 바뀌었는데 아직 못 받은 경우 등). 그 어긋남을 스냅샷으로 계속 눌러 주지 않으면
    /// 위치는 맞아도 자세만 남을 수 있어, 남 몸이 실제와 다른 낙하 속도로 움직여 보인다.
    /// </summary>
    public class SkydiveServerCorrectionHandler : IServerCorrectionHandler
    {
        private readonly SkydiveWorld world;       // 같은 게임 안이므로 구체를 직접 본다

        public SkydiveServerCorrectionHandler(SkydiveWorld world)
        {
            this.world = world;
        }

        //  비교는 반드시 같은 시점끼리 한다 — 앵커 틱에 "내가 그때 예측했던" 자세 vs 서버가 그
        //  틱에 갖고 있던 자세. 지금 살아있는 값과 비교하면 클라가 앞서 달리는 리드 구간 내내
        //  시점이 어긋나 보여, 자세가 바뀔 때마다 불필요한 되돌리기가 난다.
        public bool Matches(long tick, EntitySnap snap)
        {
            //  앵커 틱 기록이 없으면(정상 경로엔 없는 엣지) 비교 불가 — 불일치로 단정하지 않고
            //  위치 판정에 맡긴다.
            if (!world.TryGetSavedPosture(tick, snap.entityId, out var predicted))
            {
                return true;
            }
            //  Gliding은 켜짐/꺼짐이 곧 다른 항력 계수라 하나라도 어긋나면 되돌린다.
            //  Axis는 연속값이라 정확히 같을 이유가 없다 — SkydiveConfig.PostureRate가 4라 한
            //  틱(0.02초)에 축이 최대 0.08만큼 움직인다. 즉 0.1은 그 한 틱치 움직임(0.08)을 약간
            //  웃도는, 대략 1.25틱만큼의 오차를 봐준다는 뜻이다 — 입력이 한 틱 어긋나 도착했을
            //  때 생기는 차이와 같은 크기라 그 정도는 "같은 자세로 향하고 있다"로 본다. config에서
            //  계산하지 않고 상수로 고정한 건, 이 값이 튜닝값이 바뀔 때마다 같이 흔들려야 할
            //  이유가 없어서다(관용도는 그 자체로 하나의 결정). 스태미나 숫자는 여기서
            //  안 본다(연속값이라 매 틱 미세하게 달라서 넣으면 거의 매 틱 되돌린다) —
            //  ApplyAuthoritative에서 덮는 것으로 충분하다.
            const float AxisTolerance = 0.1f;
            //  태풍의 눈: 기절·떠오름 끝 틱이 다르면 이동 자체가 갈린다(조작 잠김·떠오름 속도·뱉는 틱).
            //  끝 틱은 정수라 그대로 비교한다. 쉬는 틱·연출 칸은 덮기만 한다(ApplyAuthoritative).
            long predictedStun = predicted.Storm?.StunEndTick ?? 0;
            long predictedLift = predicted.Storm?.LiftEndTick ?? 0;
            return predicted.Gliding == snap.gliding
                && System.Math.Abs(predicted.Axis - snap.postureAxis) < AxisTolerance
                && predictedStun == snap.stormStunEndTick
                && predictedLift == snap.stormLiftEndTick
                //  탈진은 켜짐/꺼짐이라 바뀌는 순간에만 다르다(스태미나 값처럼 매 틱 흔들리지 않는다).
                //  재접속처럼 로컬이 모르는 탈진을 이 비교 하나로 받아 온다 — 위치가 맞으면 보정이 안 걸리기 때문.
                && predicted.Exhausted == snap.staminaExhausted
                //  이동 상태(걷기·낙하·자세). 남의 몸의 낙하→자세 전이는 슬라이더를 잡은 틱에만 일어나서,
                //  그 틱 입력이 되감기 범위 밖에 늦게 오면 예측이 영영 낙하로 남는다 — 서버 값과 다르면 되감는다.
                && MotionMatches(predicted, snap)
                && DownedMatches(predicted, snap);
        }

        //  남의 몸은 이동 상태·기절 끝 틱만 본다. 자세 축·활공은 남의 입력이 늘 늦게 와 자주 어긋나서 그걸로
        //  되감으면 매 스냅 되감는다. 이동 상태와 기절 끝 틱은 드물게 바뀌고, 놓치면 위치는 같은 채 영영 안
        //  고쳐진다(낙하→자세 전이, 제자리 엉덩방아) — 이것만 문을 연다.
        public bool MatchesRemote(long tick, EntitySnap snap)
        {
            if (!world.TryGetSavedPosture(tick, snap.entityId, out var predicted))
            {
                return true;
            }
            long predictedStun = predicted.Storm?.StunEndTick ?? 0;
            return MotionMatches(predicted, snap)
                && predictedStun == snap.stormStunEndTick
                && PendingStunHolds(tick, predicted, snap)
                && DownedMatches(predicted, snap);
        }

        //  남의 기절은 서버 값으로만 보이고, 클라는 그 사이 조작만 잠가 둔다(스펙 §8.8). 서버가 충분히 지나도 기절이 없다면
        //  예측이 틀린 것 — 되감아(ApplyAuthoritative) 잠금을 푼다. 안 그러면 서버에선 움직이는 몸이 끝 틱까지 묶여 있다.
        private static bool PendingStunHolds(long tick, in SkydiveSavedState predicted, EntitySnap snap)
            => predicted.Storm is not StormSavedState storm
               || !StormState.PendingDenied(storm.PendingStunStartTick, storm.PendingStunEndTick, tick, snap.stormStunEndTick);

        //  쓰러짐의 최종 답은 서버다(내 몸은 착지·레이저·셔터를 예측한다). 있고 없음이 다르거나 끝 틱이 다르면 예측이 갈린 것이라 되감는다.
        private static bool DownedMatches(in SkydiveSavedState predicted, EntitySnap snap)
        {
            bool serverDowned = snap.downedCause > 0;
            if (predicted.Downed.HasValue != serverDowned)
            {
                return false;
            }
            //  같은 틱의 착지·레이저·셔터는 끝 틱이 같다 — 원인까지 봐야 엉뚱한 장면·레이저 보호가 안 남는다.
            return !serverDowned
                || (predicted.Downed.Value.EndTick == snap.downedEndTick
                    && predicted.Downed.Value.Cause == (SkydiveRespawnCause)(snap.downedCause - 1));
        }

        //  와이어는 값+1이고 0은 "서버가 안 보냄"(옛 게임서버 이미지 등). 0을 걷기로 읽으면 공중에서 매 스냅
        //  되감고 걷기로 덮어 패러세일이 매번 접힌다 — 모르면 맞는 것으로 본다.
        private static bool TryReadMotion(EntitySnap snap, out SkydiveMotionState motion)
        {
            motion = (SkydiveMotionState)(snap.motionState - 1);
            return snap.motionState > 0;
        }

        private static bool MotionMatches(in SkydiveSavedState predicted, EntitySnap snap)
            => !TryReadMotion(snap, out var motion) || predicted.Motion == motion;

        public void ApplyAuthoritative(GameFramework.World.Entity entity, EntitySnap snap, float deltaTime)
        {
            var posture = entity.Get<Posture>();
            if (posture != null)
            {
                posture.Axis = snap.postureAxis;
                posture.Gliding = snap.gliding;
            }

            var motion = entity.Get<MotionState>();
            if (motion != null && TryReadMotion(snap, out var serverMotion))
            {
                motion.Value = serverMotion;
            }

            var stamina = entity.Get<Stamina>();
            if (stamina != null)
            {
                stamina.Current = snap.stamina;
                stamina.Exhausted = snap.staminaExhausted;
            }

            var storm = entity.Get<StormState>();
            if (storm != null)
            {
                storm.StunEndTick = snap.stormStunEndTick;
                storm.LiftEndTick = snap.stormLiftEndTick;
                storm.EjectX = snap.stormEjectX;
                storm.EjectZ = snap.stormEjectZ;
                storm.GullOnHeadEndTick = snap.stormGullOnHeadEndTick;
                storm.CushionReadyTick = snap.stormCushionReadyTick;
                storm.CloudReadyTick = snap.stormCloudReadyTick;
                storm.GullReadyTick = snap.stormGullReadyTick;
                storm.UpdraftReadyTick = snap.stormUpdraftReadyTick;
                storm.LastHitKind = (StormHazardKind)snap.stormLastHitKind;
                storm.LastHitTick = snap.stormLastHitTick;
                //  움직이는 물체 쉬는 시간은 와이어에 없다 — 서버가 맞힌 틱에서 되살려, 재생에서 같은 물체에 또 맞지 않게 한다(리뷰 M-2).
                if (storm.LastHitKind == StormHazardKind.MovingImpact && storm.LastHitTick >= 0)
                {
                    storm.ImpactReadyTick = System.Math.Max(storm.ImpactReadyTick,
                        storm.LastHitTick + StormHazardSystem.Ticks(MovingImpact.CooldownSeconds, deltaTime));
                }
                //  남의 몸 기절 기다림: 서버 기절이 왔으면 그쪽이 잠금을 맡고, 충분히 지나도 없으면 푼다.
                storm.ResolvePending(snap.tick, snap.stormStunEndTick);
            }

            //  예측한 레이저 쓰러짐을 서버가 부정했으면 거기서 생긴 부활 보호도 서버엔 없다 — 남기면 그동안 내 레이저 예측이 꺼진다.
            //  (서버도 레이저라면 다음 틱에 월드가 서버 끝 틱으로 보호를 다시 맞춘다.)
            var predictedDowned = entity.Get<SkydiveDowned>();
            if (predictedDowned != null && predictedDowned.Cause == SkydiveRespawnCause.Laser
                && snap.downedCause != (int)SkydiveRespawnCause.Laser + 1)
            {
                entity.Remove<SkydiveLaserGrace>();
            }

            if (snap.downedCause > 0)
            {
                var downed = entity.Get<SkydiveDowned>();
                if (downed == null)
                {
                    downed = new SkydiveDowned();
                    entity.Add(downed);
                }
                downed.StartTick = snap.downedStartTick;
                downed.EndTick = snap.downedEndTick;
                downed.Cause = (SkydiveRespawnCause)(snap.downedCause - 1);
                //  서버가 쓰러뜨린 몸은 완주가 아니다. 남의 반죽은 클라가 안 걸어 그 사이 "살아서 접지 = 완주"로 적혔을 수 있다.
                var finish = entity.Get<FinishState>();
                if (finish != null)
                {
                    finish.FinishedTick = FinishState.NotFinished;
                }
            }
            else
            {
                entity.Remove<SkydiveDowned>();
            }
            //  남의 몸을 반죽 대기로 세워 뒀는데 서버가 충분히 지나도 안 쓰러뜨렸으면 예측이 틀린 것 — 바로 푼다.
            SkydiveLandingHold.ReleaseIfServerDenied(entity, snap.tick, snap.downedCause > 0);
        }
    }
}
