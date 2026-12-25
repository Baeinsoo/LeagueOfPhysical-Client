namespace LOP
{
    /// <summary>손바닥 수련(맵 27)의 개인 기록 지표. id는 저장 키에 들어가니 바꾸지 않는다.</summary>
    public static class PalmRecordMetrics
    {
        public static readonly RecordMetric FinishTime =
            new RecordMetric("palm.v1.finishTime", "완주 시간", RecordDirection.LowerIsBetter, RecordFormat.Time, 1);

        public static readonly RecordMetric BestStreak =
            new RecordMetric("palm.v1.bestStreak", "최고 연속", RecordDirection.HigherIsBetter, RecordFormat.Count, 0);

        public static readonly RecordMetric Accuracy =
            new RecordMetric("palm.v1.accuracy", "정확도", RecordDirection.HigherIsBetter, RecordFormat.Percent, 2);
    }
}
