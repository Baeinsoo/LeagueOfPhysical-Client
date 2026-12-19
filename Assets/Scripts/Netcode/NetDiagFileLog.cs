using System.IO;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 개발 빌드 폰에서 진단 로그를 파일로 남긴다 — 화면 콘솔에 잠깐 뜨고 사라지는 <c>[ReconSpike]</c>(내 새가 서버와 크게 어긋난 순간의
    /// 입력 도착·스냅 지연) 같은 경고를 나중에 꺼내 원인을 가르려고. 경고·오류 전부와 <c>[ReconSpike]</c> 줄을 적고,
    /// 실행마다 파일 하나(<c>persistentDataPath/netdiag/netdiag-날짜.log</c>), 최근 10개만 둔다.
    /// 꺼내기: iOS는 파일 앱 › 나의 iPhone › 앱 › netdiag(개발 빌드만 문서 폴더를 연다 — <c>IOSBuildPostProcess</c>),
    /// Android는 <c>adb pull /sdcard/Android/data/패키지/files/netdiag</c>.
    /// </summary>
    public sealed class NetDiagFileLog
    {
        public const string Folder = "netdiag";
        private const int KeepFiles = 10;
        private const long MaxBytes = 4 * 1024 * 1024;   // 한 파일이 이보다 커지면 더 쓰지 않는다(로그 폭주에 폰 저장공간을 안 쓰게)

        private static NetDiagFileLog current;

        private readonly object gate = new object();
        private StreamWriter writer;
        private long written;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (UnityEngine.Application.isEditor || Debug.isDebugBuild == false)
            {
                return;   // 에디터는 콘솔로 충분하다. 배포(비개발) 빌드에는 남기지 않는다.
            }
            try
            {
                string header = $"# {UnityEngine.Application.productName} {UnityEngine.Application.version} ({UnityEngine.Application.buildGUID})" +
                                $" {SystemInfo.deviceModel} {SystemInfo.operatingSystem} 시작 {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}";
                current = Open(Path.Combine(UnityEngine.Application.persistentDataPath, Folder), System.DateTime.Now, header);
                UnityEngine.Application.logMessageReceivedThreaded += (message, stack, type) => current?.Write(message, type, stack);
                UnityEngine.Application.quitting += () => current?.Close();
            }
            catch (System.Exception e)
            {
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
            return message != null && message.StartsWith("[ReconSpike]");
        }

        public static string FileName(System.DateTime at) => "netdiag-" + at.ToString("yyyyMMdd-HHmmss") + ".log";

        /// <summary>가장 오래된 진단 파일부터 지워 <paramref name="keep"/>개만 남긴다. 다른 파일은 건드리지 않는다.</summary>
        public static void PruneOld(string dir, int keep)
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

        public static NetDiagFileLog Open(string dir, System.DateTime at, string header)
        {
            Directory.CreateDirectory(dir);
            PruneOld(dir, KeepFiles - 1);
            var log = new NetDiagFileLog
            {
                writer = new StreamWriter(Path.Combine(dir, FileName(at)), append: true) { AutoFlush = true },
            };
            log.writer.WriteLine(header);
            return log;
        }

        public void Write(string message, LogType type, string stack = null)
        {
            if (ShouldKeep(message, type) == false)
            {
                return;
            }
            lock (gate)
            {
                if (writer == null || written > MaxBytes)
                {
                    return;
                }
                string line = $"{System.DateTime.Now:HH:mm:ss.fff} {type} {message}";
                if ((type == LogType.Exception || type == LogType.Error) && string.IsNullOrEmpty(stack) == false)
                {
                    line += "\n" + stack.TrimEnd();
                }
                writer.WriteLine(line);
                written += line.Length;
            }
        }

        public void Close()
        {
            lock (gate)
            {
                writer?.Dispose();
                writer = null;
            }
        }
    }
}
