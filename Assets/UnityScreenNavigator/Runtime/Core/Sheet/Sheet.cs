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
        private Progress<float> _transitionProgressReporter;

        private Progress<float> TransitionProgressReporter
        {
            get
            {
                if (_transitionProgressReporter == null)
                    _transitionProgressReporter = new Progress<float>(SetTransitionProgress);
                return _transitionProgressReporter;
            }
        }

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
        ///     Return the transition animation type currently playing.
        ///     If not in transition, return null.
        /// </summary>
        public SheetTransitionAnimationType? TransitionAnimationType { get; private set; }

        /// <summary>
        ///     Progress of the transition animation.
        /// </summary>
        public float TransitionAnimationProgress { get; private set; }

        /// <summary>
        ///     Event when the transition animation progress changes.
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

            // Set order of rendering.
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
                        await anim.PlayAsync(TransitionProgressReporter);
                    }
                }

                animationSucceeded = true;
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                // If the sheet is already destroyed when the animation fails, there is no state left to apply,
                // and accessing it would replace the exception of the animation.
                if (animationSucceeded || this != null)
                {
                    // Keep the alpha at the end of the animation if it succeeds.
                    if (!animationSucceeded)
                        _canvasGroup.alpha = 1.0f;

                    _rectTransform.FillParent(_parentTransform);
                    CompleteTransitionProgress(animationSucceeded);
                }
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
            var animationSucceeded = false;
            try
            {
                if (playAnimation)
                {
                    anim = GetTransitionAnimation(false, partnerSheet);
                    if (anim.Duration > 0.0f)
                    {
                        anim.SetPartner(partnerSheet != null ? partnerSheet.transform as RectTransform : null);
                        anim.Setup(_rectTransform);
                        await anim.PlayAsync(TransitionProgressReporter);
                    }
                }

                animationSucceeded = true;
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                // If the sheet is already destroyed when the animation fails, there is no state left to apply,
                // and accessing it would replace the exception of the animation.
                if (animationSucceeded || this != null)
                {
                    _canvasGroup.alpha = 0.0f;
                    CompleteTransitionProgress(animationSucceeded);
                }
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
                // Accessing the destroyed sheet would replace the exception of the lifecycle event.
                if (this != null)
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
            var anchorMin = _rectTransform.anchorMin;
            var anchorMax = _rectTransform.anchorMax;
            var pivot = _rectTransform.pivot;
            var sizeDelta = _rectTransform.sizeDelta;
            var anchoredPosition = _rectTransform.anchoredPosition3D;
            var localRotation = _rectTransform.localRotation;
            var localScale = _rectTransform.localScale;

            return () =>
            {
                IsTransitioning = false;
                TransitionAnimationType = null;
                // Do not notify it as progress because the transition animation has not been played.
                TransitionAnimationProgress = progress;

                _canvasGroup.alpha = alpha;
                _rectTransform.anchorMin = anchorMin;
                _rectTransform.anchorMax = anchorMax;
                _rectTransform.pivot = pivot;
                _rectTransform.sizeDelta = sizeDelta;
                _rectTransform.anchoredPosition3D = anchoredPosition;
                _rectTransform.localRotation = localRotation;
                _rectTransform.localScale = localScale;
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
                var childPage = child.GetComponent<Sheet>();
                siblingIndex = i;
                if (_renderingOrder >= childPage._renderingOrder)
                    continue;

                break;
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

        private void CompleteTransitionProgress(bool animationSucceeded)
        {
            try
            {
                SetTransitionProgress(1.0f);
            }
            catch (Exception exception) when (!animationSucceeded)
            {
                // Log it here so that it does not replace the exception of the animation.
                Debug.LogException(exception);
            }
        }

        private void SetTransitionProgress(float progress)
        {
            TransitionAnimationProgress = progress;
            TransitionAnimationProgressChanged?.Invoke(progress);
        }
    }
}
