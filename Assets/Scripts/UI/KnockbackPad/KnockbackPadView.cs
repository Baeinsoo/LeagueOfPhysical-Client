using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// Knockback 조작 화면. 왼쪽은 누른 자리가 중심이 되는 이동 스틱, 오른쪽은 제자리(브롤스타즈 자리) 발사 스틱.
    /// 좌표 해석만 하고 ViewModel로 넘긴다(DodgePadView에서 하트·자막을 뺀 것).
    /// </summary>
    public class KnockbackPadView : UIView
    {
        // 스틱을 끝까지 민 것으로 치는 거리(px). 손 크기 기준이라 화면 크기와 무관하다.
        private const float StickRadius = 147f;
        // 발사 버튼을 끌 때 끝까지 끈 것으로 치는 거리(px).
        private const float FireDragRadius = 147f;
        //  손잡이 반지름을 레이아웃에서 못 읽었을 때(첫 배치 전)만 쓴다. USS의 손잡이 지름 140px.
        private const float FallbackHandleRadius = 70f;
        private const float StunnedFireOpacity = 0.35f;

        private readonly KnockbackPadViewModel _viewModel;

        private VisualElement _joystickBg;
        private VisualElement _joystickHandle;
        private VisualElement _fireButton;
        private VisualElement _fireHandle;
        private VisualElement _fireDot;
        private VisualElement _moveDot;
        private VisualElement _fireArea;
        private VisualElement _stickArea;
        private VisualElement _superButton;
        private VisualElement _superFill;
        private VisualElement _superRing;
        private KnockbackSuperIcon _superIcon;
        private readonly KnockbackHudMotion.RisingEdge _superFull = new KnockbackHudMotion.RisingEdge();
        private float _superReadyAt = -1f;
        private VisualElement _ammoBar;
        private const float AmmoBarGap = 10f;
        private readonly List<VisualElement> _ammoFills = new List<VisualElement>();
        private int _firePointer = -1;
        private Vector2 _fireOrigin;
        private Vector2 _fireButtonShift;
        private Vector2 _fireDrag;      // 마지막 끌기 벡터(화면 기준 위 = +y, 버튼 반경 대비 −1~1)
        private float _fireMaxDrag01;
        private const float FireHandleMaxOffset = 147f;
        //  최근 끌기 기록 — 놓을 때 떼는 순간의 미끄러짐을 버리려고(KnockbackPadViewModel.SettledDrag).
        private readonly System.Collections.Generic.List<(float time, Vector2 drag)> _fireSamples
            = new System.Collections.Generic.List<(float, Vector2)>();
        private int _stickPointer = -1;
        private Vector2 _stickOrigin;
        private Vector2 _stickAnchor;
        private float _stickMaxDrift;
        private IVisualElementScheduledItem _tick;
        private bool _disposed;

        public KnockbackPadView(KnockbackPadViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();

            _joystickBg = Root.Q<VisualElement>("joystick-bg");
            _joystickHandle = Root.Q<VisualElement>("joystick-handle");

            _stickArea = Root.Q<VisualElement>("joystick-area");
            //  손을 떼면 정해진 자리에 흐리게 쉰다(브롤스타즈). 화면 크기가 정해지거나 바뀌면 다시 놓는다.
            _stickArea.RegisterCallback<GeometryChangedEvent>(_ => { if (_stickPointer == -1) RestStick(); });
            _stickArea.RegisterCallback<PointerDownEvent>(OnStickDown);
            _stickArea.RegisterCallback<PointerMoveEvent>(OnStickMove);
            _stickArea.RegisterCallback<PointerUpEvent>(OnStickUp);
            _stickArea.RegisterCallback<PointerCaptureOutEvent>(_ => ResetStick());

            _fireButton = Root.Q<VisualElement>("fire-button");
            _fireHandle = Root.Q<VisualElement>("fire-handle");
            //  두 스틱 가운데 원은 같은 크기 — 발사 스틱의 취소 경계에서 나온다(이동 스틱은 모양만 맞춘다).
            float dot = KnockbackPadViewModel.CenterDotRadius(FireDragRadius);
            _fireDot = Root.Q<VisualElement>("fire-center-dot");
            _moveDot = Root.Q<VisualElement>("joystick-center-dot");
            SizeCenterDot(_fireDot, dot);
            SizeCenterDot(_moveDot, dot);
            RevealCenterDot(_fireDot, _fireHandle, 0f);
            RevealCenterDot(_moveDot, _joystickHandle, 0f);
            _fireArea = Root.Q<VisualElement>("fire-area");
            _fireArea.RegisterCallback<PointerDownEvent>(OnFireDown);
            _fireArea.RegisterCallback<PointerMoveEvent>(OnFireMove);
            _fireArea.RegisterCallback<PointerUpEvent>(OnFireUp);
            _fireArea.RegisterCallback<PointerCaptureOutEvent>(_ => ResetFire());
            BuildAmmoBar();
            // 버튼 배치가 정해진 뒤(레이아웃 직후) 탄 막대를 그 위에 둔다 — 화면 크기가 바뀌어도 따라간다.
            _fireButton.RegisterCallback<GeometryChangedEvent>(_ => PlaceAmmoBar());
            _ammoBar.RegisterCallback<GeometryChangedEvent>(_ => PlaceAmmoBar());

            _superButton = Root.Q<VisualElement>("super-button");
            _superFill = Root.Q<VisualElement>("super-fill");
            _superIcon = Root.Q<KnockbackSuperIcon>("super-icon");
            _superButton.RegisterCallback<PointerDownEvent>(OnSuperDown);
            _superButton.style.display = _viewModel.SuperVisible ? DisplayStyle.Flex : DisplayStyle.None;
            _superRing = Root.Q<VisualElement>("super-ring");
            if (_superRing != null) _superRing.style.display = _superButton.style.display;

            // UIView는 MonoBehaviour가 아니라 Update가 없다 — 패널 스케줄러로 매 프레임 돈다.
            _tick = Root.schedule.Execute(_ => Tick()).Every(0);
        }

        private void Tick()
        {
            // 스틱을 잡고 있는 동안은 키보드를 읽지 않는다 — 둘 다 밀면 나중 것이 앞의 것을 지운다.
            if (_stickPointer == -1)
            {
                _viewModel.MoveByKeyboard();
            }

            PollDesktopFire();
            _viewModel.UpdateAim(_firePointer != -1, _fireMaxDrag01, _fireDrag);
            // 날아가는 동안엔 못 쏜다는 걸 버튼이 흐려져서 알려 준다.
            _fireButton.style.opacity = _viewModel.IsStunned ? StunnedFireOpacity : 1f;
            UpdateAmmoBar();
            UpdateBombGlow();
            _viewModel.PollSuperKey();
            UpdateSuperButton();
        }

        //  visibility가 아니라 opacity로 숨긴다 — 자식에 visibility를 주면 스틱 바탕(joystick-bg)을 숨겨도 원만 남는다.
        private static void RevealCenterDot(VisualElement dot, VisualElement handle, float handleOffsetPx)
        {
            if (dot == null)
            {
                return;
            }
            float radius = KnockbackPadViewModel.CenterDotRadius(FireDragRadius);
            //  USS에서 손잡이 크기를 바꿔도 드러나는 기준이 따라가게 실제 배치된 폭에서 읽는다.
            float width = handle != null ? handle.resolvedStyle.width : float.NaN;
            float handleRadius = width > 0f ? width * 0.5f : FallbackHandleRadius;
            dot.style.opacity = KnockbackPadViewModel.CenterDotVisible(handleOffsetPx, handleRadius, radius) ? 1f : 0f;
        }

        private static void SizeCenterDot(VisualElement dot, float radius)
        {
            if (dot == null)
            {
                return;
            }
            dot.style.width = radius * 2f;
            dot.style.height = radius * 2f;
            dot.style.borderTopLeftRadius = radius;
            dot.style.borderTopRightRadius = radius;
            dot.style.borderBottomLeftRadius = radius;
            dot.style.borderBottomRightRadius = radius;
        }

        //  필살기 버튼 위 누름도 오른쪽 누름 하나로 가른다 — 게이지가 안 찼으면 공격으로 넘어간다(브롤스타즈).
        //  PC 빌드의 마우스는 패드를 쓰지 않으니 예전처럼 바로 필살기를 누른다.
        private void OnSuperDown(PointerDownEvent evt)
        {
            if (!KnockbackPadViewModel.AcceptsPadPointer(evt.pointerType, MouseActsAsTouch))
            {
                _viewModel.PressSuper();
                evt.StopPropagation();
                return;
            }
            StartRightPress(evt);
        }

        // 게이지만큼 채우고, 쓸 수 있으면 테두리가 금색으로 깜박인다.
        private void UpdateSuperButton()
        {
            _superFill.style.height = Length.Percent(_viewModel.SuperFill01 * 100f);
            bool ready = _viewModel.SuperReady;
            if (_superIcon != null) _superIcon.Ready = ready;
            // 게이지가 막 찬 순간 한 번 톡 튄다(기절이 풀려 다시 쓸 수 있게 된 것은 '찼다'가 아니다).
            if (_superFull.Next(_viewModel.SuperFill01 >= 1f)) _superReadyAt = Time.unscaledTime;
            float pop = _superReadyAt < 0f ? 1f
                : KnockbackHudMotion.Pop((Time.unscaledTime - _superReadyAt) / KnockbackHudMotion.PopSeconds, 1.14f);
            _superButton.style.scale = new Scale(new Vector3(pop, pop, 1f));
            float glow = ready ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 0.8f) : 0f;
            var border = ready ? new Color(1f, 0.85f, 0.2f, Mathf.Lerp(0.6f, 1f, glow)) : new Color(1f, 1f, 1f, 0.55f);
            _superButton.style.borderTopColor = border;
            _superButton.style.borderBottomColor = border;
            _superButton.style.borderLeftColor = border;
            _superButton.style.borderRightColor = border;
            _superButton.style.opacity = _viewModel.IsStunned ? StunnedFireOpacity : 1f;
        }

        private bool _glowing;

        // 폭탄을 든 동안 버튼 테두리가 주황으로 천천히 깜박인다. 폭탄이 없어지면 원래 스타일시트 값으로 돌린다.
        private void UpdateBombGlow()
        {
            bool bomb = _viewModel.HasBomb;
            if (bomb)
            {
                float glow = KnockbackPadViewModel.FireGlow01(true, Time.unscaledTime);
                var color = new Color(1f, 0.5f, 0.1f, Mathf.Lerp(0.45f, 1f, glow));
                _fireButton.style.borderTopColor = color;
                _fireButton.style.borderBottomColor = color;
                _fireButton.style.borderLeftColor = color;
                _fireButton.style.borderRightColor = color;
                _fireButton.style.backgroundColor = new Color(1f, 0.45f, 0.05f, Mathf.Lerp(0.3f, 0.6f, glow));
                _glowing = true;
            }
            else if (_glowing)
            {
                _fireButton.style.borderTopColor = StyleKeyword.Null;
                _fireButton.style.borderBottomColor = StyleKeyword.Null;
                _fireButton.style.borderLeftColor = StyleKeyword.Null;
                _fireButton.style.borderRightColor = StyleKeyword.Null;
                _fireButton.style.backgroundColor = StyleKeyword.Null;
                _glowing = false;
            }
        }

        // 에디터에선 마우스를 손가락처럼 — 발사 영역이 마우스를 받고, 아래 PC 클릭 발사는 쓰지 않는다.
        private static bool MouseActsAsTouch => UnityEngine.Application.isEditor;

        // PC 빌드: 스페이스 = 자동 조준, 마우스 왼쪽 = 마우스 바닥점 방향(이동은 WASD라 화면 어디를 눌러도 쏜다).
        // 필살기 버튼과 다른 UI 위 클릭은 거른다 — 그건 그 버튼 몫이다. 에디터는 폰과 같다(마우스가 손가락).
        private void PollDesktopFire()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
            {
                _viewModel.FireAuto();
            }

            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (MouseActsAsTouch || mouse == null || !mouse.leftButton.wasPressedThisFrame)
            {
                return;
            }
            Vector2 at = mouse.position.ReadValue();
            var panel = Root.panel;
            if (panel == null)
            {
                return;
            }
            // 클릭 자리의 맨 위 UI를 집는다 — 다른 화면의 버튼을 누른 클릭으로 쏘지 않게.
            var picked = panel.Pick(RuntimePanelUtils.ScreenToPanel(panel, new Vector2(at.x, Screen.height - at.y)));
            bool hitSuper = picked != null && (picked == _superButton || _superButton.Contains(picked));
            if (KnockbackPadViewModel.DesktopClickFires(picked == null, picked != null && Root.Contains(picked), hitSuper))
            {
                _viewModel.FireAtGroundPoint(at);
            }
        }

        private void BuildAmmoBar()
        {
            var bar = Root.Q<VisualElement>("ammo-bar");
            _ammoBar = bar;
            bar.Clear();
            _ammoFills.Clear();
            for (int i = 0; i < _viewModel.AmmoMax; i++)
            {
                var cell = new VisualElement();
                cell.AddToClassList("ammo-cell");
                cell.style.flexGrow = 1;
                cell.style.marginLeft = i == 0 ? 0 : 4;
                var fill = new VisualElement();
                fill.AddToClassList("ammo-fill");
                cell.Add(fill);
                bar.Add(cell);
                _ammoFills.Add(fill);
            }
        }

        // 찬 칸은 가득, 충전 중인 칸(다음 칸)은 진행만큼, 나머지는 빈 칸.
        private void UpdateAmmoBar()
        {
            //  탄 +1을 먹으면 최대가 늘어난다 — 칸을 다시 만든다.
            if (_ammoFills.Count != _viewModel.AmmoMax)
            {
                BuildAmmoBar();
            }
            int ammo = _viewModel.Ammo;
            float progress = _viewModel.ReloadProgress01;
            for (int i = 0; i < _ammoFills.Count; i++)
            {
                float fill = i < ammo ? 1f : i == ammo ? progress : 0f;
                _ammoFills[i].style.width = Length.Percent(fill * 100f);
            }
        }

        // 막대와 버튼은 같은 부모라 버튼의 layout을 그대로 막대 자리 계산에 쓴다.
        //  막대 자신의 자리가 바뀌어도 다시 불리므로 같은 자리면 다시 쓰지 않는다 — 안 그러면 서로 부르며 돈다.
        private void PlaceAmmoBar()
        {
            var button = _fireButton.layout;
            var size = new Vector2(_ammoBar.resolvedStyle.width, _ammoBar.resolvedStyle.height);
            if (float.IsNaN(button.width) || button.width <= 0f || float.IsNaN(size.x) || float.IsNaN(size.y) || float.IsNaN(Root.layout.width))
            {
                return;
            }
            var at = KnockbackPadViewModel.AmmoBarTopLeft(button, size, AmmoBarGap, Root.layout.width);
            var now = _ammoBar.layout;
            if (Mathf.Approximately(now.x, at.x) && Mathf.Approximately(now.y, at.y))
            {
                return;
            }
            _ammoBar.style.right = StyleKeyword.Auto;
            _ammoBar.style.bottom = StyleKeyword.Auto;
            _ammoBar.style.left = at.x;
            _ammoBar.style.top = at.y;
        }

        private void OnFireDown(PointerDownEvent evt)
        {
            if (!KnockbackPadViewModel.AcceptsPadPointer(evt.pointerType, MouseActsAsTouch))
            {
                return;
            }
            StartRightPress(evt);
        }

        //  브롤스타즈(12-13 측정): 오른쪽 절반 어디를 눌러도 공격이고, 발사 스틱이 누른 자리로 옮겨 와 끄는 동안 그 자리에 있다.
        //  필살기 바깥 원 안이면서 게이지가 찼을 때만 필살기다.
        private void StartRightPress(PointerDownEvent evt)
        {
            Rect ring = _superRing != null ? _superRing.worldBound : _superButton.worldBound;
            var press = KnockbackPadViewModel.ResolveRightPress(
                KnockbackPadViewModel.ClassifyRightPress(evt.position, _superButton.worldBound.center, ring.width * 0.5f,
                    _viewModel.SuperVisible, _viewModel.SuperReady),
                _firePointer != -1);
            if (press == null)
            {
                return;
            }
            if (press == KnockbackPadViewModel.RightPress.Super)
            {
                _viewModel.PressSuper();
                evt.StopPropagation();
                return;
            }
            //  제자리 중심에서 누른 자리까지 옮긴다. 탄 수 막대도 같이 따라간다. 떼면 ResetFire가 제자리로 되돌린다.
            Vector2 rest = _fireButton.worldBound.center - _fireButtonShift;
            _fireButtonShift = (Vector2)evt.position - rest;
            ShiftFireButton(_fireButtonShift);
            _firePointer = evt.pointerId;
            //  끌기는 누른 자리에서 잰다 — 버튼 가장자리를 톡 눌러도 조준이 아니라 톡(자동 조준)이다.
            _fireOrigin = evt.position;
            _fireDrag = Vector2.zero;
            _fireMaxDrag01 = 0f;
            _fireSamples.Clear();
            //  필살기 버튼에서 시작한 누름도 움직임·뗌은 발사 영역이 받는다.
            _fireArea.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void ShiftFireButton(Vector2 shift)
        {
            _fireButton.style.translate = new Translate(shift.x, shift.y);
            if (_ammoBar != null) _ammoBar.style.translate = new Translate(shift.x, shift.y);
        }

        private void OnFireMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _firePointer)
            {
                return;
            }
            Vector2 delta = (Vector2)evt.position - _fireOrigin;
            Vector2 clamped = Vector2.ClampMagnitude(delta, FireDragRadius);
            // UI의 y는 아래가 양수라 뒤집어야 "위로 끌면 화면 위쪽"이 된다.
            _fireDrag = new Vector2(clamped.x, -clamped.y) / FireDragRadius;
            _fireMaxDrag01 = Mathf.Max(_fireMaxDrag01, _fireDrag.magnitude);
            //  손잡이는 손가락과 1:1 — 절반만 움직이면 눈으로 맞춘 조준과 실제 입력이 어긋난다.
            //  단, 고리 밖으로 빠져나가지 않게 고리 반경(FireHandleMaxOffset)에서 멈춘다.
            Vector2 handle = Vector2.ClampMagnitude(clamped, FireHandleMaxOffset);
            _fireHandle.style.translate = new Translate(handle.x, handle.y);
            RevealCenterDot(_fireDot, _fireHandle, handle.magnitude);
            float now = Time.unscaledTime;
            _fireSamples.Add((now, _fireDrag));
            while (_fireSamples.Count > 2 && _fireSamples[1].time < now - 0.3f) _fireSamples.RemoveAt(0);
        }

        private void OnFireUp(PointerUpEvent evt)
        {
            if (evt.pointerId != _firePointer)
            {
                return;
            }
            // 놓는 순간의 값을 먼저 챙긴다 — 캡처를 풀면 CaptureOut이 ResetFire로 값을 지운다.
            var outcome = KnockbackPadViewModel.OutcomeOnRelease(_fireMaxDrag01, _fireDrag.magnitude);
            //  쏠지 말지(취소)는 지금 손가락 자리로, 방향은 떼기 직전 멈춰 있던 끌기로.
            Vector2 drag = KnockbackPadViewModel.SettledDrag(_fireSamples, Time.unscaledTime, _fireDrag);
            ((VisualElement)evt.currentTarget).ReleasePointer(evt.pointerId);

            // 끌다가 가운데로 돌아와 놓으면 취소(Cancel)라 아무것도 안 쏜다.
            if (outcome == KnockbackPadViewModel.ReleaseOutcome.Auto)
            {
                _viewModel.FireAuto();
            }
            else if (outcome == KnockbackPadViewModel.ReleaseOutcome.Fire)
            {
                _viewModel.FireTowardScreenDirection(drag);
            }
            ResetFire();
        }

        private void ResetFire()
        {
            _firePointer = -1;
            _fireButtonShift = Vector2.zero;
            if (_fireButton != null) ShiftFireButton(Vector2.zero);
            _fireDrag = Vector2.zero;
            _fireSamples.Clear();
            _fireMaxDrag01 = 0f;
            _viewModel.UpdateAim(false, 0f, Vector2.zero);
            if (_fireHandle != null)
            {
                _fireHandle.style.translate = new Translate(0, 0);
            }
            RevealCenterDot(_fireDot, _fireHandle, 0f);
        }

        private void OnStickDown(PointerDownEvent evt)
        {
            // 이미 이동 중인 손가락이 있으면 두 번째 손가락이 스틱을 빼앗지 않는다(영역이 위아래 전부라 엄지가 넘어오기 쉽다).
            if (_stickPointer != -1 || !KnockbackPadViewModel.AcceptsPadPointer(evt.pointerType, MouseActsAsTouch))
            {
                return;
            }
            _stickPointer = evt.pointerId;
            _stickOrigin = evt.localPosition;
            _stickAnchor = _stickOrigin;
            _stickMaxDrift = MoveStickPrefs.MaxDrift(StickRadius);
            _joystickBg.style.opacity = 1f;
            Place(_joystickBg, _stickOrigin);
            CenterInParent(_joystickHandle, _joystickBg, Vector2.zero);
            RevealCenterDot(_moveDot, _joystickHandle, 0f);
            ((VisualElement)evt.currentTarget).CapturePointer(evt.pointerId);
        }

        private void OnStickMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _stickPointer)
            {
                return;
            }

            Vector2 stick = FloatingStick.Follow(ref _stickOrigin, _stickAnchor, evt.localPosition, StickRadius, _stickMaxDrift);
            Place(_joystickBg, _stickOrigin);
            CenterInParent(_joystickHandle, _joystickBg, stick * StickRadius);
            RevealCenterDot(_moveDot, _joystickHandle, (stick * StickRadius).magnitude);

            // UI의 y는 아래가 양수라 뒤집어야 "위로 밀면 앞으로"가 된다.
            _viewModel.Move(new Vector2(stick.x, -stick.y));
        }

        private void OnStickUp(PointerUpEvent evt)
        {
            if (evt.pointerId == _stickPointer)
            {
                ((VisualElement)evt.currentTarget).ReleasePointer(evt.pointerId);
                ResetStick();
            }
        }

        private void ResetStick()
        {
            _stickPointer = -1;
            RestStick();
            _viewModel.Move(Vector2.zero);
        }

        private void RestStick()
        {
            var panel = Root.layout;
            if (float.IsNaN(panel.width) || panel.width <= 0f || float.IsNaN(_joystickBg.resolvedStyle.width))
            {
                return;
            }
            _joystickBg.style.opacity = MoveStickLook.RestingOpacity;
            //  스틱 영역은 패널 왼쪽 위(0, 0)에서 시작해 패널 좌표가 곧 영역 좌표다.
            Place(_joystickBg, KnockbackPadViewModel.MoveStickRest(new Vector2(panel.width, panel.height)));
            CenterInParent(_joystickHandle, _joystickBg, Vector2.zero);
            RevealCenterDot(_moveDot, _joystickHandle, 0f);
        }

        // left/top은 부모 기준이라 넘기는 좌표도 부모 좌표계여야 한다.
        private static void Place(VisualElement element, Vector2 center)
        {
            element.style.left = center.x - element.resolvedStyle.width * 0.5f;
            element.style.top = center.y - element.resolvedStyle.height * 0.5f;
        }

        // 손잡이는 배경의 자식이라 배경 안쪽(contentRect) 한가운데를 기준으로 민 만큼만 벗어난다.
        private static void CenterInParent(VisualElement handle, VisualElement parent, Vector2 offset)
        {
            var inner = parent.contentRect;
            Place(handle, new Vector2(inner.width * 0.5f, inner.height * 0.5f) + offset);
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (disposing)
                {
                    _tick?.Pause();
                    // 스틱을 잡은 채 창이 닫혀도 걷던 입력이 남지 않게.
                    _viewModel.Move(Vector2.zero);
                    _viewModel.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }
}
