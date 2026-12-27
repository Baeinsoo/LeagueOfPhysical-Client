using System;
using R3;
using VContainer.Unity;

namespace LOP.UI
{
    /// <summary>골라야 할 때 고르기 화면을 열고, 고르면 닫는다.</summary>
    public sealed class CharacterSelectCoordinator : IStartable, IDisposable
    {
        private readonly IWindowManager _windowManager;
        private readonly CharacterSelectViewModel _viewModel;
        private IDisposable _subscription;
        private CharacterSelectView _view;

        public CharacterSelectCoordinator(IWindowManager windowManager, CharacterSelectViewModel viewModel)
        {
            _windowManager = windowManager;
            _viewModel = viewModel;
        }

        public void Start() => _subscription = _viewModel.State.Subscribe(OnStateChanged);

        private void OnStateChanged(CharacterSelectState state)
        {
            if (state != CharacterSelectState.Open) Close();
            else if (_view == null) _view = _windowManager.Open<CharacterSelectView>();
        }

        private void Close()
        {
            if (_view == null) return;
            _windowManager.Close(_view);
            _view = null;
        }

        public void Dispose()
        {
            _subscription?.Dispose();
            Close();
        }
    }
}
