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
                && predicted.Exhausted == snap.staminaExhausted;
        }

        /// <summary>
        /// 남의 몸 — 굴리지 않으니 자세를 스냅에서 그대로 받는다(패러세일·기울기·자세 동작이 이 값을 읽는다).
        /// 이동 상태는 와이어에 없어 접지로 추정한다: 떠 있으면 스카이다이빙으로 본다
        /// (자세를 아직 안 잡고 그냥 떨어지는 짧은 순간도 스카이다이빙 자세로 그려진다).
        /// </summary>
        public static void ApplyRemote(GameFramework.World.Entity entity, EntitySnap snap)
        {
            var posture = entity?.Get<Posture>();
            if (posture == null)
            {
                return;   // 자세 개념이 없는 게임 모드
            }
            posture.Axis = snap.postureAxis;
            posture.Gliding = snap.gliding;
            var motion = entity.Get<MotionState>();
            if (motion != null)
            {
                motion.Value = snap.grounded ? SkydiveMotionState.Walking : SkydiveMotionState.Skydiving;
            }
        }

        public void ApplyAuthoritative(GameFramework.World.Entity entity, EntitySnap snap, float deltaTime)
        {
            var posture = entity.Get<Posture>();
            if (posture != null)
            {
                posture.Axis = snap.postureAxis;
                posture.Gliding = snap.gliding;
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
            }
        }
    }
}
