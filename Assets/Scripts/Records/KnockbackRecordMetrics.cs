namespace LOP
{
    /// <summary>넉백 개인 기록 지표(spec §5 결과 화면). id는 저장 키에 들어가니 바꾸지 않는다.</summary>
    public static class KnockbackRecordMetrics
    {
        /// <summary>서버가 "내가 떨어뜨렸다"고 적은 탈락자 수.</summary>
        public static readonly RecordMetric Kos =
            new RecordMetric("knockback.v1.kos", "내 장외", RecordDirection.HigherIsBetter, RecordFormat.Count, 0);

        /// <summary>그중 연쇄(날아간 몸이 친 것).</summary>
        public static readonly RecordMetric ChainKos =
            new RecordMetric("knockback.v1.chainKos", "연쇄 장외", RecordDirection.HigherIsBetter, RecordFormat.Count, 1);

        /// <summary>맞힘 ÷ 쏨 × 100. 판이 끝까지 갔고 한 발이라도 쐈을 때만.</summary>
        public static readonly RecordMetric Accuracy =
            new RecordMetric("knockback.v1.accuracy", "명중률", RecordDirection.HigherIsBetter, RecordFormat.Percent, 2);

        /// <summary>내 위험도의 최댓값(시안 "버틴 기록").</summary>
        public static readonly RecordMetric PeakDanger =
            new RecordMetric("knockback.v1.peakDanger", "최고 위험도", RecordDirection.HigherIsBetter, RecordFormat.Percent, 3);
    }
}
