namespace LOP
{
    /// <summary>절벽 양궁(세트) — 누가 몇 번째 레인의 주인인가. 번호는 월드가 사수를 세울 때 정한다(<see cref="ArcheryStance.Seat"/>).</summary>
    public static class ArcheryLanes
    {
        /// <summary>그 사람의 레인 번호. 아직 아무도 안 섰으면 −1.</summary>
        public static int SeatOf(GameFramework.World.EntityRegistry registry, string id)
            => id == null ? -1 : registry.Get(id)?.Get<ArcheryStance>()?.Seat ?? -1;

        /// <summary>그 레인의 주인. 없으면 null.</summary>
        public static string OwnerOf(GameFramework.World.EntityRegistry registry, int seat)
        {
            foreach (var entity in registry.All)
            {
                if (entity.Get<ArcheryStance>()?.Seat == seat) { return entity.Id; }
            }
            return null;
        }
    }
}
