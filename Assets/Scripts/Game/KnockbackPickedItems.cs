using System.Collections.Generic;

namespace LOP
{
    /// <summary>주워서 빨려 든 아이템 번호. 상태가 늦게 와 목록에 아직 남아 있어도 바닥에 다시 그리지 않게.</summary>
    public sealed class KnockbackPickedItems
    {
        private readonly HashSet<int> picked = new HashSet<int>();

        public void MarkPicked(int id) => picked.Add(id);

        public bool ShouldDraw(int id) => !picked.Contains(id);

        public void Forget(ICollection<int> listed) => picked.RemoveWhere(id => !listed.Contains(id));
    }
}
