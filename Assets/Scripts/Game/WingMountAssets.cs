using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace LOP
{
    public enum MountLoad
    {
        Loading,
        Ready,
        Failed,
    }

    /// <summary>날개 탈것 프리팹을 주소로 불러온다. 처음 물을 때 불러오기를 시작하고, 이후엔 상태만 답한다.</summary>
    public interface IWingMountAssets
    {
        MountLoad Poll(string address, out GameObject prefab);
        void ReleaseAll();
    }

    /// <summary>
    /// 어드레서블로 불러온다. 원격 번들이 멈춰 끝나지 않으면 <see cref="Timeout"/>초 뒤 실패로 본다 —
    /// 그래야 탈것 뷰가 대체 새로 넘어가고 치비가 영영 숨지 않는다.
    /// </summary>
    public class AddressablesWingMountAssets : IWingMountAssets
    {
        public const float Timeout = 10f;

        private readonly Dictionary<string, AsyncOperationHandle<GameObject>> handles = new Dictionary<string, AsyncOperationHandle<GameObject>>();
        private readonly Dictionary<string, float> startedAt = new Dictionary<string, float>();

        public MountLoad Poll(string address, out GameObject prefab)
        {
            prefab = null;
            if (handles.TryGetValue(address, out var handle) == false)
            {
                handle = Addressables.LoadAssetAsync<GameObject>(address);
                handles[address] = handle;
                startedAt[address] = Time.realtimeSinceStartup;
            }
            if (handle.IsDone == false)
            {
                return Time.realtimeSinceStartup - startedAt[address] > Timeout ? MountLoad.Failed : MountLoad.Loading;
            }
            if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
            {
                return MountLoad.Failed;
            }
            prefab = handle.Result;
            return MountLoad.Ready;
        }

        public void ReleaseAll()
        {
            foreach (var handle in handles.Values)
            {
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
            }
            handles.Clear();
            startedAt.Clear();
        }
    }
}
