using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer;

namespace LOP.UI
{
    /// <summary>
    /// UIRoot 프리팹(UIDocument + PanelSettings) 위 앱 전역 윈도우 매니저.
    /// 밴드(z-order) × 밴드별 스택, 모달 백드롭, Open/Close/Back을 담당한다.
    /// View 생성은 UI 스코프 IObjectResolver로 resolve(ViewModel 자동 주입).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class WindowManager : MonoBehaviour, IWindowManager
    {
        [SerializeField] private UIDocument document;
        [SerializeField] private UIViewCatalog catalog;
        [Inject] private IObjectResolver resolver;

        private readonly Dictionary<UILayer, VisualElement> _bands = new();
        private readonly Dictionary<UILayer, List<UIView>> _stacks = new();
        private readonly Dictionary<UILayer, VisualElement> _backdrops = new();
        private readonly Dictionary<UIView, VisualElement> _roots = new();

        //  마지막으로 들인 기준. 화면을 돌리거나 크기가 바뀌면 열린 화면을 다시 들인다.
        private Rect _appliedSafeArea;
        private Vector2Int _appliedScreen;
        private Vector2 _appliedPanel;

        // 자식 스코프가 기여한 타입별 View 팩토리. 있으면 root resolver 대신 이걸로 생성한다.
        private readonly Dictionary<Type, Func<UIView>> _factories = new();

        private void Awake()
        {
            if (document == null) document = GetComponent<UIDocument>();
            var root = document.rootVisualElement;
            root.style.flexGrow = 1;

            // 밴드 컨테이너를 enum 순서(z-order)대로 생성. 각 밴드가 자기 스택을 가진다.
            foreach (UILayer layer in Enum.GetValues(typeof(UILayer)))
            {
                var band = new VisualElement { name = $"band-{layer}" };
                band.style.position = Position.Absolute;
                band.style.left = 0;
                band.style.right = 0;
                band.style.top = 0;
                band.style.bottom = 0;
                band.pickingMode = PickingMode.Ignore; // 밴드 자체는 입력 통과
                root.Add(band);
                _bands[layer] = band;
                _stacks[layer] = new List<UIView>();
            }
        }

        /// <summary>떨어진 밴드를 원래 순서(z-order)로 뿌리에 다시 붙인다. 밴드 안에 열린 창은 그대로 따라온다.</summary>
        public static void AttachBands(VisualElement root, IReadOnlyList<VisualElement> bandsInOrder)
        {
            root.style.flexGrow = 1;
            for (int i = 0; i < bandsInOrder.Count; i++)
            {
                var band = bandsInOrder[i];
                if (band.parent == root) continue;
                root.Insert(System.Math.Min(i, root.childCount), band);
            }
        }

        // 에디터 재생 중 UI 에셋이 다시 들어오면(동적 폰트에 새 글자가 붙어 TextCore가 폰트 에셋을 다시 가져오면
        // 그 폰트를 쓰는 USS까지 함께) UIDocument가 화면을 새로 지으며 코드로 붙인 밴드를 떼어 낸다. 이때 같은
        // GameObject의 컴포넌트를 껐다 켜 주므로 여기서 다시 붙인다 — 안 그러면 그 뒤에 연 창(결과판)이 안 보인다.
        private void OnEnable()
        {
            if (_bands.Count == 0) return;
            var ordered = new List<VisualElement>();
            foreach (UILayer layer in Enum.GetValues(typeof(UILayer))) ordered.Add(_bands[layer]);
            AttachBands(document.rootVisualElement, ordered);
        }

        private Vector4 CurrentInsets()
        {
            _appliedSafeArea = SafeArea.CurrentPixels();
            _appliedScreen = new Vector2Int(Screen.width, Screen.height);
            _appliedPanel = document.rootVisualElement.layout.size;
            //  처음 여는 순간엔 레이아웃이 아직 0일 수 있다 — 그땐 패널 배율로 짐작하지 않고 다음 Update에서 다시 들인다.
            if (float.IsNaN(_appliedPanel.x) || _appliedPanel.x <= 0f || _appliedPanel.y <= 0f)
            {
                return Vector4.zero;
            }
            return SafeArea.Insets(_appliedSafeArea, _appliedScreen, _appliedPanel);
        }

        private void Update()
        {
            //  에셋을 다시 들이는 동안 UIDocument가 꺼져 뿌리가 없을 수 있다(OnEnable 주석 참고).
            if (document == null || document.rootVisualElement == null)
            {
                return;
            }
            var panel = document.rootVisualElement.layout.size;
            if (SafeArea.CurrentPixels() == _appliedSafeArea && Screen.width == _appliedScreen.x && Screen.height == _appliedScreen.y
                && panel == _appliedPanel)
            {
                return;
            }
            var insets = CurrentInsets();
            foreach (var viewRoot in _roots.Values)
            {
                SafeArea.ApplyTo(viewRoot, insets);
            }
        }

        public T Open<T>() where T : UIView
        {
            // 자식 스코프가 기여한 팩토리가 있으면 그걸로(= 자식 resolver) 생성, 없으면 자기(root) resolver.
            var view = _factories.TryGetValue(typeof(T), out var factory)
                ? (T)factory()
                : resolver.Resolve<T>();

            if (!catalog.TryGet(typeof(T).Name, out var entry) || entry.uxml == null)
            {
                Debug.LogError($"[WindowManager] UIViewCatalog에 '{typeof(T).Name}' UXML 매핑이 없습니다.");
                return view;
            }

            var viewRoot = entry.uxml.Instantiate();
            // 한 밴드 안 여러 뷰는 겹쳐(overlay) 떠야 한다. flexGrow=1로 두면 형제 뷰끼리 공간을 세로로
            // 나눠 가지므로(예: HUD + StatsView), 전체화면 absolute로 깔아 각자 자기 위치에 오버레이한다.
            viewRoot.style.position = Position.Absolute;
            viewRoot.style.left = 0;
            viewRoot.style.top = 0;
            viewRoot.style.right = 0;
            viewRoot.style.bottom = 0;
            SafeArea.ApplyTo(viewRoot, CurrentInsets());
            if (entry.uss != null) viewRoot.styleSheets.Add(entry.uss);

            // 입력을 안 막는 View의 전체화면 래퍼는 포인터를 통과시킨다(자식 위젯만 picking).
            // 안 그러면 전체화면 래퍼가 포인터를 먹어 아래 화면(조그패드 등)의 입력이 막힌다.
            // 모달·전체화면 오버레이(로딩/매칭)는 막아야 하므로 제외.
            if (!view.BlocksUnderlyingInput) viewRoot.pickingMode = PickingMode.Ignore;

            view.Initialize(viewRoot);
            _roots[view] = viewRoot;

            var band = _bands[view.Layer];
            band.Add(viewRoot);
            _stacks[view.Layer].Add(view);

            if (view.IsModal) PositionBackdrop(view.Layer);

            view.OnOpen();
            return view;
        }

        public async UniTask<TResult> OpenModalAsync<TView, TResult>() where TView : UIView, IResultView<TResult>
        {
            var view = Open<TView>();
            TResult result = await view.ResultAsync;
            Close(view);
            return result;
        }

        public IDisposable RegisterViewFactory<T>(Func<T> factory) where T : UIView
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));

            var type = typeof(T);
            _factories[type] = () => factory();
            return new FactoryRegistration(this, type);
        }

        // 팩토리를 제거하고, 그 타입으로 현재 열린 View들을 모두 닫는다(자식 스코프 teardown).
        private void RemoveViewFactory(Type type)
        {
            _factories.Remove(type);

            var toClose = new List<UIView>();
            foreach (var stack in _stacks.Values)
            {
                foreach (var view in stack)
                {
                    if (view.GetType() == type) toClose.Add(view);
                }
            }
            foreach (var view in toClose) Close(view);
        }

        private sealed class FactoryRegistration : IDisposable
        {
            private WindowManager _owner;
            private readonly Type _type;

            public FactoryRegistration(WindowManager owner, Type type)
            {
                _owner = owner;
                _type = type;
            }

            public void Dispose()
            {
                if (_owner == null) return;
                _owner.RemoveViewFactory(_type);
                _owner = null;
            }
        }

        public void Close(UIView view)
        {
            if (view == null) return;

            // 같은 뷰에 두 번 불릴 수 있다 — 스코프가 내려가며 뷰 팩토리를 해제하는 쪽과 화면을 닫는
            // 코디네이터가 서로 상대가 이미 닫았는지 모른 채 각각 부른다. 아래 정리는 한 번만 돌아야
            // 한다: OnClose에서 이벤트를 쏘는 뷰가 있어(MatchmakingFailedView.Closed) 두 번 돌면
            // 구독자가 "닫혔다"를 두 번 받는다.
            if (_roots.TryGetValue(view, out var viewRoot))
            {
                view.OnClose();

                var layer = view.Layer;
                viewRoot.RemoveFromHierarchy();
                _roots.Remove(view);
                if (_stacks.TryGetValue(layer, out var stack)) stack.Remove(view);

                if (view.IsModal) PositionBackdrop(layer);
            }

            // UXML 매핑이 없어 열리다 만 뷰는 위 목록에 없다 — 그래도 정리는 해야 한다.
            // 두 번 불려도 UIView.Dispose가 멱등이라 안전하다.
            view.Dispose();
        }

        public bool Back()
        {
            var layers = (UILayer[])Enum.GetValues(typeof(UILayer));
            for (int i = layers.Length - 1; i >= 0; i--)
            {
                var stack = _stacks[layers[i]];
                if (stack.Count > 0)
                {
                    Close(stack[stack.Count - 1]);
                    return true;
                }
            }
            return false;
        }

        // 백드롭을 해당 밴드 최상단 모달 바로 아래에 배치(모달 없으면 제거).
        private void PositionBackdrop(UILayer layer)
        {
            var band = _bands[layer];
            var stack = _stacks[layer];

            UIView topModal = null;
            for (int i = stack.Count - 1; i >= 0; i--)
            {
                if (stack[i].IsModal) { topModal = stack[i]; break; }
            }

            if (!_backdrops.TryGetValue(layer, out var backdrop))
            {
                backdrop = CreateBackdrop(layer);
                _backdrops[layer] = backdrop;
            }

            backdrop.RemoveFromHierarchy();
            if (topModal == null || !_roots.TryGetValue(topModal, out var topRoot)) return;

            backdrop.style.backgroundColor = BackdropColorFor(topModal);
            int idx = band.IndexOf(topRoot);
            if (idx < 0) idx = band.childCount;
            band.Insert(idx, backdrop);
        }

        /// <summary>맨 위 모달이 뒤를 어둡게 덮는지에 따른 백드롭 색.</summary>
        public static Color BackdropColorFor(UIView topModal) =>
            topModal != null && topModal.DimsBackground ? new Color(0f, 0f, 0f, 0.5f) : new Color(0f, 0f, 0f, 0f);

        private VisualElement CreateBackdrop(UILayer layer)
        {
            var b = new VisualElement { name = $"backdrop-{layer}" };
            b.style.position = Position.Absolute;
            b.style.left = 0;
            b.style.right = 0;
            b.style.top = 0;
            b.style.bottom = 0;
            b.pickingMode = PickingMode.Position; // 하단 입력 차단
            b.RegisterCallback<PointerDownEvent>(_ =>
            {
                var stack = _stacks[layer];
                for (int i = stack.Count - 1; i >= 0; i--)
                {
                    if (stack[i].IsModal)
                    {
                        if (stack[i] is UIPopup p && p.AutoClose) Close(stack[i]);
                        break;
                    }
                }
            });
            return b;
        }
    }
}
