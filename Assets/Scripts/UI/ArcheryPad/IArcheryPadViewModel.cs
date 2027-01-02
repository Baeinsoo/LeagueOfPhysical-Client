using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// <see cref="ArcheryPadView"/>가 보는 조작판의 모양. 활쏘기와 말 활쏘기가 같은 화면을 쓰도록
    /// 화면은 이 인터페이스만 안다.
    /// </summary>
    public interface IArcheryPadViewModel
    {
        ArcheryAimAccel.Strength AimAccel { get; }
        string AimAccelLabel { get; }
        void CycleAimAccel();
        void PollKeyboard();
        bool OverCancelButton { get; }
        float DrawRatio { get; }
        bool DrawArmed { get; }
        ArcheryPointerRouter.Role PointerDown(int pointerId, ArcheryButtonLayout.Hit hit, float screenWidthInHeights, bool onCancelButton = false);
        bool MovesButton(int pointerId);
        void PointerMove(int pointerId, Vector2 deltaFraction, bool overCancelButton);
        void PointerUp(int pointerId);
        void PointerLost(int pointerId);
        void SetMove(Vector2 stick);
        void ClearMove();
        void FeedMove();
        void AdvanceFingerClock(float unscaledDeltaSeconds);
        void Tick(float deltaSeconds);
        bool Holding { get; }
        int BowPointerId { get; }
        bool CancelActive { get; }

        Camera Camera { get; }
        bool ShowMoveStick { get; }
        /// <summary>화면 오른쪽 절반 아무 데나 누르면 활을 드나. 아니면 활 버튼만이다.</summary>
        bool RightSideDraws { get; }
        /// <summary>오른쪽에 둔 활 버튼의 옮기기 손잡이를 숨기나 — 오래 쥐는 조작에서 손잡이가 누름을 가로채지 않게.</summary>
        bool HidesBowHandle { get; }
        /// <summary>활 버튼 지름(화면 세로의 몇 배)과, 누르는 자리가 보이는 원의 몇 배인가.</summary>
        float BowDiameter { get; }
        float BowHitSlack { get; }
        float ShakeLevel { get; }
        int Score { get; }
        int ArrowsLeft { get; }
        System.Collections.Generic.IReadOnlyList<ArcheryImpactLog.Shot> Impacts { get; }
        int ImpactWave { get; }
        string PointsPrefix { get; }
        string PopupText(int points);
        bool ShowImpactPlot { get; }
        bool ShowHitPopups { get; }
        System.Collections.Generic.IReadOnlyList<ArcheryRingBand> Bands { get; }
        /// <summary>점수·남은 화살 글자를 보이나.</summary>
        bool ShowScoreboard { get; }
        bool ShowBow { get; }
        bool AimIsCalm { get; }
        /// <summary>너무 오래 버텨 많이 떨리나.</summary>
        bool AimIsTired { get; }
        bool AimVisible { get; }
        /// <summary>떨리는 만큼 벌어지는 큰 조준점을 쓰나. 아니면 작은 조준점과 당김 고리다.</summary>
        bool BigReticle { get; }
        float ReticleScale { get; }
    }
}
