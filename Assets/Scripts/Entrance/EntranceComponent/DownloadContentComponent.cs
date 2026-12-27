using System;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using LOP.UI;
using UnityEngine;
using VContainer;

namespace LOP
{
    /// <summary>
    /// 경기 파일을 로비에 들어가기 전에 다 받는다. 매칭 뒤에 받으면 느린 통신에서는 받는 사이 판이 끝난다
    /// (서버는 최대 30초만 기다린다). 못 받으면 "연결할 수 없습니다" 팝업의 [다시 시도]로 남은 것부터 이어 받는다.
    /// </summary>
    public class DownloadContentComponent : IEntranceComponent
    {
        public string StepLabel => "경기장 내려받는 중";

        private readonly IContentDownloader downloader;
        private readonly EntranceProgress progress;
        private readonly Func<UniTask> waitForRetry;

        [Inject]
        public DownloadContentComponent(IContentDownloader downloader, EntranceProgress progress, IWindowManager windowManager)
            : this(downloader, progress, () => windowManager.OpenModalAsync<ServerUnreachableView, bool>())
        {
        }

        /// <param name="waitForRetry">못 받았을 때 사용자가 [다시 시도]를 누를 때까지 기다린다.</param>
        public DownloadContentComponent(IContentDownloader downloader, EntranceProgress progress, Func<UniTask> waitForRetry)
        {
            this.downloader = downloader;
            this.progress = progress;
            this.waitForRetry = waitForRetry;
        }

        public async Task Execute()
        {
            long total = 0;
            while (true)
            {
                try
                {
                    long remaining = await downloader.GetDownloadSizeAsync();
                    if (remaining <= 0) return;

                    //  다시 시도해도 막대가 0부터 새로 시작하지 않게 처음 잡은 전체를 그대로 쓴다.
                    total = Math.Max(total, remaining);
                    long before = total - remaining;
                    progress.ReportDownload(before, total);
                    await downloader.DownloadAsync(bytes => progress.ReportDownload(before + bytes, total));
                    return;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Content] 경기 파일을 다 받지 못했다: {e}");
                }
                await waitForRetry();
            }
        }
    }
}
