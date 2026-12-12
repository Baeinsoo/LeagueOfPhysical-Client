using LOP.MasterData;

namespace LOP
{
    /// <summary>
    /// 이 플레이어가 탈 날개 탈것(새)의 어드레서블 주소를 룩에서 고른다.
    /// 모르는 코드·다른 칸의 품목·룩 없음(봇)은 모두 칸의 기본 새로 — 새 없이 치비만 나는 일이 없게.
    /// </summary>
    public static class WingMountResolver
    {
        public const string SlotCode = "wing_mount";
        public const string AssetKind = "mount";

        /// <summary>탈 새의 주소. 칸 자체가 표에 없을 때만 null.</summary>
        public static string AddressFor(PlayerLook look, CosmeticCatalog catalog)
        {
            CosmeticSlot slot = catalog?.SlotByCode(SlotCode);
            if (slot == null)
            {
                return null;
            }

            Cosmetic equipped = catalog.ByCode(look?.SlotOrNull(SlotCode));
            if (IsMount(equipped, slot))
            {
                return equipped.AssetKey;
            }

            Cosmetic fallback = catalog.DefaultOf(slot.Id);
            return IsMount(fallback, slot) ? fallback.AssetKey : null;
        }

        private static bool IsMount(Cosmetic item, CosmeticSlot slot) =>
            item != null && item.SlotId == slot.Id && item.AssetKind == AssetKind && string.IsNullOrEmpty(item.AssetKey) == false;
    }
}
