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
    /// <summary>원격 어드레서블 번들을 기기에 받아만 둔다(메모리에 올리지 않는다). 번들마다 따로 받아 끊겨도 다 받은 것은 남는다.</summary>
    public sealed class AddressablesContentDownloader : IContentDownloader
    {
        private const float InitializeTimeoutSeconds = 30f;
        //  한 바이트도 안 오는 채로 이만큼 지나면 끊는다. 느려도 오고 있으면 끊지 않는다.
        private const int StallTimeoutSeconds = 15;
        private const int AutoRetryCount = 1;
        private const int MaxConcurrentDownloads = 3;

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
            var waiting = new Queue<(IResourceLocation location, long size)>(missing);
            var running = new List<(AsyncOperationHandle handle, long size)>();
            long finishedBytes = 0;
            Exception failure = null;
            int sleepTimeout = Screen.sleepTimeout;
            //  받는 동안 화면을 안 만지면 폰이 잠들어 다운로드가 끊긴다.
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            try
            {
                while (true)
                {
                    //  하나라도 실패하면 새로 시작하지 않는다 — 통신이 죽었을 때 파일마다 제한 시간을 기다리면 몇 분이 걸린다.
                    while (failure == null && waiting.Count > 0 && running.Count < MaxConcurrentDownloads)
                    {
                        var (location, size) = waiting.Dequeue();
                        running.Add((StartDownload(location), size));
                    }

                    long runningBytes = 0;
                    for (int i = running.Count - 1; i >= 0; i--)
                    {
                        var (handle, size) = running[i];
                        if (!handle.IsDone)
                        {
                            runningBytes += handle.GetDownloadStatus().DownloadedBytes;
                            continue;
                        }

                        if (handle.Status == AsyncOperationStatus.Succeeded)
                        {
                            finishedBytes += size;
                        }
                        else if (IsMissingOnServer(handle.OperationException))
                        {
                            Debug.LogError($"[Content] 서버에 없는 파일이라 건너뛴다: {handle.OperationException}");
                        }
                        else
                        {
                            failure ??= handle.OperationException;
                        }
                        running.RemoveAt(i);
                        Addressables.Release(handle);
                    }
                    onProgress(finishedBytes + runningBytes);

                    if (running.Count == 0 && (failure != null || waiting.Count == 0)) break;
                    await UniTask.Yield();
                }
            }
            finally
            {
                Screen.sleepTimeout = sleepTimeout;
            }

            if (failure != null) throw new IOException("경기 파일을 받다가 끊겼다", failure);
        }

        private static AsyncOperationHandle StartDownload(IResourceLocation location)
        {
            //  카탈로그에는 제한 시간이 0(끝없이 기다림)으로 들어 있다.
            if (location.Data is AssetBundleRequestOptions options)
            {
                options.Timeout = StallTimeoutSeconds;
                options.RetryCount = AutoRetryCount;
            }
            return Addressables.DownloadDependenciesAsync(new List<IResourceLocation> { location });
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
