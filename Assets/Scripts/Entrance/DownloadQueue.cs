using System;
using System.Collections.Generic;
using System.IO;

namespace LOP
{
    /// <summary>받고 있는 파일 하나.</summary>
    public interface IFileDownload
    {
        bool IsDone { get; }
        long ReceivedBytes { get; }
        /// <summary>끝났는데 받지 못했으면 이유, 받았으면 null.</summary>
        Exception Error { get; }
        void Release();
    }

    /// <summary>
    /// 파일 여러 개를 몇 개씩 나눠 받는다. 끊긴 파일은 알아서 다시 받고, 한동안 아무것도 안 올 때만 포기한다 —
    /// 앱을 잠깐 내렸다 오기만 해도 받던 것이 끊기므로, 끊길 때마다 사용자에게 묻지 않는다.
    /// </summary>
    public sealed class DownloadQueue
    {
        private const int MaxConcurrent = 3;
        private const int MaxBreaksPerFile = 5;
        private const float GiveUpSeconds = 20f;
        private const float RetryDelaySeconds = 1f;
        //  앱을 내려 둔 시간은 돌아온 첫 프레임에 한꺼번에 들어온다. 기다린 시간으로 치지 않는다.
        private const float MaxFrameSeconds = 0.5f;

        private sealed class Entry
        {
            public Func<IFileDownload> Start;
            public long Size;
            public int Breaks;
            public IFileDownload Download;
            public long SeenBytes;
        }

        private readonly Queue<Entry> waiting = new Queue<Entry>();
        private readonly List<Entry> running = new List<Entry>();
        private readonly Func<Exception, bool> isPermanent;
        private long finishedBytes;
        private float silentSeconds;
        private float retryDelay;
        private bool someAbandoned;
        private Exception lastError;

        /// <param name="isPermanent">다시 받아도 똑같이 실패할 이유인가. 그런 파일은 건너뛴다.</param>
        public DownloadQueue(IEnumerable<(Func<IFileDownload> start, long size)> files, Func<Exception, bool> isPermanent)
        {
            this.isPermanent = isPermanent;
            foreach (var (start, size) in files) waiting.Enqueue(new Entry { Start = start, Size = size });
        }

        public long ReceivedBytes { get; private set; }

        /// <summary>한 프레임 진행한다. 다 끝났으면 true, 포기하면 던진다.</summary>
        public bool Tick(float deltaSeconds)
        {
            deltaSeconds = Math.Min(deltaSeconds, MaxFrameSeconds);
            silentSeconds += deltaSeconds;
            retryDelay -= deltaSeconds;

            long runningBytes = 0;
            for (int i = running.Count - 1; i >= 0; i--)
            {
                var entry = running[i];
                if (entry.Download.IsDone)
                {
                    running.RemoveAt(i);
                    Finish(entry);
                    continue;
                }

                long bytes = entry.Download.ReceivedBytes;
                if (bytes > entry.SeenBytes) silentSeconds = 0f;
                entry.SeenBytes = bytes;
                runningBytes += bytes;
            }

            bool givingUp = silentSeconds >= GiveUpSeconds;
            while (!givingUp && retryDelay <= 0f && waiting.Count > 0 && running.Count < MaxConcurrent)
            {
                var entry = waiting.Dequeue();
                entry.SeenBytes = 0;
                entry.Download = entry.Start();
                running.Add(entry);
            }

            ReceivedBytes = finishedBytes + runningBytes;
            if (running.Count > 0) return false;
            if (waiting.Count > 0 && !givingUp) return false;
            if (waiting.Count > 0 || someAbandoned) throw new IOException("경기 파일을 받다가 끊겼다", lastError);
            return true;
        }

        private void Finish(Entry entry)
        {
            var error = entry.Download.Error;
            entry.Download.Release();
            entry.Download = null;

            if (error == null)
            {
                finishedBytes += entry.Size;
                silentSeconds = 0f;
                return;
            }
            if (isPermanent(error)) return;

            lastError = error;
            retryDelay = RetryDelaySeconds;
            //  한 바이트도 못 받은 실패는 통신이 죽은 것이라 세지 않는다 — 그건 GiveUpSeconds가 맡는다.
            if (entry.SeenBytes > 0) entry.Breaks++;
            //  나머지 파일은 마저 받아 두어야 다음 [다시 시도]가 짧다.
            if (entry.Breaks >= MaxBreaksPerFile) someAbandoned = true;
            else waiting.Enqueue(entry);
        }
    }
}
