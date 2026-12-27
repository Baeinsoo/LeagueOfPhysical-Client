using System.IO;
using System.Text;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 개발 빌드 폰에서 진단 로그를 파일로 남긴다 — 화면 콘솔에 잠깐 뜨고 사라지는 <c>[ReconSpike]</c>(내 새가 서버와 크게 어긋난 순간의
    /// 입력 도착·스냅 지연) 같은 경고를 나중에 꺼내 원인을 가르려고. 경고·오류 전부, <c>[ReconSpike]</c>, 판 시작·시계 맞추기, 판 중 1초마다 연결 요약(<c>[NetStat]</c>)을 적고,
    /// 실행마다 파일 하나(<c>persistentDataPath/netdiag/netdiag-날짜.log</c>), 최근 10개만 둔다.
    /// 꺼내기: iOS는 파일 앱 › 나의 iPhone › 앱 › netdiag(개발 빌드만 문서 폴더를 연다 — <c>IOSBuildPostProcess</c>),
    /// Android는 <c>adb pull /sdcard/Android/data/패키지/files/netdiag</c>.
    /// <para>로그 콜백(어느 스레드든)에서는 메모리에 모으기만 하고, 파일에는 뒤에서 1초마다 쓴다 — 경고가 매 프레임 쏟아져도
    /// 재려는 넷코드 타이밍을 파일 쓰기로 흔들지 않게. 쓰다가 실패하면(저장공간 부족 등) 조용히 그만 쓴다 — 콜백 안에서 던지면
    /// 그 예외가 다시 로그가 되어 돈다.</para>
    /// </summary>
    public sealed class NetDiagFileLog
    {
        public const string Folder = "netdiag";
        private const int KeepFiles = 10;
        //  몫을 둘로 나눈다 — 다른 경고가 쏟아져도 이 파일의 목적인 [ReconSpike] 줄이 밀려나지 않게. 둘 다 바이트로 잰다.
        private const long DefaultSpikeBudget = 2 * 1024 * 1024;
        private const long DefaultOtherBudget = 2 * 1024 * 1024;
        //  1초 요약은 몫을 따로 둔다 — 오래 켜 두어도 경고 줄 자리를 먹지 않게. 약 4시간치.
        private const long StatBudget = 2 * 1024 * 1024;
        private const string SpikeTag = "[ReconSpike]";
        private static readonly string[] KeepTags = { SpikeTag, "[ClockSettle]", "[Match]" };

        private static NetDiagFileLog current;
        private static System.Threading.Timer flushTimer;

        private readonly object gate = new object();
        private readonly StringBuilder pending = new StringBuilder();
        private readonly long spikeBudget, otherBudget;
        private StreamWriter writer;
        private long spikeUsed, otherUsed, statUsed;
        private bool spikeFullNoted, otherFullNoted, statFullNoted;
        private string lastMessage;
        private int lastRepeats;

        private NetDiagFileLog(long spikeBudget, long otherBudget)
        {
            this.spikeBudget = spikeBudget;
            this.otherBudget = otherBudget;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (UnityEngine.Application.isEditor || Debug.isDebugBuild == false || current != null)
            {
                return;   // 에디터는 콘솔로 충분하다. 배포(비개발) 빌드에는 남기지 않는다.
            }
            try
            {
                string header = $"# {UnityEngine.Application.productName} {UnityEngine.Application.version} ({UnityEngine.Application.buildGUID})" +
                                $" {SystemInfo.deviceModel} {SystemInfo.operatingSystem} 시작 {System.DateTime.Now:yyyy-MM-dd HH:mm:ss zzz} (줄 시각은 UTC)";
                current = Open(Path.Combine(UnityEngine.Application.persistentDataPath, Folder), System.DateTime.UtcNow, header);
                UnityEngine.Application.logMessageReceivedThreaded += (message, stack, type) => current?.Write(message, type, stack);
                flushTimer = new System.Threading.Timer(_ => current?.Flush(), null, 1000, 1000);
                UnityEngine.Application.quitting += () => current?.Close();
            }
            catch (System.Exception e)
            {
                current = null;
                Debug.LogWarning("[NetDiag] 진단 로그 파일을 열지 못했다: " + e.Message);
            }
        }

        /// <summary>남길 줄: 경고·오류·예외 전부, 그리고 진단 꼬리표가 붙은 줄.</summary>
        public static bool ShouldKeep(string message, LogType type)
        {
            if (type != LogType.Log)
            {
                return true;
            }
            return message != null && System.Array.Exists(KeepTags, message.StartsWith);
        }

        /// <summary>1초 요약 한 줄(<see cref="NetStatSecond"/>). 콘솔에는 내지 않고 파일에만 남긴다. 파일이 없으면(에디터·배포 빌드) 아무 일도 안 한다.</summary>
        public static void Stat(string line) => current?.WriteStat(line);

        public void WriteStat(string line)
        {
            lock (gate)
            {
                if (writer == null)
                {
                    return;
                }
                NoteRepeats();
                lastMessage = null;
                line = $"{System.DateTime.UtcNow:HH:mm:ss.fff} {line}";
                statUsed += Encoding.UTF8.GetByteCount(line) + 1;
                if (statUsed <= StatBudget)
                {
                    pending.AppendLine(line);
                }
                else if (statFullNoted == false)
                {
                    statFullNoted = true;
                    pending.AppendLine("# 1초 요약 기록 상한에 닿아 더 적지 않는다");
                }
            }
        }

        //  이름은 UTC 시각으로 짓는다(Boot) — 시간대·서머타임이 바뀌어도 이름순이 곧 시간순이다(오래된 것부터 지울 때 기댄다).
        public static string FileName(System.DateTime at) => "netdiag-" + at.ToString("yyyyMMdd-HHmmss") + ".log";

        /// <summary>가장 오래된 진단 파일부터 지워 <paramref name="keep"/>개만 남긴다. 다른 파일은 건드리지 않는다. 지우다 실패해도 던지지 않는다.</summary>
        public static void PruneOld(string dir, int keep)
        {
            try
            {
                if (Directory.Exists(dir) == false)
                {
                    return;
                }
                var files = Directory.GetFiles(dir, "netdiag-*.log");
                System.Array.Sort(files, System.StringComparer.Ordinal);   // 이름에 시각이 들어 있어 이름순 = 시간순
                for (int i = 0; i < files.Length - keep; i++)
                {
                    File.Delete(files[i]);
                }
            }
            catch (System.Exception)
            {
                //  정리만 실패한 것이다 — 기록은 계속한다.
            }
        }

        public static NetDiagFileLog Open(string dir, System.DateTime at, string header,
                                          long otherBudgetBytes = DefaultOtherBudget, long spikeBudgetBytes = DefaultSpikeBudget)
        {
            Directory.CreateDirectory(dir);
            PruneOld(dir, KeepFiles - 1);
            var log = new NetDiagFileLog(spikeBudgetBytes, otherBudgetBytes)
            {
                writer = new StreamWriter(Path.Combine(dir, FileName(at)), append: true, new UTF8Encoding(false)),
            };
            log.writer.WriteLine(header);
            log.writer.Flush();
            return log;
        }

        /// <summary>로그 한 줄을 모은다(어느 스레드든). 파일에는 <see cref="Flush"/>가 쓴다.</summary>
        public void Write(string message, LogType type, string stack = null)
        {
            if (ShouldKeep(message, type) == false)
            {
                return;
            }
            lock (gate)
            {
                if (writer == null)
                {
                    return;
                }
                //  같은 경고가 매 프레임 이어지면 첫 줄만 적고, 몇 번 더 왔는지는 다음 다른 줄 앞에 한 번 적는다.
                if (message == lastMessage)
                {
                    lastRepeats++;
                    return;
                }
                NoteRepeats();
                lastMessage = message;

                string line = $"{System.DateTime.UtcNow:HH:mm:ss.fff} {type} {message}";
                if ((type == LogType.Exception || type == LogType.Error || type == LogType.Assert) && string.IsNullOrEmpty(stack) == false)
                {
                    line += "\n" + stack.TrimEnd();
                }
                Append(line, spike: message != null && message.StartsWith(SpikeTag));
            }
        }

        //  gate 안에서 부른다.
        private void NoteRepeats()
        {
            if (lastRepeats > 0)
            {
                Append($"  (위 줄 {lastRepeats}번 더)", spike: false);
                lastRepeats = 0;
            }
        }

        //  gate 안에서 부른다.
        private void Append(string line, bool spike)
        {
            long bytes = Encoding.UTF8.GetByteCount(line) + 1;
            long used = spike ? spikeUsed : otherUsed;
            long budget = spike ? spikeBudget : otherBudget;
            if (used + bytes > budget)
            {
                bool noted = spike ? spikeFullNoted : otherFullNoted;
                if (noted == false)
                {
                    if (spike) spikeFullNoted = true; else otherFullNoted = true;
                    pending.AppendLine(spike ? "# [ReconSpike] 기록 상한에 닿아 더 적지 않는다" : "# 경고·오류 기록 상한에 닿아 더 적지 않는다");
                }
                return;
            }
            if (spike) spikeUsed += bytes; else otherUsed += bytes;
            pending.AppendLine(line);
        }

        /// <summary>모은 줄을 파일에 쓴다. 실패하면 파일을 닫고 그만 쓴다(던지지 않는다).</summary>
        public void Flush()
        {
            lock (gate)
            {
                if (writer == null || pending.Length == 0)
                {
                    return;
                }
                try
                {
                    writer.Write(pending.ToString());
                    writer.Flush();
                }
                catch (System.Exception)
                {
                    DisposeQuietly();
                }
                pending.Clear();
            }
        }

        public void Close()
        {
            lock (gate)
            {
                if (writer != null)
                {
                    NoteRepeats();
                }
            }
            Flush();
            lock (gate)
            {
                DisposeQuietly();
            }
        }

        //  gate 안에서 부른다.
        private void DisposeQuietly()
        {
            try
            {
                writer?.Dispose();
            }
            catch (System.Exception)
            {
            }
            writer = null;
        }

        /// <summary>시험용 — 쓰기가 실패하는 상태(저장공간 부족 등)를 흉내 낸다.</summary>
        internal void BreakForTest()
        {
            lock (gate)
            {
                writer.BaseStream.Dispose();   // 이후 쓰기·비우기가 ObjectDisposedException을 던진다
            }
        }
    }
}
