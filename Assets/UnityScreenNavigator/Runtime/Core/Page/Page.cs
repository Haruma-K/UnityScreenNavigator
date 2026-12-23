using System;
using UnityEngine;
using UnityScreenNavigator.Runtime.Core.Shared;
using UnityScreenNavigator.Runtime.Foundation;
using UnityScreenNavigator.Runtime.Foundation.Animation;
#if USN_USE_ASYNC_METHODS
using System.Threading.Tasks;
#else
using System.Collections;
#endif

namespace UnityScreenNavigator.Runtime.Core.Page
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
        /// </summary>
        public event Action<float> TransitionAnimationProgressChanged;

#if USN_USE_ASYNC_METHODS
        public virtual Task Initialize()
        {
            return Task.CompletedTask;
        }
#else
        public virtual IEnumerator Initialize()
        {
            yield break;
        }
#endif

#if USN_USE_ASYNC_METHODS
        public virtual Task WillPushEnter()
        {
            return Task.CompletedTask;
        }
#else
        public virtual IEnumerator WillPushEnter()
        {
            yield break;
        }
#endif

        public virtual void DidPushEnter()
        {
        }

#if USN_USE_ASYNC_METHODS
        public virtual Task WillPushExit()
        {
            return Task.CompletedTask;
        }
#else
        public virtual IEnumerator WillPushExit()
        {
            yield break;
        }
#endif

        public virtual void DidPushExit()
        {
        }

#if USN_USE_ASYNC_METHODS
        public virtual Task WillPopEnter()
        {
            return Task.CompletedTask;
        }
#else
        public virtual IEnumerator WillPopEnter()
        {
            yield break;
        }
#endif

        public virtual void DidPopEnter()
        {
        }

#if USN_USE_ASYNC_METHODS
        public virtual Task WillPopExit()
        {
            return Task.CompletedTask;
        }
#else
        public virtual IEnumerator WillPopExit()
        {
            yield break;
        }
#endif

        public virtual void DidPopExit()
        {
        }

#if USN_USE_ASYNC_METHODS
        public virtual Task Cleanup()
        {
            return Task.CompletedTask;
        }
#else
        public virtual IEnumerator Cleanup()
        {
            yield break;
        }
#endif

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

            await _lifecycleEvents.ExecuteLifecycleEventsAsync(x => x.Initialize());
        }

        internal async Awaitable BeforeEnter(bool push, Page partnerPage)
        {
            IsTransitioning = true;
            TransitionAnimationType =
                push ? PageTransitionAnimationType.PushEnter : PageTransitionAnimationType.PopEnter;
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(0.0f);
            _canvasGroup.alpha = 0.0f;

            await _lifecycleEvents.ExecuteLifecycleEventsAsync(
                push ? x => x.WillPushEnter() : x => x.WillPopEnter());
        }

        internal async Awaitable Enter(bool push, bool playAnimation, Page partnerPage)
        {
            _canvasGroup.alpha = 1.0f;

            if (playAnimation)
            {
                var anim = GetTransitionAnimation(push, true, partnerPage);
                if (anim.Duration > 0.0f)
                {
                    anim.SetPartner(partnerPage?.transform as RectTransform);
                    anim.Setup(_rectTransform);
                    await anim.PlayAsync(TransitionProgressReporter);
                }
            }

            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(1.0f);
        }

        internal void AfterEnter(bool push, Page partnerPage)
        {
            if (push)
                _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidPushEnter());
            else
                _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidPopEnter());

            IsTransitioning = false;
            TransitionAnimationType = null;
        }

        internal async Awaitable BeforeExit(bool push, Page partnerPage)
        {
            IsTransitioning = true;
            TransitionAnimationType = push ? PageTransitionAnimationType.PushExit : PageTransitionAnimationType.PopExit;
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(0.0f);
            _canvasGroup.alpha = 1.0f;

            await _lifecycleEvents.ExecuteLifecycleEventsAsync(
                push ? x => x.WillPushExit() : x => x.WillPopExit());
        }

        internal async Awaitable Exit(bool push, bool playAnimation, Page partnerPage)
        {
            if (playAnimation)
            {
                var anim = GetTransitionAnimation(push, false, partnerPage);
                if (anim.Duration > 0.0f)
                {
                    anim.SetPartner(partnerPage?.transform as RectTransform);
                    anim.Setup(_rectTransform);
                    await anim.PlayAsync(TransitionProgressReporter);
                }
            }

            _canvasGroup.alpha = 0.0f;
            SetTransitionProgress(1.0f);
        }

        internal void AfterExit(bool push, Page partnerPage)
        {
            if (push)
                _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidPushExit());
            else
                _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidPopExit());

            gameObject.SetActive(false);
            IsTransitioning = false;
            TransitionAnimationType = null;
        }

        internal void BeforeReleaseAndForget()
        {
            var _ = _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Cleanup());
        }

        internal Awaitable BeforeRelease()
        {
            return _lifecycleEvents.ExecuteLifecycleEventsAsync(x => x.Cleanup());
        }

        private int FindSiblingIndexForRenderingOrder()
        {
            var siblingIndex = 0;
            for (var i = 0; i < _parentTransform.childCount; i++)
            {
                var child = _parentTransform.GetChild(i);
                var childPage = child.GetComponent<Page>();
                siblingIndex = i;
                if (_renderingOrder >= childPage._renderingOrder)
                    continue;

                break;
            }

            return siblingIndex;
        }

        private ITransitionAnimation GetTransitionAnimation(bool push, bool enter, Page partnerPage)
        {
            var anim = _animationContainer.GetAnimation(push, enter, partnerPage?.Identifier);
            if (anim == null)
                anim = UnityScreenNavigatorSettings.Instance.GetDefaultPageTransitionAnimation(push, enter);

            return anim;
        }

        private void SetTransitionProgress(float progress)
        {
            TransitionAnimationProgress = progress;
            TransitionAnimationProgressChanged?.Invoke(progress);
        }
    }
}