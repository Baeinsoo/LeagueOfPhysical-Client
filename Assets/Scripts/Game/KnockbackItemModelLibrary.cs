using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 바닥 아이템 3D 모델(아트 프리팹)을 어드레서블로 불러 들고 있는다. 판 시작 때 모두 미리 부르고,
    /// 판 동안 들고 있다가 끝나면 놓는다. 아직 안 불러졌으면 붙이지 않는다(부르는 쪽이 다음 프레임에 다시 묻는다).
    /// </summary>
    public sealed class KnockbackItemModelLibrary : IStartable, System.IDisposable
    {
        private static readonly KnockbackItemKind[] Kinds =
        {
            KnockbackItemKind.Speed, KnockbackItemKind.Range, KnockbackItemKind.Ammo,
            KnockbackItemKind.Bomb, KnockbackItemKind.Spread, KnockbackItemKind.Shield,
            KnockbackItemKind.Glove, KnockbackItemKind.Rapid,
        };

        private readonly Dictionary<KnockbackItemKind, AsyncOperationHandle<GameObject>> handles =
            new Dictionary<KnockbackItemKind, AsyncOperationHandle<GameObject>>();

        /// <summary>어드레서블 주소 = 에셋 경로.</summary>
        public static string AddressOf(KnockbackItemKind kind) => "Assets/Art/Items/KnockbackItems/KB_" + kind + ".prefab";

        public void Start() => Preload();

        public void Preload()
        {
            foreach (var kind in Kinds)
            {
                if (handles.ContainsKey(kind)) continue;
                var handle = Addressables.LoadAssetAsync<GameObject>(AddressOf(kind));
                handles[kind] = handle;
                handle.Completed += h =>
                {
                    if (h.Status != AsyncOperationStatus.Succeeded)
                    {
                        Debug.LogWarning($"[KnockbackItemModelLibrary] {AddressOf(kind)} 불러오기 실패 — 그 아이템은 바닥 원·이름표만 보인다");
                    }
                };
            }
        }

        public bool TryInstantiate(KnockbackItemKind kind, Transform parent, out GameObject go)
        {
            go = null;
            if (handles.TryGetValue(kind, out var handle) == false || handle.IsValid() == false || handle.IsDone == false
                || handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
            {
                return false;
            }
            go = Object.Instantiate(handle.Result, parent, false);
            return true;
        }

        /// <summary>방패 프리팹이 두른 보호막 재질(KB_ShieldBubble). 아직 안 불러졌으면 null.</summary>
        public Material ShieldBubbleMaterial
        {
            get
            {
                if (handles.TryGetValue(KnockbackItemKind.Shield, out var handle) == false || handle.IsValid() == false
                    || handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
                {
                    return null;
                }
                foreach (var r in handle.Result.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name == "Bubble") return r.sharedMaterial;
                }
                return null;
            }
        }

        public void Dispose()
        {
            foreach (var handle in handles.Values)
            {
                if (handle.IsValid()) Addressables.Release(handle);
            }
            handles.Clear();
        }
    }
}
