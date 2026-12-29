using System;
using UnityEngine;

namespace UnityScreenNavigator
{
    [DisallowMultipleComponent]
    public class Page : MonoBehaviour, IPageLifecycleEvent
    {
        [SerializeField] private bool _usePrefabNameAsIdentifier = true;

        [SerializeField] [EnabledIf(nameof(_usePrefabNameAsIdentifier), false)]
        private string _identifier;

        [SerializeField] private int _renderingOrder;

        [SerializeField] private PageTransitionAnimationContainer _animationContainer = new();

        private CanvasGroup _canvasGroup;
        private RectTransform _parentTransform;
        private RectTransform _rectTransform;

        private readonly CompositeLifecycleEvent<IPageLifecycleEvent> _lifecycleEvents = new();

        public bool UsePrefabNameAsIdentifier
        {
            get => _usePrefabNameAsIdentifier;
            set => _usePrefabNameAsIdentifier = value;
        }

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

        public PageTransitionAnimationContainer AnimationContainer => _animationContainer;

        public bool IsTransitioning { get; private set; }

        /// <summary>
        ///     Return the transition animation type currently playing.
        ///     If not in transition, return null.
        /// </summary>
        public PageTransitionAnimationType? TransitionAnimationType { get; private set; }

        /// <summary>
        ///     Progress of the transition animation.
        /// </summary>
        public float TransitionAnimationProgress { get; private set; }

        /// <summary>
        ///     Event when the transition animation progress changes.
        ///     This event is raised synchronously.
        ///     If a subscriber throws during playback, the animation stops and the transition is finalized.
        ///     The transition's <see cref="Awaitable" /> reports the failure to the caller.
        /// </summary>
        public event Action<float> TransitionAnimationProgressChanged;

        public virtual Awaitable Initialize()
        {
            return AwaitableUtility.Completed();
        }

        public virtual Awaitable WillPushEnter()
        {
            return AwaitableUtility.Completed();
        }

        public virtual void DidPushEnter()
        {
        }

        public virtual Awaitable WillPushExit()
        {
            return AwaitableUtility.Completed();
        }

        public virtual void DidPushExit()
        {
        }

        public virtual Awaitable WillPopEnter()
        {
            return AwaitableUtility.Completed();
        }

        public virtual void DidPopEnter()
        {
        }

        public virtual Awaitable WillPopExit()
        {
            return AwaitableUtility.Completed();
        }

        public virtual void DidPopExit()
        {
        }

        public virtual Awaitable Cleanup()
        {
            return AwaitableUtility.Completed();
        }

        public void AddLifecycleEvent(IPageLifecycleEvent lifecycleEvent, int priority = 0)
        {
            _lifecycleEvents.AddItem(lifecycleEvent, priority);
        }

        public void RemoveLifecycleEvent(IPageLifecycleEvent lifecycleEvent)
        {
            _lifecycleEvents.RemoveItem(lifecycleEvent);
        }

        internal async Awaitable AfterLoad(RectTransform parentTransform)
        {
            _rectTransform = (RectTransform)transform;
            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            _lifecycleEvents.AddItem(this, 0);
            _identifier = _usePrefabNameAsIdentifier ? gameObject.name.Replace("(Clone)", string.Empty) : _identifier;
            _parentTransform = parentTransform;
            _rectTransform.FillParent(_parentTransform);

            // Set order of rendering.
            _rectTransform.SetSiblingIndex(FindSiblingIndexForRenderingOrder());

            _canvasGroup.alpha = 0.0f;

            await _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Initialize());
        }

        internal async Awaitable BeforeEnter(bool push)
        {
            IsTransitioning = true;
            TransitionAnimationType =
                push ? PageTransitionAnimationType.PushEnter : PageTransitionAnimationType.PopEnter;
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(0.0f);
            _canvasGroup.alpha = 0.0f;

            await (push
                ? _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillPushEnter())
                : _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillPopEnter()));
        }

        internal async Awaitable Enter(bool push, bool playAnimation, Page partnerPage)
        {
            _canvasGroup.alpha = 1.0f;

            ITransitionAnimation anim = null;
            var animationSucceeded = false;
            try
            {
                if (playAnimation)
                {
                    anim = GetTransitionAnimation(push, true, partnerPage);
                    if (anim.Duration > 0.0f)
                    {
                        anim.SetPartner(partnerPage != null ? partnerPage.transform as RectTransform : null);
                        anim.Setup(_rectTransform);
                        await anim.PlayAsync(SetTransitionProgress);
                    }
                }

                animationSucceeded = true;
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                // If the page is already destroyed when the animation fails, there is no state left to apply,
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

        internal void AfterEnter(bool push)
        {
            try
            {
                if (push)
                    _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidPushEnter());
                else
                    _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidPopEnter());
            }
            finally
            {
                IsTransitioning = false;
                TransitionAnimationType = null;
            }
        }

        internal async Awaitable BeforeExit(bool push, bool visible)
        {
            IsTransitioning = true;
            TransitionAnimationType = push ? PageTransitionAnimationType.PushExit : PageTransitionAnimationType.PopExit;
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(0.0f);
            _canvasGroup.alpha = visible ? 1.0f : 0.0f;

            await (push
                ? _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillPushExit())
                : _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillPopExit()));
        }

        internal async Awaitable Exit(bool push, bool playAnimation, Page partnerPage)
        {
            ITransitionAnimation anim = null;
            var animationSucceeded = false;
            try
            {
                if (playAnimation)
                {
                    anim = GetTransitionAnimation(push, false, partnerPage);
                    if (anim.Duration > 0.0f)
                    {
                        anim.SetPartner(partnerPage != null ? partnerPage.transform as RectTransform : null);
                        anim.Setup(_rectTransform);
                        await anim.PlayAsync(SetTransitionProgress);
                    }
                }

                animationSucceeded = true;
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                // If the page is already destroyed when the animation fails, there is no state left to apply,
                // and accessing it would replace the exception of the animation.
                if (animationSucceeded || this != null)
                {
                    _canvasGroup.alpha = 0.0f;
                    CompleteTransitionProgress(animationSucceeded);
                }
            }
        }

        internal void AfterExit(bool push)
        {
            try
            {
                if (push)
                    _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidPushExit());
                else
                    _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidPopExit());
            }
            finally
            {
                // Accessing the destroyed page would replace the exception of the lifecycle event.
                if (this != null)
                    gameObject.SetActive(false);
                IsTransitioning = false;
                TransitionAnimationType = null;
            }
        }

        internal void RestoreVisibility()
        {
            _rectTransform.FillParent(_parentTransform);
            _canvasGroup.alpha = 1.0f;
            gameObject.SetActive(true);
        }

        /// <summary>
        ///     Captures the state that <see cref="BeforeExit" /> changes, and returns the action to restore it.
        /// </summary>
        internal Action CaptureStateBeforeExit()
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

        internal void CancelEnter()
        {
            IsTransitioning = false;
            TransitionAnimationType = null;
            if (this != null)
                gameObject.SetActive(false);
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

                var childPage = child.GetComponent<Page>();
                if (childPage != null && childPage._renderingOrder > _renderingOrder)
                    return siblingIndex;

                siblingIndex++;
            }

            return siblingIndex;
        }

        private ITransitionAnimation GetTransitionAnimation(bool push, bool enter, Page partnerPage)
        {
            var anim = _animationContainer.GetAnimation(push, enter, partnerPage != null ? partnerPage.Identifier : null);
            if (anim == null)
                anim = UnityScreenNavigatorSettings.Instance.GetDefaultPageTransitionAnimation(push, enter);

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