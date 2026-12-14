using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 패러세일 캐노피 모델(아트 프리팹)을 어드레서블로 불러 들고 있는다. 판 시작 때 부르고 끝나면 놓는다.
    /// 아직 안 불러졌으면 <see cref="Prefab"/>이 null — 글라이더는 그동안 안 붙는다.
    /// </summary>
    public sealed class SkydiveGliderModel : IStartable, System.IDisposable
    {
        private AsyncOperationHandle<GameObject> handle;

        public GameObject Prefab { get; internal set; }

        public void Start()
        {
            if (handle.IsValid()) return;
            handle = Addressables.LoadAssetAsync<GameObject>(SkydiveGliderLook.Address);
            handle.Completed += h =>
            {
                if (h.Status == AsyncOperationStatus.Succeeded)
                {
                    Prefab = h.Result;
                }
                else
                {
                    Debug.LogWarning($"[SkydiveGliderModel] {SkydiveGliderLook.Address} 불러오기 실패 — 패러세일 글라이더 없이 간다");
                }
            };
        }

        public void Dispose()
        {
            Prefab = null;
            if (handle.IsValid()) Addressables.Release(handle);
        }
    }
}
