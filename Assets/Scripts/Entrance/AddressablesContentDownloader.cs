using System;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Networking;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.Exceptions;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;

namespace LOP
{
    /// <summary>원격 어드레서블 번들을 기기에 받아만 둔다(메모리에 올리지 않는다). 번들마다 따로 받아 끊겨도 다 받은 것은 남는다.</summary>
    public sealed class AddressablesContentDownloader : IContentDownloader
    {
        private const float CatalogTimeoutSeconds = 20f;
        //  한 바이트도 안 오는 채로 이만큼 지나면 끊는다. 느려도 오고 있으면 끊지 않는다.
        private const int StallTimeoutSeconds = 15;
        private const int AutoRetryCount = 1;
        private const int MaxConcurrentDownloads = 3;

        private readonly List<(IResourceLocation location, long size)> missing = new List<(IResourceLocation, long)>();

        public async UniTask<long> GetDownloadSizeAsync()
        {
            await UpdateCatalogAsync();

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
                        else if (IsPermanentFailure(handle.OperationException))
                        {
                            Debug.LogError($"[Content] 다시 받아도 안 되는 파일이라 건너뛴다: {handle.OperationException}");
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

        /// <summary>
        /// 받을 파일 목록을 최신으로 맞춘다. 시작할 때는 기기에 있는 목록만 읽게 해 두었다(DisableCatalogUpdateOnStart) —
        /// 라이브러리가 시작하며 받다 끊기면 앱을 껐다 켜야만 다시 받을 수 있다.
        /// </summary>
        private static async UniTask UpdateCatalogAsync()
        {
            await WaitAsync(Addressables.InitializeAsync());

            var check = Addressables.CheckForCatalogUpdates(false);
            List<string> outdated;
            try
            {
                await WaitAsync(check);
                ThrowIfFailed(check);
                outdated = check.Result;
            }
            finally
            {
                if (check.IsValid()) Addressables.Release(check);
            }
            if (outdated == null || outdated.Count == 0) return;

            var update = Addressables.UpdateCatalogs(outdated, false);
            try
            {
                await WaitAsync(update);
                ThrowIfFailed(update);
            }
            finally
            {
                if (update.IsValid()) Addressables.Release(update);
            }
        }

        private static void ThrowIfFailed(AsyncOperationHandle handle)
        {
            if (handle.Status != AsyncOperationStatus.Succeeded) throw new IOException("콘텐츠 목록을 받지 못했다", handle.OperationException);
        }

        /// <summary>목록 갱신은 실패하면 끝났다고 알리지 않고 멈춰 버리는 경우가 있어(Addressables 2.9) 시간을 따로 잰다.</summary>
        private static async UniTask WaitAsync(AsyncOperationHandle handle)
        {
            float waited = 0f;
            //  끝나면 스스로 놓이는 핸들도 있어 "유효하지 않음"도 끝난 것이다.
            while (handle.IsValid() && !handle.IsDone)
            {
                if (waited > CatalogTimeoutSeconds) throw new TimeoutException("콘텐츠 목록을 제때 받지 못했다");
                await UniTask.Yield();
                //  앱을 내려 둔 시간이 한 프레임에 몰려 들어와도 기다린 것으로 치지 않는다.
                waited += Mathf.Min(Time.unscaledDeltaTime, 0.5f);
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

        /// <summary>
        /// 다시 받아도 똑같이 실패할 이유인가 — 서버에 없는 파일(S3는 403을 준다), 깨진 파일, 저장 공간 부족.
        /// 이것 때문에 입장을 막으면 게임을 아예 못 한다.
        /// </summary>
        private static bool IsPermanentFailure(Exception exception)
        {
            for (var e = exception; e != null; e = e.InnerException)
            {
                if (e is RemoteProviderException { WebRequestResult: { } request })
                {
                    return IsPermanentFailure(request.Result, request.ResponseCode, request.Error);
                }
            }
            return false;
        }

        public static bool IsPermanentFailure(UnityWebRequest.Result result, long httpStatus, string error)
            => httpStatus is 403 or 404 or 410
               || result == UnityWebRequest.Result.DataProcessingError
               || error == "Unable to write data";
    }
}
