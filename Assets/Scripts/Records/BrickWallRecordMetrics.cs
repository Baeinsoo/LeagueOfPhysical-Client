namespace LOP
{
    /// <summary>장독 와장창(맵 24)의 개인 기록 지표. id는 저장 키에 들어가니 바꾸지 않는다. v1·v2는 벽 허물기, v3·v4는 시간이 덜 촉박하던 규칙의 기록이라 잇지 않는다(정확도는 규칙이 같아 v3 그대로).</summary>
    public static class BrickWallRecordMetrics
    {
        /// <summary>출발 틱 → 내 완주 틱. 완주했을 때만 적는다.</summary>
        public static readonly RecordMetric FinishTime =
            new RecordMetric("brickwall.v5.finishTime", "완주 시간", RecordDirection.LowerIsBetter, RecordFormat.Time, 1);

        /// <summary>서버가 센 최고 콤보. 식거나 틀리면 콤보는 0부터 다시 센다.</summary>
        public static readonly RecordMetric BestCombo =
            new RecordMetric("brickwall.v5.bestCombo", "최고 콤보", RecordDirection.HigherIsBetter, RecordFormat.Count, 0);

        /// <summary>맞힘 ÷ (맞힘 + 틀림) × 100. 큰 장독 연타는 세지 않는다.</summary>
        public static readonly RecordMetric Accuracy =
            new RecordMetric("brickwall.v3.accuracy", "정확도", RecordDirection.HigherIsBetter, RecordFormat.Percent, 2);
    }
}
