using UnityEngine;

namespace LOP
{
    /// <summary>선수 소개 자리 — 종목마다 하나. 선수들은 가운데에서 옆으로 늘어서고, 카메라는 그 앞을 지나간다.</summary>
    public interface IMatchLineupStage
    {
        /// <summary>경기 카메라 — 소개 동안 자세만 빌린다.</summary>
        Camera Camera { get; }

        Vector3 Center { get; }

        /// <summary>선수들이 바라보는 방향(도). 카메라는 그 앞에서 마주 본다.</summary>
        float FacingYaw { get; }

        /// <summary>소개 동안의 햇빛 방향. 옆에서 비춰야 얼굴이 납작해 보이지 않는다.</summary>
        Vector3 SunAngles { get; }

        /// <summary>0 = 팀 없음, 1 = 우리 팀, 2 = 상대 팀.</summary>
        int SideOf(string entityId);
    }
}
