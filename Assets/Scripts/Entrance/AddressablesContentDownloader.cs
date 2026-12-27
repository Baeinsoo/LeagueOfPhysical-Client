using System;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.Exceptions;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;

namespace LOP
{
    /// <summary>원격 어드레서블 번들을 기기에 받아만 둔다(메모리에 올리지 않는다). 번들마다 따로 받아 하나가 실패해도 나머지는 남는다.</summary>
    public sealed class AddressablesContentDownloader : IContentDownloader
    {
        private const float InitializeTimeoutSeconds = 30f;
        //  한 바이트도 안 오는 채로 이만큼 지나면 끊는다. 느려도 오고 있으면 끊지 않는다.
        private const int StallTimeoutSeconds = 20;
        private const int AutoRetryCount = 1;

        private readonly List<(IResourceLocation location, long size)> missing = new List<(IResourceLocation, long)>();

        public async UniTask<long> GetDownloadSizeAsync()
        {
            await WaitForInitializationAsync();

            missing.Clear();
            long total = 0;
            foreach (var bundle in CollectBundles())
            {
                //  앱에 들어 있거나 이미 받은 번들은 0이 나온다.
                long size = bundle.Data is ILocationSizeData data ? data.ComputeSize(bundle, Addressables.ResourceManager) : 0;
                if (size <= 0) continue;
                missing.Add((bundle, size));
                total += size;
            }
            return total;
        }

        public async UniTask DownloadAsync(Action<long> onProgress)
        {
            var downloads = new List<(AsyncOperationHandle handle, long size)>();
            int sleepTimeout = Screen.sleepTimeout;
            //  받는 동안 화면을 안 만지면 폰이 잠들어 다운로드가 끊긴다.
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            try
            {
                foreach (var (location, size) in missing)
                {
                    //  카탈로그에는 제한 시간이 0(끝없이 기다림)으로 들어 있다.
                    if (location.Data is AssetBundleRequestOptions options)
                    {
                        options.Timeout = StallTimeoutSeconds;
                        options.RetryCount = AutoRetryCount;
                    }
                    downloads.Add((Addressables.DownloadDependenciesAsync(new List<IResourceLocation> { location }), size));
                }

                while (true)
                {
                    long received = 0;
                    bool allDone = true;
                    foreach (var (handle, size) in downloads)
                    {
                        if (handle.IsDone)
                        {
                            if (handle.Status == AsyncOperationStatus.Succeeded) received += size;
                            continue;
                        }
                        allDone = false;
                        received += handle.GetDownloadStatus().DownloadedBytes;
                    }
                    onProgress(received);
                    if (allDone) break;
                    await UniTask.Yield();
                }

                ThrowIfRetryNeeded(downloads);
            }
            finally
            {
                Screen.sleepTimeout = sleepTimeout;
                foreach (var (handle, _) in downloads) Addressables.Release(handle);
            }
        }

        private static async UniTask WaitForInitializationAsync()
        {
            var initialization = Addressables.InitializeAsync();
            float deadline = Time.realtimeSinceStartup + InitializeTimeoutSeconds;
            //  끝나면 스스로 놓이는 핸들이라 "유효하지 않음"도 끝난 것이다.
            while (initialization.IsValid() && !initialization.IsDone)
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("콘텐츠 목록을 제때 받지 못했다");
                await UniTask.Yield();
            }
        }

        private static IEnumerable<IResourceLocation> CollectBundles()
        {
            var bundles = new Dictionary<string, IResourceLocation>();
            foreach (var locator in Addressables.ResourceLocators)
            {
                foreach (var location in locator.AllLocations)
                {
                    Add(location);
                    if (!location.HasDependencies) continue;
                    foreach (var dependency in location.Dependencies) Add(dependency);
                }
            }
            return bundles.Values;

            void Add(IResourceLocation location)
            {
                if (location.ResourceType == typeof(IAssetBundleResource)) bundles[location.InternalId] = location;
            }
        }

        private static void ThrowIfRetryNeeded(List<(AsyncOperationHandle handle, long size)> downloads)
        {
            int failed = 0;
            Exception first = null;
            foreach (var (handle, _) in downloads)
            {
                if (handle.Status == AsyncOperationStatus.Succeeded) continue;
                if (IsMissingOnServer(handle.OperationException))
                {
                    Debug.LogError($"[Content] 서버에 없는 파일이라 건너뛴다: {handle.OperationException}");
                    continue;
                }
                failed++;
                first ??= handle.OperationException;
            }
            if (failed > 0) throw new IOException($"경기 파일 {downloads.Count}개 중 {failed}개를 받지 못했다", first);
        }

        /// <summary>서버가 "그 파일은 줄 수 없다"(4xx)고 답했나. 다시 시도해도 같으므로 이것 때문에 입장을 막지 않는다. S3는 없는 파일에 403을 준다.</summary>
        public static bool IsMissingOnServer(Exception exception)
        {
            for (var e = exception; e != null; e = e.InnerException)
            {
                if (e is RemoteProviderException remote && remote.WebRequestResult != null)
                {
                    return IsMissingStatus(remote.WebRequestResult.ResponseCode);
                }
            }
            return false;
        }

        public static bool IsMissingStatus(long httpStatus) => httpStatus is 403 or 404 or 410;
    }
}
