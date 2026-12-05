namespace LOP
{
    /// <summary>벽 허물기(맵 24)의 개인 기록 지표. id는 저장 키에 들어가니 바꾸지 않는다.</summary>
    public static class BrickWallRecordMetrics
    {
        /// <summary>출발 틱 → 내 완주 틱. 완주했을 때만 적는다.</summary>
        public static readonly RecordMetric FinishTime =
            new RecordMetric("brickwall.v1.finishTime", "완주 시간", RecordDirection.LowerIsBetter, RecordFormat.Time, 1);

        /// <summary>서버가 확인한 맞힘이 틀림 없이 이어진 최댓값.</summary>
        public static readonly RecordMetric BestStreak =
            new RecordMetric("brickwall.v1.bestStreak", "최고 연속", RecordDirection.HigherIsBetter, RecordFormat.Count, 0);

        /// <summary>v1은 중도 나가기에서 100%로 굳은 값이 있을 수 있어 버렸다. 맞힘 ÷ (맞힘 + 틀림) × 100.</summary>
        public static readonly RecordMetric Accuracy =
            new RecordMetric("brickwall.v2.accuracy", "정확도", RecordDirection.HigherIsBetter, RecordFormat.Percent, 2);
    }
}
