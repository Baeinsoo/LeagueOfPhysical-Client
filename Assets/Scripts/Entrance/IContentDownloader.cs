using System;
using Cysharp.Threading.Tasks;

namespace LOP
{
    /// <summary>경기 파일(맵·모델) 중 이 기기에 아직 없는 것을 받는다.</summary>
    public interface IContentDownloader
    {
        /// <summary>아직 받지 않은 바이트. 0이면 받을 것이 없다.</summary>
        UniTask<long> GetDownloadSizeAsync();

        /// <summary>없는 것을 모두 받는다. onProgress에는 이번 호출에서 받은 바이트를 준다. 하나라도 못 받으면 던진다.</summary>
        UniTask DownloadAsync(Action<long> onProgress);
    }
}
