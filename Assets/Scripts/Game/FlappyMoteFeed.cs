using R3;
using UnityEngine;

namespace LOP
{
    /// <summary>알갱이 연출이 HUD에 띄울 글자의 종류.</summary>
    public enum FlappyMotePopupKind
    {
        /// <summary>"+12알" — 무더기를 지나며 먹은 개수.</summary>
        Count,

        /// <summary>"+18알 듬뿍!" — 많이 먹었을 때(금빛).</summary>
        Plenty,

        /// <summary>처음 두 무더기 앞의 안내 한 줄.</summary>
        Hint,

        /// <summary>"+83" — 한 번 떨어져 모은 게이지(한 칸 = 100). 많이 모을수록 크고, 색은 꼬리와 같다.</summary>
        Dive,

        /// <summary>"-30" — 박아서 실제로 잃은 게이지. 잃은 게 없으면 안 띄운다.</summary>
        Loss,
    }

    public readonly struct FlappyMotePopup
    {
        public readonly Vector3 World;
        public readonly string Text;
        public readonly FlappyMotePopupKind Kind;

        /// <summary>얼마나 크게 띄울지(0~1). <see cref="FlappyMotePopupKind.Dive"/>만 쓴다.</summary>
        public readonly float Strength;

        /// <summary>그 낙하가 가장 깊었을 때의 깊이(0~1). 꼬리와 같은 색을 고르는 데 쓴다. <see cref="FlappyMotePopupKind.Dive"/>만 쓴다.</summary>
        public readonly float Heat;

        /// <summary>그 낙하에서 무지개 꼬리가 나왔나. <see cref="FlappyMotePopupKind.Dive"/>만 쓴다.</summary>
        public readonly bool Rainbow;

        /// <summary>잃은 게이지(칸). <see cref="FlappyMotePopupKind.Loss"/>만 쓴다.</summary>
        public readonly float Amount;

        /// <summary>박아서 잃은 게이지 글자.</summary>
        public static FlappyMotePopup Loss(Vector3 world, float lost)
            => new FlappyMotePopup(world, "-" + Mathf.Max(1, Mathf.RoundToInt(lost * 100f)), FlappyMotePopupKind.Loss, 0.3f, amount: lost);

        public FlappyMotePopup(Vector3 world, string text, FlappyMotePopupKind kind, float strength = 0f, float heat = 0f, bool rainbow = false,
                               float amount = 0f)
        {
            Amount = amount;
            World = world;
            Text = text;
            Kind = kind;
            Strength = strength;
            Heat = heat;
            Rainbow = rainbow;
        }
    }

    /// <summary>
    /// 알갱이 연출(<see cref="FlappyMoteFx"/>, 월드)과 HUD(<see cref="UI.FlapPadView"/>, 화면) 사이의 우편함.
    /// 월드 쪽은 "무엇을 어디에 띄울지"만 알리고, 글꼴·애니메이션은 HUD가 맡는다.
    /// </summary>
    public class FlappyMoteFeed : System.IDisposable
    {
        private readonly Subject<FlappyMotePopup> _popups = new Subject<FlappyMotePopup>();

        public Observable<FlappyMotePopup> Popups => _popups;

        private readonly ReactiveProperty<Color> _diveColor = new ReactiveProperty<Color>(Color.clear);

        /// <summary>내 새의 지금 낙하 색. 대시 버튼의 차오르는 색이 따라간다. 떨어지는 중이 아니면 투명(<see cref="Color.clear"/>).</summary>
        public ReadOnlyReactiveProperty<Color> DiveColor => _diveColor;

        public void SetDiveColor(Color color) => _diveColor.Value = color;

        public void Publish(FlappyMotePopup popup) => _popups.OnNext(popup);

        public void Dispose()
        {
            _popups.Dispose();
            _diveColor.Dispose();
        }
    }
}
