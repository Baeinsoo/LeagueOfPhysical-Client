namespace LOP.UI
{
    /// <summary>
    /// 발사 버튼의 조준 표시 상태. 버튼(UI)이 쓰고 바닥 조준선(월드)이 읽는다 — 둘이 서로를 모르게 사이에 둔다.
    /// </summary>
    public class KnockbackAimState
    {
        public KnockbackPadViewModel.AimKind Kind;
        /// <summary>끈 방향(yaw 0 = +z, 90 = +x, 도).</summary>
        public float AimYaw;
        /// <summary>자동 조준 대상의 바닥 위치(x, z).</summary>
        public UnityEngine.Vector2 TargetXZ;

        /// <summary>다음 탄이 충격파 폭탄인가. 조준선 색을 정한다.</summary>
        public bool HasBomb;

        /// <summary>다음 탄이 산탄(세 갈래)인가. 조준선을 셋으로 그린다.</summary>
        public bool HasSpread;

        /// <summary>다음 탄이 보통보다 몇 배 큰가(왕주먹). 조준선 폭에 곱한다.</summary>
        public float SizeScale = 1f;

        /// <summary>조준선 길이(m) = 내 탄 사거리. 0이면 아직 못 받은 것이라 그리지 않는다.</summary>
        public float Range;

        public void Clear() => Kind = KnockbackPadViewModel.AimKind.None;
    }
}
