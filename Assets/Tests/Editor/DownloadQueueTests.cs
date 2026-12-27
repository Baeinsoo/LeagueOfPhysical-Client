using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>파일 여러 개 받기 — 끊긴 파일은 알아서 다시 받고, 한동안 아무것도 안 올 때만 포기한다.</summary>
    public class DownloadQueueTests
    {
        private const float Frame = 0.1f;

        private sealed class FakeDownload : IFileDownload
        {
            public bool IsDone { get; private set; }
            public long ReceivedBytes { get; private set; }
            public Exception Error { get; private set; }
            public bool Released { get; private set; }

            public void Receive(long bytes) => ReceivedBytes += bytes;
            public void Finish() => IsDone = true;
            public void Break(Exception e = null) { IsDone = true; Error = e ?? new IOException("끊김"); }
            public void Release() => Released = true;
        }

        private List<(int file, FakeDownload download)> started;

        [SetUp]
        public void SetUp() => started = new List<(int, FakeDownload)>();

        private DownloadQueue Queue(int count, Func<Exception, bool> isPermanent = null)
            => new DownloadQueue(Enumerable.Range(0, count).Select(i => ((Func<IFileDownload>)(() =>
            {
                var d = new FakeDownload();
                started.Add((i, d));
                return d;
            }), 100L)), isPermanent ?? (_ => false));

        private static bool Run(DownloadQueue queue, float seconds, Action everyFrame = null)
        {
            for (float t = 0; t < seconds; t += Frame)
            {
                everyFrame?.Invoke();
                if (queue.Tick(Frame)) return true;
            }
            return false;
        }

        [Test]
        public void 한_번에_세_개씩_받고_다_받으면_끝난다()
        {
            var queue = Queue(4);
            Assert.IsFalse(queue.Tick(Frame));
            Assert.AreEqual(3, started.Count);

            started[0].download.Finish();
            Assert.IsFalse(queue.Tick(Frame));
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, started.Select(s => s.file));

            foreach (var s in started) s.download.Finish();
            Assert.IsTrue(queue.Tick(Frame));
            Assert.AreEqual(400, queue.ReceivedBytes);
            Assert.IsTrue(started.All(s => s.download.Released));
        }

        [Test]
        public void 끊긴_파일은_다른_파일이_도는_동안_알아서_다시_받는다()
        {
            var queue = Queue(5);
            queue.Tick(Frame);
            started[0].download.Break();
            started[1].download.Break();
            Run(queue, 3f, () => started[2].download.Receive(1));

            Assert.AreEqual(3, started.Count(s => !s.download.IsDone), "자리가 비면 새 파일을 시작해야 한다");
            Run(queue, 10f, () => { foreach (var s in started.ToArray()) if (!s.download.IsDone) s.download.Finish(); });
            Assert.AreEqual(500, queue.ReceivedBytes);
            CollectionAssert.IsSubsetOf(new[] { 0, 1 }, started.Skip(3).Select(s => s.file).ToArray());
        }

        [Test]
        public void 끊기자마자_바로_다시_두드리지_않는다()
        {
            var queue = Queue(1);
            queue.Tick(Frame);
            started[0].download.Break();
            queue.Tick(Frame);
            queue.Tick(Frame);
            Assert.AreEqual(1, started.Count);
            Run(queue, 1.5f);
            Assert.AreEqual(2, started.Count);
        }

        [Test]
        public void 바로바로_실패하는_끊김도_20초까지는_기다렸다가_포기한다()
        {
            var queue = Queue(1);
            void BreakAtOnce()
            {
                if (started.Count > 0 && !started[^1].download.IsDone) started[^1].download.Break();
            }
            Assert.IsFalse(Run(queue, 18f, BreakAtOnce));
            Assert.Throws<IOException>(() => Run(queue, 5f, BreakAtOnce));
        }

        [Test]
        public void 바로바로_실패하다가_통신이_돌아오면_이어서_끝난다()
        {
            var queue = Queue(3);
            Run(queue, 10f, () => { foreach (var s in started.ToArray()) if (!s.download.IsDone) s.download.Break(); });
            Assert.IsTrue(Run(queue, 5f, () => { foreach (var s in started.ToArray()) if (!s.download.IsDone) s.download.Finish(); }));
            Assert.AreEqual(300, queue.ReceivedBytes);
        }

        [Test]
        public void 느려도_오고_있으면_포기하지_않는다()
        {
            var queue = Queue(1);
            queue.Tick(Frame);
            Assert.DoesNotThrow(() => Run(queue, 120f, () => started[0].download.Receive(1)));
            Assert.AreEqual(1, started.Count);
        }

        [Test]
        public void 앱을_오래_내렸다_와도_그_시간은_치지_않는다()
        {
            var queue = Queue(1);
            queue.Tick(Frame);
            Assert.DoesNotThrow(() => queue.Tick(100f));
        }

        [Test]
        public void 포기할_때는_돌던_것이_끝나기를_기다렸다가_놓는다()
        {
            var queue = Queue(1);
            Assert.IsFalse(Run(queue, 30f), "아직 도는 것이 있다");
            started[0].download.Break();
            Assert.Throws<IOException>(() => queue.Tick(Frame));
            Assert.IsTrue(started[0].download.Released);
        }

        [Test]
        public void 받다_말기를_되풀이하는_파일은_끝없이_다시_받지_않는다()
        {
            var queue = Queue(1);
            Assert.Throws<IOException>(() => Run(queue, 300f, () =>
            {
                if (started.Count == 0 || started[^1].download.IsDone) return;
                if (started[^1].download.ReceivedBytes == 0) started[^1].download.Receive(50);
                else started[^1].download.Break();
            }));
            Assert.AreEqual(5, started.Count);
        }

        [Test]
        public void 한_파일이_자꾸_끊겨도_나머지는_다_받고_나서_포기한다()
        {
            var queue = Queue(6);
            Assert.Throws<IOException>(() => Run(queue, 120f, () =>
            {
                foreach (var (file, download) in started.ToArray())
                {
                    if (download.IsDone) continue;
                    if (file == 0 && download.ReceivedBytes > 0) download.Break();
                    else if (download.ReceivedBytes < 100) download.Receive(1);
                    else download.Finish();
                }
            }));
            Assert.AreEqual(5, started.Count(s => s.file == 0));
            Assert.AreEqual(500, queue.ReceivedBytes);
        }

        [Test]
        public void 다시_받아도_안_되는_파일은_건너뛴다()
        {
            var gone = new Exception("403");
            var queue = Queue(2, e => e == gone);
            queue.Tick(Frame);
            started[0].download.Break(gone);
            started[1].download.Finish();
            Assert.IsTrue(queue.Tick(Frame));
            Assert.AreEqual(2, started.Count);
            Assert.AreEqual(100, queue.ReceivedBytes);
        }
    }
}
