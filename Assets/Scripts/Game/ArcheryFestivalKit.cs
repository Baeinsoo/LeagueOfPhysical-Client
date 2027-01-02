using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 절벽 양궁 색종이·고리의 재질(LOP/FxParticle). 게임 씬 스코프가 잡고 있어서 재질과 셰이더가 빌드에 따라간다.
    /// </summary>
    [CreateAssetMenu(fileName = "ArcheryFestivalKit", menuName = "LOP/Archery/Festival Kit")]
    public class ArcheryFestivalKit : ScriptableObject
    {
        public Material fxSolid;
        public Material fxRing;

        public bool HasFx => fxSolid != null && fxRing != null;
    }
}
