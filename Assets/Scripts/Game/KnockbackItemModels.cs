using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 바닥 아이템 모양 — 아트 프리팹(<see cref="KnockbackItemModelLibrary"/>)을 빈 뿌리 아래 붙인다.
    /// 불러오는 중이면 뿌리만 두고, 보는 쪽이 <see cref="TryAttach"/>로 다음 프레임에 다시 붙인다.
    /// </summary>
    public static class KnockbackItemModels
    {
        /// <summary>시험 화면에서 맞춘 크기(약 0.97 m).</summary>
        public const float ModelScale = 1.08f;

        public static GameObject Build(KnockbackItemKind kind, KnockbackItemModelLibrary library, Transform parent)
        {
            var root = new GameObject($"ItemModel_{kind}");
            root.transform.SetParent(parent, false);
            TryAttach(root.transform, kind, library);
            return root;
        }

        /// <summary>아직 모델이 안 붙었으면 붙여 본다. 붙어 있거나 이번에 붙었으면 true.</summary>
        public static bool TryAttach(Transform root, KnockbackItemKind kind, KnockbackItemModelLibrary library)
        {
            if (root.childCount > 0) return true;
            if (library == null || library.TryInstantiate(kind, root, out var model) == false) return false;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * ModelScale;
            return true;
        }
    }
}
