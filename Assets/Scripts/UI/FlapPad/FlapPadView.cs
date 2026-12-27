using System.Collections.Generic;
using R3;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// Flappy Race 입력 화면. 화면 전체가 입력면이고, 누르는 순간 날갯짓이 나간다
    /// (떼는 걸 기다리면 그만큼 늦게 뜬다). 그 위에 대시 버튼이 얹힌다.
    /// ViewModel 커맨드로 넘기고 상태를 그리기만 하는 얇은 바인더다.
    /// </summary>
    public class FlapPadView : UIView
    {
        private const string ReadyClass = "dash-button--ready";

        private readonly FlapPadViewModel _viewModel;
        private readonly CompositeDisposable _subscriptions = new CompositeDisposable();

        private IVisualElementScheduledItem _tick;
        private DashRingElement _dashRing;
        private Label _gainLabel;

        public FlapPadView(FlapPadViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();

            var surface = Root.Q<VisualElement>("flap-surface");
            surface.RegisterCallback<PointerDownEvent>(_ => _viewModel.Flap());

            var dashButton = _dashRing = Root.Q<DashRingElement>("dash-button");
            var dashCount = Root.Q<Label>("dash-count");

            dashButton.RegisterCallback<PointerDownEvent>(evt =>
            {
                _viewModel.Dash();
                // 버튼을 누른 것이 아래 입력면까지 내려가면 대시할 때마다 같이 날아오른다.
                evt.StopPropagation();
            });

            _viewModel.DashCharge
                .Subscribe(charge => dashButton.Charge = charge)
                .AddTo(_subscriptions);

            //  깊이 떨어질수록 차오르는 색이 하늘 → 노랑 → 주황 → 무지개. 안 떨어지면 평소 색으로 돌아간다.
            _viewModel.DiveColor
                .Subscribe(c => dashButton.DiveColor = c)
                .AddTo(_subscriptions);

            _viewModel.DashLeft
                .Subscribe(left =>
                {
                    dashButton.DashLeft = left;
                    dashCount.style.display = left > 0f ? DisplayStyle.None : DisplayStyle.Flex;
                })
                .AddTo(_subscriptions);

            int lastStacks = 0;
            _viewModel.DashStacks
                .Subscribe(stacks =>
                {
                    dashCount.text = stacks.ToString();
                    //  칸이 막 찬 순간 버튼을 한 번 크게 튕긴다 — "이제 쓸 수 있다"가 눈에 들어오게.
                    if (stacks > lastStacks)
                    {
                        Pulse(dashButton);
                    }
                    lastStacks = stacks;
                })
                .AddTo(_subscriptions);

            _viewModel.MotePopups
                .Subscribe(SpawnMotePopup)
                .AddTo(_subscriptions);

            _viewModel.CanDash
                .Subscribe(ready => dashButton.EnableInClassList(ReadyClass, ready))
                .AddTo(_subscriptions);

            var chaserGap = Root.Q<Label>("chaser-gap");
            _viewModel.ChaserGap
                .Subscribe(gap => chaserGap.text = $"추격자 {gap:F0}m")
                .AddTo(_subscriptions);

            //  맵이 수동 대시를 꺼 두면(FlappyMapRules.ManualDash == false) 다이브로 못 채우는
            //  게이지라 버튼을 통째로 숨긴다 — 눌러도 거의 안 나가는 버튼을 보여 주지 않는다.
            _viewModel.ShowDash
                .Subscribe(show => dashButton.style.display = show ? DisplayStyle.Flex : DisplayStyle.None)
                .AddTo(_subscriptions);

            //  맵이 추격자를 꺼 두면(FlappyMapRules.Chaser == false) 벽이 화면 밖에 있으므로
            //  숫자도 같이 숨긴다.
            _viewModel.ShowChaserGap
                .Subscribe(show => chaserGap.style.display = show ? DisplayStyle.Flex : DisplayStyle.None)
                .AddTo(_subscriptions);

            //  안내는 날갯짓 3번 뒤 0.3초에 걸쳐 사라진다(전환은 USS). 다시 켜지는 일은 없다.
            var flapHint = Root.Q<Label>("flap-hint");
            _viewModel.ShowFlapHint
                .Subscribe(show => flapHint.style.opacity = show ? 1f : 0f)
                .AddTo(_subscriptions);

            // UIView는 MonoBehaviour가 아니라 Update가 없다 — 패널 스케줄러로 매 프레임 돈다.
            _tick = Root.schedule.Execute(timer =>
            {
                dashButton.Advance(timer.deltaTime * 0.001f);
                _viewModel.Refresh();
                _viewModel.PollKeyboard();
            }).Every(0);
        }

        private static void Pulse(VisualElement button)
        {
            button.style.transitionProperty = new StyleList<StylePropertyName>(new List<StylePropertyName> { "scale" });
            button.style.transitionDuration = new StyleList<TimeValue>(new List<TimeValue> { new TimeValue(120, TimeUnit.Millisecond) });
            button.style.scale = new Scale(new Vector3(1.18f, 1.18f, 1f));
            button.schedule.Execute(() => button.style.scale = new Scale(Vector3.one)).StartingIn(130);
        }

        //  월드 자리에 글자를 띄워 위로 떠오르며 사라지게 한다(활쏘기 투석기 HUD의 팝업과 같은 방식).
        private void SpawnMotePopup(FlappyMotePopup popup)
        {
            if (popup.Kind == FlappyMotePopupKind.Loss)
            {
                _viewModel.Refresh();   // 링이 잃은 뒤의 게이지를 알아야 빨간 몫이 제자리에 붙는다
                _dashRing.ShowLoss(popup.Amount);
                _gainLabel?.RemoveFromHierarchy();   // 막 뜬 "+43" 위에 "-30"이 겹치지 않게
            }
            SpawnMotePopup(popup, 0);
        }

        private void SpawnMotePopup(FlappyMotePopup popup, int retries)
        {
            var camera = Camera.main;
            if (camera == null || Screen.width <= 0 || Screen.height <= 0 || Root == null || _disposed)
            {
                return;
            }
            //  화면이 막 열린 직후엔 레이아웃이 아직 안 나와 크기가 NaN이다 — 그대로 쓰면 글자 자리가 NaN이라 안 보인다.
            //  몇 프레임 기다렸다 다시 띄운다(10번이면 포기).
            if (float.IsNaN(Root.layout.width) || Root.layout.width <= 0f || float.IsNaN(Root.layout.height) || Root.layout.height <= 0f)
            {
                if (retries < 10)
                {
                    Root.schedule.Execute(() => SpawnMotePopup(popup, retries + 1)).StartingIn(50);
                }
                return;
            }
            Vector3 screen = camera.WorldToScreenPoint(popup.World);
            if (screen.z <= 0f)
            {
                return;
            }
            var at = new Vector2(screen.x / Screen.width * Root.layout.width,
                                 (1f - screen.y / Screen.height) * Root.layout.height);

            bool hint = popup.Kind == FlappyMotePopupKind.Hint;
            bool plenty = popup.Kind == FlappyMotePopupKind.Plenty;
            bool loss = popup.Kind == FlappyMotePopupKind.Loss;
            bool dive = popup.Kind == FlappyMotePopupKind.Dive || loss;   // 둘은 같은 판에 담는다
            int ms = hint ? 1800 : (dive ? 600 : 900);
            int hold = hint ? 900 : (dive ? 500 : 60);   // 또렷하게 머무는 시간
            float width = hint ? 360f : (dive ? 110f + 70f * popup.Strength : 220f);
            var label = new Label(popup.Text) { pickingMode = PickingMode.Ignore };
            label.style.position = Position.Absolute;
            label.style.width = width;
            label.style.left = at.x - width * 0.5f;
            label.style.top = at.y - 20f;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.fontSize = hint ? 26f : (plenty ? 40f : 32f);
            label.style.color = plenty ? new Color(1f, 0.84f, 0.29f) : new Color(0.75f, 0.96f, 1f);
            label.style.unityTextOutlineColor = new Color(0.06f, 0.035f, 0.02f, 0.9f);
            label.style.unityTextOutlineWidth = 0.18f;
            label.style.whiteSpace = WhiteSpace.Normal;
            if (dive)
            {
                //  배경이 밝은 곳에서도 읽히게 남색 판에 담는다.
                label.style.fontSize = 44f + 28f * popup.Strength;
                label.style.color = loss ? LossColor : FlappyDiveFx.HeatColor(popup.Heat);   // 크기는 모은 양, 색은 꼬리와 같게
                if (popup.Rainbow)
                {
                    label.text = FlappyDiveFx.RainbowText(popup.Text);
                }
                label.style.backgroundColor = new Color(0.14f, 0.12f, 0.35f, 0.85f);
                label.style.borderTopLeftRadius = label.style.borderTopRightRadius = 18f;
                label.style.borderBottomLeftRadius = label.style.borderBottomRightRadius = 18f;
            }
            label.style.transitionProperty = new StyleList<StylePropertyName>(new List<StylePropertyName> { "top", "opacity" });
            label.style.transitionDuration = new StyleList<TimeValue>(new List<TimeValue>
            {
                new TimeValue(ms, TimeUnit.Millisecond), new TimeValue(ms, TimeUnit.Millisecond),
            });
            Root.Add(label);
            if (popup.Kind == FlappyMotePopupKind.Dive)
            {
                _gainLabel = label;
            }
            label.schedule.Execute(() =>
            {
                label.style.top = at.y - 20f - (hint ? 18f : 46f);
                label.style.opacity = 0f;
            }).StartingIn(hold);
            label.schedule.Execute(() => label.RemoveFromHierarchy()).StartingIn(ms + hold + 50);
        }

        private static readonly Color LossColor = new Color(1f, 0.42f, 0.35f);

        private bool _disposed;

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;

                if (disposing)
                {
                    _tick?.Pause();
                    _subscriptions.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }
}
