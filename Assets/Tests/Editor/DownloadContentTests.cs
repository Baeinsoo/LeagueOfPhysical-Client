using System;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using LOP.UI;
using NUnit.Framework;
using UnityEngine.Networking;

namespace LOP.Tests
{
    /// <summary>입장 때 경기 파일 받기 — 받을 게 없으면 지나가고, 끊기면 다시 시도로 남은 것부터 받는다.</summary>
    public class DownloadContentTests
    {
        private const long MB = 1024 * 1024;

        private sealed class FakeDownloader : IContentDownloader
        {
            public long Remaining;
            public int Downloads;
            public int SizeFailures;
            //  받기 한 번마다: (이번에 받는 바이트, 끊기나)
            public readonly Queue<(long bytes, bool fails)> Plan = new();

            public UniTask<long> GetDownloadSizeAsync()
            {
                if (SizeFailures-- > 0) throw new TimeoutException("준비 안 됨");
                return UniTask.FromResult(Remaining);
            }

            public UniTask DownloadAsync(Action<long> onProgress)
            {
                Downloads++;
                var (bytes, fails) = Plan.Dequeue();
                onProgress(bytes);
                Remaining -= bytes;
                if (fails) throw new IOException("끊김");
                return UniTask.CompletedTask;
            }
        }

        private EntranceProgress progress;
        private FakeDownloader downloader;
        private List<(long done, long total)> seen;
        private int retries;
        private IDisposable subscription;

        [SetUp]
        public void SetUp()
        {
            progress = new EntranceProgress();
            progress.Begin(6, 7, "경기장 내려받는 중");
            downloader = new FakeDownloader();
            seen = new List<(long, long)>();
            retries = 0;
            subscription = R3.ObservableSubscribeExtensions.Subscribe(progress.Step, s =>
            {
                if (s.TotalBytes > 0) seen.Add((s.DownloadedBytes, s.TotalBytes));
            });
        }

        [TearDown]
        public void TearDown()
        {
            subscription.Dispose();
            progress.Dispose();
        }

        private void Run() => new DownloadContentComponent(downloader, progress, () => { retries++; return UniTask.CompletedTask; })
            .Execute().GetAwaiter().GetResult();

        [Test]
        public void 받을_게_없으면_바로_지나간다()
        {
            Run();
            Assert.AreEqual(0, downloader.Downloads);
            Assert.AreEqual(0, retries);
            Assert.IsEmpty(seen);
        }

        [Test]
        public void 받는_동안_전체와_받은_양을_알린다()
        {
            downloader.Remaining = 27 * MB;
            downloader.Plan.Enqueue((27 * MB, false));
            Run();
            CollectionAssert.AreEqual(new[] { (0L, 27 * MB), (27 * MB, 27 * MB) }, seen);
            Assert.AreEqual(0, retries);
        }

        [Test]
        public void 끊기면_다시_시도를_기다렸다가_남은_것부터_이어_센다()
        {
            downloader.Remaining = 27 * MB;
            downloader.Plan.Enqueue((12 * MB, true));
            downloader.Plan.Enqueue((15 * MB, false));
            Run();
            Assert.AreEqual(1, retries);
            Assert.AreEqual(2, downloader.Downloads);
            CollectionAssert.AreEqual(new[] { (0L, 27 * MB), (12 * MB, 27 * MB), (27 * MB, 27 * MB) }, seen);
        }

        [Test]
        public void 크기를_못_물어봐도_다시_시도로_이어간다()
        {
            downloader.SizeFailures = 2;
            Run();
            Assert.AreEqual(2, retries);
        }

        [Test]
        public void 받는_단계는_글자와_막대가_받은_양을_따른다()
        {
            var step = new EntranceStep(6, 7, "경기장 내려받는 중", false, 12 * MB, 27 * MB);
            Assert.AreEqual("경기장 내려받는 중 · 12 / 27MB", TitleViewModel.TextOf(step));
            Assert.AreEqual(0.5f + 0.5f * 12f / 27f, TitleViewModel.RatioOf(step), 0.001f);
        }

        [Test]
        public void 일_메가가_안_되는_업데이트도_0으로_보이지_않는다()
        {
            var step = new EntranceStep(6, 7, "경기장 내려받는 중", false, 0, 300 * 1024);
            Assert.AreEqual("경기장 내려받는 중 · 0 / 1MB", TitleViewModel.TextOf(step));
        }

        [Test]
        public void 다_받아도_단계가_끝나기_전엔_가득_차_보이지_않는다()
        {
            var step = new EntranceStep(6, 7, "경기장 내려받는 중", false, 27 * MB, 27 * MB);
            Assert.AreEqual(0.99f, TitleViewModel.RatioOf(step), 0.001f);
        }

        [TestCase(UnityWebRequest.Result.ProtocolError, 403, "HTTP/1.1 403 Forbidden", true)]
        [TestCase(UnityWebRequest.Result.ProtocolError, 404, "HTTP/1.1 404 Not Found", true)]
        [TestCase(UnityWebRequest.Result.DataProcessingError, 200, "CRC", true)]
        [TestCase(UnityWebRequest.Result.ConnectionError, 200, "Unable to write data", true)]
        [TestCase(UnityWebRequest.Result.ConnectionError, 200, "Request timeout", false)]
        [TestCase(UnityWebRequest.Result.ConnectionError, 0, "Cannot connect to destination host", false)]
        [TestCase(UnityWebRequest.Result.ProtocolError, 429, "", false)]
        [TestCase(UnityWebRequest.Result.ProtocolError, 503, "", false)]
        public void 다시_받아도_안_되는_실패만_건너뛴다(UnityWebRequest.Result result, long status, string error, bool permanent)
        {
            Assert.AreEqual(permanent, AddressablesContentDownloader.IsPermanentFailure(result, status, error));
        }
    }
}
