using System;
using R3;

namespace LOP.UI
{
    /// <summary>타이틀 화면 상태 — 진행 막대 비율·단계 글자·막대 표시 여부·LIVE 띠 문구.</summary>
    public sealed class TitleViewModel : IDisposable
    {
        public const string TickerBooting = "선수 입장 준비 중 · 잠시 후 경기장으로 이동합니다";
        public const string TickerAwaiting = "새 선수를 기다립니다 · 입장을 눌러 주세요";
        private const string NotStarted = "준비 중";

        private readonly CompositeDisposable _disposables = new();

        public ReadOnlyReactiveProperty<float> Ratio { get; }
        public ReadOnlyReactiveProperty<string> StepText { get; }
        public ReadOnlyReactiveProperty<bool> ShowProgress { get; }
        public ReadOnlyReactiveProperty<string> TickerText { get; }

        public TitleViewModel(EntranceProgress progress)
        {
            //  받다가 끊기면 받던 파일의 양이 빠진다 — 그래도 막대는 뒤로 가지 않는다.
            Ratio = progress.Step.Select(RatioOf).Scan(0f, Math.Max).ToReadOnlyReactiveProperty().AddTo(_disposables);
            StepText = progress.Step.Select(TextOf).ToReadOnlyReactiveProperty().AddTo(_disposables);
            ShowProgress = progress.AwaitingInput.Select(w => !w).ToReadOnlyReactiveProperty().AddTo(_disposables);
            TickerText = progress.AwaitingInput.Select(w => w ? TickerAwaiting : TickerBooting).ToReadOnlyReactiveProperty().AddTo(_disposables);
        }

        //  앞 절반은 준비, 뒤 절반은 파일 받기. 받을 게 없는 날은 절반쯤에서 바로 로비로 넘어간다.
        private const float PrepareShare = 0.5f;

        /// <summary>부팅 전체에서 지금 어디쯤인지. 끝났을 때만 1이다.</summary>
        public static float RatioOf(EntranceStep step)
        {
            if (step.Done) return 1f;
            if (step.Count <= 0 || step.Index < 0) return 0f;
            float prepared = PrepareShare * (step.Index + 1) / step.Count;
            if (step.TotalBytes <= 0) return prepared;
            float downloaded = step.DownloadedBytes / (float)step.TotalBytes;
            //  다 받아도 끝났다고 알리기 전엔 가득 채우지 않는다.
            return Math.Min(0.99f, prepared + (1f - PrepareShare) * downloaded);
        }

        public static string TextOf(EntranceStep step)
        {
            if (step.Count <= 0 || step.Index < 0) return NotStarted;
            if (step.TotalBytes > 0) return $"{step.Label} · {MegabytesText(step.DownloadedBytes, step.TotalBytes)}";
            return step.Label;
        }

        private static string MegabytesText(long downloaded, long total)
        {
            const long mb = 1024 * 1024;
            long totalMb = (total + mb - 1) / mb;
            long downloadedMb = downloaded >= total ? totalMb : downloaded / mb;
            return $"{downloadedMb} / {totalMb}MB";
        }

        public void Dispose() => _disposables.Dispose();
    }
}
