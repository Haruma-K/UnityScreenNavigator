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

namespace UnityScreenNavigator.Runtime.Core.Sheet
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
        public virtual Task WillEnter()
        {
            return Task.CompletedTask;
        }
#else
        public virtual IEnumerator WillEnter()
        {
            yield break;
        }
#endif

        public virtual void DidEnter()
        {
        }

#if USN_USE_ASYNC_METHODS
        public virtual Task WillExit()
        {
            return Task.CompletedTask;
        }
#else
        public virtual IEnumerator WillExit()
        {
            yield break;
        }
#endif

        public virtual void DidExit()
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

            await _lifecycleEvents.ExecuteLifecycleEventsAsync(x => x.Initialize());
        }

        internal async Awaitable BeforeEnter(Sheet partnerSheet)
        {
            IsTransitioning = true;
            TransitionAnimationType = SheetTransitionAnimationType.Enter;
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(0.0f);

            _canvasGroup.alpha = 0.0f;

            await _lifecycleEvents.ExecuteLifecycleEventsAsync(x => x.WillEnter());
        }

        internal async Awaitable Enter(bool playAnimation, Sheet partnerSheet)
        {
            _canvasGroup.alpha = 1.0f;

            if (playAnimation)
            {
                var anim = GetTransitionAnimation(true, partnerSheet);
                if (anim.Duration > 0.0f)
                {
                    anim.SetPartner(partnerSheet?.transform as RectTransform);
                    anim.Setup(_rectTransform);
                    await anim.PlayAsync(TransitionProgressReporter);
                }
            }

            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(1.0f);
        }

        internal void AfterEnter(Sheet partnerSheet)
        {
            _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidEnter());

            IsTransitioning = false;
            TransitionAnimationType = null;
        }

        internal async Awaitable BeforeExit(Sheet partnerSheet)
        {
            IsTransitioning = true;
            TransitionAnimationType = SheetTransitionAnimationType.Exit;
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            SetTransitionProgress(0.0f);

            _canvasGroup.alpha = 1.0f;

            await _lifecycleEvents.ExecuteLifecycleEventsAsync(x => x.WillExit());
        }

        internal async Awaitable Exit(bool playAnimation, Sheet partnerSheet)
        {
            if (playAnimation)
            {
                var anim = GetTransitionAnimation(false, partnerSheet);
                if (anim.Duration > 0.0f)
                {
                    anim.SetPartner(partnerSheet?.transform as RectTransform);
                    anim.Setup(_rectTransform);
                    await anim.PlayAsync(TransitionProgressReporter);
                }
            }

            _canvasGroup.alpha = 0.0f;
            SetTransitionProgress(1.0f);
        }

        internal void AfterExit(Sheet partnerSheet)
        {
            _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.DidExit());

            gameObject.SetActive(false);

            IsTransitioning = false;
            TransitionAnimationType = null;
        }

        internal void BeforeReleaseAndForget()
        {
            var _ = _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Cleanup());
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
            var anim = _animationContainer.GetAnimation(enter, partnerSheet?.Identifier);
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
