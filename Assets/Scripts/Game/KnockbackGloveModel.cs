using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 기본 탄의 빨간 권투 장갑 모델(아트 프리팹)을 어드레서블로 불러 들고 있는다. 판 시작 때 부르고 끝나면 놓는다.
    /// 아직 안 불러졌으면 붙이지 않는다 — 탄 그림은 그동안 예전 공 모양으로 나간다.
    /// </summary>
    public sealed class KnockbackGloveModel : IStartable, System.IDisposable
    {
        /// <summary>어드레서블 주소 = 에셋 경로.</summary>
        public const string Address = "Assets/Art/Items/KnockbackShot/KB_Glove.prefab";

        private AsyncOperationHandle<GameObject> handle;

        public void Start()
        {
            if (handle.IsValid()) return;
            handle = Addressables.LoadAssetAsync<GameObject>(Address);
            handle.Completed += h =>
            {
                if (h.Status != AsyncOperationStatus.Succeeded)
                {
                    Debug.LogWarning($"[KnockbackGloveModel] {Address} 불러오기 실패 — 탄은 공 모양으로 보인다");
                }
            };
        }

        public bool TryInstantiate(Transform parent, out GameObject go)
        {
            go = null;
            if (!handle.IsValid() || !handle.IsDone || handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
            {
                return false;
            }
            go = Object.Instantiate(handle.Result, parent, false);
            return true;
        }

        public void Dispose()
        {
            if (handle.IsValid()) Addressables.Release(handle);
        }
    }
}
