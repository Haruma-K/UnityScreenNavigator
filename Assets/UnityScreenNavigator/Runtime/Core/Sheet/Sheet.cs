using System;
using UnityEngine;

namespace UnityScreenNavigator
{
    [DisallowMultipleComponent]
    public class Sheet : MonoBehaviour, ISheetLifecycleEvent
    {
        [SerializeField] private string _identifier;

        [SerializeField] private int _renderingOrder;

        [SerializeField]
        private SheetTransitionAnimationContainer _animationContainer = new SheetTransitionAnimationContainer();

        private CanvasGroup _canvasGroup;
        private RectTransform _parentTransform;
        private RectTransform _rectTransform;

        private readonly CompositeLifecycleEvent<ISheetLifecycleEvent> _lifecycleEvents = new();
        
        public string Identifier
        {
            get => _identifier;
            set => _identifier = value;
        }

        public int RenderingOrder
        {
            get => _renderingOrder;
            set => _renderingOrder = value;
        }

        public SheetTransitionAnimationContainer AnimationContainer => _animationContainer;

        public bool IsTransitioning { get; private set; }

        /// <summary>
        ///     The current transition animation type, or null when the sheet is not transitioning.
        /// </summary>
        public SheetTransitionAnimationType? TransitionAnimationType { get; private set; }

        public float TransitionAnimationProgress { get; private set; }

        /// <summary>
        ///     This event is raised synchronously.
        ///     If a subscriber throws during playback, the animation stops and the transition is finalized.
        ///     The transition's <see cref="Awaitable" /> reports the failure to the caller.
        /// </summary>
        public event Action<float> TransitionAnimationProgressChanged;

        public virtual Awaitable Initialize()
        {
            return AwaitableUtility.Completed();
        }

        public virtual Awaitable WillEnter()
        {
            return AwaitableUtility.Completed();
        }

        public virtual void DidEnter()
        {
        }

        public virtual Awaitable WillExit()
        {
            return AwaitableUtility.Completed();
        }

        public virtual void DidExit()
        {
        }

        public virtual Awaitable Cleanup()
        {
            return AwaitableUtility.Completed();
        }

        public void AddLifecycleEvent(ISheetLifecycleEvent lifecycleEvent, int priority = 0)
        {
            _lifecycleEvents.AddItem(lifecycleEvent, priority);
        }

        public void RemoveLifecycleEvent(ISheetLifecycleEvent lifecycleEvent)
        {
            _lifecycleEvents.RemoveItem(lifecycleEvent);
        }

        internal async Awaitable AfterLoad(RectTransform parentTransform)
        {
            _rectTransform = (RectTransform)transform;
            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            _lifecycleEvents.AddItem(this, 0);
            _parentTransform = parentTransform;
            _rectTransform.FillParent(_parentTransform);

            _rectTransform.SetSiblingIndex(FindSiblingIndexForRenderingOrder());

            gameObject.SetActive(false);

            await _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Initialize());
        }

        internal async Awaitable BeforeEnter()
        {
            IsTransitioning = true;
            TransitionAnimationType = SheetTransitionAnimationType.Enter;
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(0.0f);

            _canvasGroup.alpha = 0.0f;

            await _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillEnter());
        }

        internal async Awaitable Enter(bool playAnimation, Sheet partnerSheet)
        {
            _canvasGroup.alpha = 1.0f;

            ITransitionAnimation anim = null;
            var animationSucceeded = false;
            try
            {
                if (playAnimation)
                {
                    anim = GetTransitionAnimation(true, partnerSheet);
                    if (anim.Duration > 0.0f)
                    {
                        anim.SetPartner(partnerSheet != null ? partnerSheet.transform as RectTransform : null);
                        anim.Setup(_rectTransform);
                        await anim.PlayAsync(SetTransitionProgress);
                    }
                }

                animationSucceeded = true;
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                if (!animationSucceeded)
                    _canvasGroup.alpha = 1.0f;
                _rectTransform.FillParent(_parentTransform);
                SetTransitionProgress(1.0f);
            }
        }

        internal void AfterEnter()
        {
            try
            {
                _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidEnter());
            }
            finally
            {
                IsTransitioning = false;
                TransitionAnimationType = null;
            }
        }

        internal async Awaitable BeforeExit()
        {
            IsTransitioning = true;
            TransitionAnimationType = SheetTransitionAnimationType.Exit;
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(0.0f);

            _canvasGroup.alpha = 1.0f;

            await _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillExit());
        }

        internal async Awaitable Exit(bool playAnimation, Sheet partnerSheet)
        {
            ITransitionAnimation anim = null;
            try
            {
                if (playAnimation)
                {
                    anim = GetTransitionAnimation(false, partnerSheet);
                    if (anim.Duration > 0.0f)
                    {
                        anim.SetPartner(partnerSheet != null ? partnerSheet.transform as RectTransform : null);
                        anim.Setup(_rectTransform);
                        await anim.PlayAsync(SetTransitionProgress);
                    }
                }
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                _canvasGroup.alpha = 0.0f;
                SetTransitionProgress(1.0f);
            }
        }

        internal void AfterExit()
        {
            try
            {
                _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidExit());
            }
            finally
            {
                gameObject.SetActive(false);
                IsTransitioning = false;
                TransitionAnimationType = null;
            }
        }

        /// <summary>
        ///     Captures the state that <see cref="BeforeEnter" /> and <see cref="BeforeExit" /> change,
        ///     and returns the action to restore it.
        /// </summary>
        internal Action CaptureStateBeforeTransition()
        {
            var isActive = gameObject.activeSelf;
            var alpha = _canvasGroup.alpha;
            var progress = TransitionAnimationProgress;

            return () =>
            {
                IsTransitioning = false;
                TransitionAnimationType = null;
                // Restore progress without notifying subscribers because the transition animation never played.
                TransitionAnimationProgress = progress;

                _canvasGroup.alpha = alpha;
                gameObject.SetActive(isActive);
            };
        }

        internal Awaitable BeforeRelease()
        {
            return _lifecycleEvents.ExecuteCleanupLifecycleEvents(x => x.Cleanup());
        }

        private int FindSiblingIndexForRenderingOrder()
        {
            var siblingIndex = 0;
            for (var i = 0; i < _parentTransform.childCount; i++)
            {
                var child = _parentTransform.GetChild(i);
                if (child == _rectTransform)
                    continue;

                var childSheet = child.GetComponent<Sheet>();
                if (childSheet != null && childSheet._renderingOrder > _renderingOrder)
                    return siblingIndex;

                siblingIndex++;
            }

            return siblingIndex;
        }

        private ITransitionAnimation GetTransitionAnimation(bool enter, Sheet partnerSheet)
        {
            var anim = _animationContainer.GetAnimation(enter, partnerSheet != null ? partnerSheet.Identifier : null);
            if (anim == null)
                anim = UnityScreenNavigatorSettings.Instance.GetDefaultSheetTransitionAnimation(enter);

            return anim;
        }

        private void SetTransitionProgress(float progress)
        {
            TransitionAnimationProgress = progress;
            TransitionAnimationProgressChanged?.Invoke(progress);
        }
    }
}
