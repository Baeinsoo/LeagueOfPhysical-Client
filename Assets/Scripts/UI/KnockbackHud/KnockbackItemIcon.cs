using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 아이템 종류 아이콘 — 바닥 3D 모델을 같은 각도로 찍어 구운 그림(<c>LOP/Knockback/Bake Item Icons</c>)을
    /// 종류별 USS 클래스 <c>kb-item-icon--{종류}</c>로 띄운다.
    /// </summary>
    public sealed class KnockbackItemIcon : VisualElement
    {
        public const string IconFolder = "Assets/UI/KnockbackHud/Icons/";
        private const string ClassPrefix = "kb-item-icon--";

        private KnockbackItemKind kind;

        public static string IconPathOf(KnockbackItemKind kind) => IconFolder + "KB_" + kind + ".png";

        public KnockbackItemIcon()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("kb-item-icon");
        }

        public KnockbackItemKind Kind
        {
            get => kind;
            set
            {
                //  HUD가 매 프레임 넣는다 — 같으면 스타일을 다시 풀지 않는다.
                if (kind == value && ClassListContains(ClassOf(kind))) return;
                RemoveFromClassList(ClassOf(kind));
                kind = value;
                AddToClassList(ClassOf(kind));
            }
        }

        private static string ClassOf(KnockbackItemKind kind) => ClassPrefix + kind.ToString().ToLowerInvariant();
    }
}
