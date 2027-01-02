namespace LOP
{
    /// <summary>손바닥 수련(맵 27)의 개인 기록 지표. id는 저장 키에 들어가니, 문제 난이도를 바꿔 기록을 새로 시작할 때만 판 번호(v2)를 올린다.</summary>
    public static class PalmRecordMetrics
    {
        public static readonly RecordMetric FinishTime =
            new RecordMetric("palm.v2.finishTime", "완주 시간", RecordDirection.LowerIsBetter, RecordFormat.Time, 1);

        public static readonly RecordMetric BestStreak =
            new RecordMetric("palm.v2.bestStreak", "최고 연속", RecordDirection.HigherIsBetter, RecordFormat.Count, 0);

        public static readonly RecordMetric Accuracy =
            new RecordMetric("palm.v2.accuracy", "정확도", RecordDirection.HigherIsBetter, RecordFormat.Percent, 2);
    }
}
