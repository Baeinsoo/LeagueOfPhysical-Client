namespace LOP
{
    /// <summary>
    /// Flappy Race의 서버 보정 — 스턴이 서버 권위다.
    ///
    /// 클라는 내 새를 직접 굴리므로 "내가 벽에 부딪혔나"도 예측한다. 그 판정이 서버와 갈리면
    /// 1.2초 얼음이 통째로 어긋나므로, 위치가 맞아도 되돌린다.
    /// (남의 새는 굴리지 않는다 — 보간으로 그리고 스턴 겉모습도 스냅에서 온다.)
    /// </summary>
    public class FlappyServerCorrectionHandler : IServerCorrectionHandler
    {
        private readonly FlappyWorld world;       // 같은 게임 안이므로 구체를 직접 본다

        public FlappyServerCorrectionHandler(FlappyWorld world)
        {
            this.world = world;
        }

        //  비교는 반드시 같은 시점끼리 한다 — 앵커 틱에 "내가 그때 예측했던" 스턴 vs 서버가 그 틱에
        //  갖고 있던 스턴. 지금 살아있는 값과 비교하면 클라가 앞서 달리는 리드 구간 내내 시점이
        //  어긋나 보여, 스턴이 걸리거나 풀릴 때마다 불필요한 되돌리기가 난다.
        public bool Matches(long tick, EntitySnap snap)
        {
            //  앵커 틱 기록이 없으면(정상 경로엔 없는 엣지) 비교 불가 — 불일치로 단정하지 않고
            //  위치 판정에 맡긴다.
            if (!world.TryGetSavedState(tick, snap.entityId, out var predicted))
            {
                return true;
            }
            //  연속 날갯짓 수는 정확히 같아야 한다 — 고비 보상이 이 수에서 나와, 하나만 달라도 고비가 서버와 다른 날갯짓에 걸린다.
            //  수가 갈리는 때(날갯짓 입력이 서버에 늦게 닿음·서버만 기절을 봄)는 대개 위치도 갈려 이것 때문에 되돌리기가 늘지 않는다.
            return StunMatches(predicted.StunRemaining, predicted.InvulnRemaining,
                               snap.stunEndTick, snap.invulnEndTick, tick)
                && DashMatches(predicted.DashRemaining, snap.dashEndTick, tick)
                && DashStacksMatch(predicted.DashCharge, snap.dashCharge)
                && predicted.FlapCombo == snap.flapCombo;
        }

        /// <summary>
        /// 쓸 수 있는 칸 수(게이지의 정수 부분)가 같나. 알갱이 판정의 경계에서 클라만 한 알 더 먹어 한 칸이
        /// 찼다고 믿으면, 버튼은 켜졌는데 눌러도 서버에서 안 나간다 — 그래서 칸 수가 갈리면 되돌린다.
        /// 칸 안의 소수점 차이는 비교하지 않는다(다음 알갱이·충전에 묻힌다).
        /// <para>다만 차이가 아주 작으면(<see cref="StackTolerance"/> 안) 칸 경계를 사이에 둬도 맞는 것으로 본다 — 다이브는 매 틱 조금씩
        /// 차서 경계를 넘는 틱마다 한 틱 몫 어긋날 수 있고, 그때마다 되돌리면 버튼·글자가 깜빡인다(재리뷰 10-23).
        /// 그 사이 버튼을 눌러 서버가 거절하면 대시 켜짐이 갈려 그쪽 비교가 되돌린다.</para>
        /// </summary>
        public static bool DashStacksMatch(float predictedCharge, float snapCharge)
        {
            return (int)predictedCharge == (int)snapCharge || System.Math.Abs(predictedCharge - snapCharge) < StackTolerance;
        }

        /// <summary>칸 경계를 사이에 둬도 같다고 볼 게이지 차이. 다이브 최고 세기의 한 틱 몫(깊은 낙하 2.2칸/초 × 0.02초 = 0.044)보다 크게.</summary>
        public const float StackTolerance = 0.05f;

        /// <summary>켜짐/꺼짐만 본다. 남은 시간의 미세한 차이는 다음 틱 시뮬이 알아서 좁힌다.</summary>
        public static bool StunMatches(float predictedStun, float predictedInvuln,
                                       long snapStunEnd, long snapInvulnEnd, long tick)
        {
            return (predictedStun > 0f) == (snapStunEnd > tick)
                && (predictedInvuln > 0f) == (snapInvulnEnd > tick);
        }

        /// <summary>
        /// 대시가 켜져 있나만 본다. 남은 시간의 미세한 차이는 다음 틱 시뮬이 좁히므로,
        /// 그것까지 비교하면 리드 구간 내내 불필요한 되돌리기가 난다(스턴과 같은 관례).
        /// </summary>
        public static bool DashMatches(float predictedDashRemaining, long snapDashEndTick, long tick)
        {
            return (predictedDashRemaining > 0f) == (snapDashEndTick > tick);
        }

        /// <summary>
        /// 안 굴리는 새(외삽·보간)의 화면용 대시 잔량. FlappyDashFx가 모든 새의 DashRemaining을
        /// 읽어 꼬리를 그리는데, 그 새들은 여기(ApplyAuthoritative)를 안 타므로 값이 비어 있었다
        /// — 시뮬 상태가 아니라 렌더 전용이라 GameEntityMessageHandler.ApplyRemoteSnapState가
        /// 직접 부른다.
        /// </summary>
        internal static void ApplyRemoteDash(FlappyDash dash, EntitySnap snap, float deltaTime)
        {
            dash.DashRemaining = FlappyTickDuration.RemainingSeconds(snap.dashEndTick, snap.tick, deltaTime);
        }

        public void ApplyAuthoritative(GameFramework.World.Entity entity, EntitySnap snap, float deltaTime)
        {
            //  스턴과 대시를 따로 확인한다 — 한쪽만 달린 엔티티가 있어도 나머지는 되돌아간다.
            //  (예전엔 스턴이 없으면 여기서 바로 나갔다.)
            var stun = entity.Get<FlappyStun>();
            if (stun != null)
            {
                //  끝나는 틱에서 남은 시간을 되계산한다. 불리언이었다면 여기서 전체 시간을 새로 채울
                //  수밖에 없어, 서버가 이미 절반쯤 지난 스턴을 처음부터 다시 시작하게 만든다.
                //  snap.tick을 기준 시점으로 쓴다 — 한 배치의 스냅은 전부 같은 틱이라고 Reconciler가
                //  보장해 주므로(위 Matches의 tick과 같은 값), 여기서 따로 받지 않아도 된다.
                //  틱 간격은 되감기를 구동하는 쪽이 넘겨 준다(러너에서 직접 꺼내면 DI에 고리가 생긴다).
                //  변환은 FlappyTickDuration 한 곳에만 있다. 여기에 따로 두면 시뮬이 끝으로 보는
                //  기준과 와이어가 세는 기준이 갈려, 클라의 새만 한 틱 더 얼어 있게 된다(실측).
                stun.StunRemaining = FlappyTickDuration.RemainingSeconds(snap.stunEndTick, snap.tick, deltaTime);
                stun.InvulnRemaining = FlappyTickDuration.RemainingSeconds(snap.invulnEndTick, snap.tick, deltaTime);
            }

            //  게이지도 서버 것으로 덮는다 — 이것이 자격의 권위다. 클라만 가득 찼다고 믿으면
            //  눌러도 안 나가는 상태가 되는데, 그 원인이 화면에 전혀 안 보인다.
            var dash = entity.Get<FlappyDash>();
            if (dash != null)
            {
                dash.DashRemaining = FlappyTickDuration.RemainingSeconds(snap.dashEndTick, snap.tick, deltaTime);
                dash.Charge = snap.dashCharge;
                dash.DiveTicks = snap.diveTicks;
            }

            //  연속 날갯짓 수도 서버 것으로 — 게이지와 짝이다. 게이지만 덮고 수를 남기면 재생이 고비를 한 번 더 지나거나 건너뛴다.
            //  개수라 끝 틱 변환(FlappyTickDuration)을 거치지 않는다.
            var combo = entity.Get<FlappyFlapCombo>();
            if (combo != null)
            {
                combo.Count = snap.flapCombo;
            }
        }
    }
}
