using UnityEngine;
using UnityEngine.Assertions;
using UnityScreenNavigator;

namespace Demo.Subsystem.PresentationFramework
{
    public abstract class Page<TRootView, TViewState> : Page
        where TRootView : AppView<TViewState>
        where TViewState : AppViewState
    {
        public TRootView root;
        private bool _isInitialized;
        private TViewState _state;

        protected virtual ViewInitializationTiming RootInitializationTiming =>
            ViewInitializationTiming.BeforeFirstEnter;

        public void Setup(TViewState state)
        {
            _state = state;
        }

        public override async Awaitable InitializeAsync()
        {
            Assert.IsNotNull(root);

            await base.InitializeAsync();

            if (RootInitializationTiming == ViewInitializationTiming.Initialize && !_isInitialized)
            {
                await root.InitializeAsync(_state);
                _isInitialized = true;
            }
        }

        public override async Awaitable WillPushEnterAsync()
        {
            Assert.IsNotNull(root);

            await base.WillPushEnterAsync();

            if (RootInitializationTiming == ViewInitializationTiming.BeforeFirstEnter && !_isInitialized)
            {
                await root.InitializeAsync(_state);
                _isInitialized = true;
            }
        }
    }
}
