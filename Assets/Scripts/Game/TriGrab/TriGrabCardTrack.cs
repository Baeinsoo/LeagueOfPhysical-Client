using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 카드 자리 묻기. 서버가 자리를 보내지 않으므로, 상태가 가진 대형 값으로 서버와 같은 식(<c>TriGrabFormation.Pos</c>)을 풀어 낸다.
    /// 그래서 보간도 샘플 기록도 없다 — 어느 시각을 물어도 같은 답이다.
    /// </summary>
    public class TriGrabCardTrack
    {
        private readonly TriGrabClientState state;

        public TriGrabCardTrack(TriGrabClientState state)
        {
            this.state = state;
        }

        /// <summary>
        /// 그 렌더 틱의 카드 자리. 사라진 틱이 지난 카드·모르는 카드·대형 값이 아직 없을 때는 false.
        /// </summary>
        public bool TryGet(int id, double renderTick, out Vector2 pos)
        {
            pos = default;
            if (state == null || renderTick >= state.GoneTickOf(id)) return false;
            return state.TryGetCard(id, out var card) && state.CardPosAt(card, renderTick, out pos);
        }
    }
}
