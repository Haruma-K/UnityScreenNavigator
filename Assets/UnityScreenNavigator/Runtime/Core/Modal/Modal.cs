using System;
using UnityEngine;

namespace UnityScreenNavigator
{
    [DisallowMultipleComponent]
    public class Modal : MonoBehaviour, IModalLifecycleEvent
    {
        [SerializeField] private bool _usePrefabNameAsIdentifier = true;

        [SerializeField] [EnabledIf(nameof(_usePrefabNameAsIdentifier), false)]
        private string _identifier;

        [SerializeField]
        private ModalTransitionAnimationContainer _animationContainer = new ModalTransitionAnimationContainer();

        private CanvasGroup _canvasGroup;
        private bool? _interactableBeforeCover;
        private RectTransform _parentTransform;
        private RectTransform _rectTransform;

        private readonly CompositeLifecycleEvent<IModalLifecycleEvent> _lifecycleEvents = new();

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

        public ModalTransitionAnimationContainer AnimationContainer => _animationContainer;

        public bool IsTransitioning { get; private set; }

        /// <summary>
        ///     Return the transition animation type currently playing.
        ///     If not in transition, return null.
        /// </summary>
        public ModalTransitionAnimationType? TransitionAnimationType { get; private set; }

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

        public void AddLifecycleEvent(IModalLifecycleEvent lifecycleEvent, int priority = 0)
        {
            _lifecycleEvents.AddItem(lifecycleEvent, priority);
        }

        public void RemoveLifecycleEvent(IModalLifecycleEvent lifecycleEvent)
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
            _canvasGroup.alpha = 0.0f;

            await _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Initialize());
        }

        internal async Awaitable BeforeEnter(bool push)
        {
            IsTransitioning = true;
            if (push)
            {
                TransitionAnimationType = ModalTransitionAnimationType.Enter;
                gameObject.SetActive(true);
                _rectTransform.FillParent(_parentTransform);
                _canvasGroup.alpha = 0.0f;
            }
            else
            {
                RestoreInteraction();
            }

            SetTransitionProgress(0.0f);

            await (push
                ? _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillPushEnter())
                : _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillPopEnter()));
        }

        internal async Awaitable Enter(bool push, bool playAnimation, Modal partnerModal)
        {
            if (!push)
            {
                SetTransitionProgress(1.0f);
                return;
            }

            _canvasGroup.alpha = 1.0f;

            ITransitionAnimation anim = null;
            var animationSucceeded = false;
            try
            {
                if (playAnimation)
                {
                    anim = GetTransitionAnimation(true, partnerModal);
                    if (anim.Duration > 0.0f)
                    {
                        anim.SetPartner(partnerModal != null ? partnerModal.transform as RectTransform : null);
                        anim.Setup(_rectTransform);
                        await anim.PlayAsync(SetTransitionProgress);
                    }
                }

                animationSucceeded = true;
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                // If the modal is already destroyed when the animation fails, there is no state left to apply,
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

        internal async Awaitable BeforeExit(bool push)
        {
            IsTransitioning = true;
            if (!push)
            {
                TransitionAnimationType = ModalTransitionAnimationType.Exit;
                gameObject.SetActive(true);
                _rectTransform.FillParent(_parentTransform);
                _canvasGroup.alpha = 1.0f;
            }

            SetTransitionProgress(0.0f);
            
            await (push
                ? _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillPushExit())
                : _lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.WillPopExit()));
        }

        internal async Awaitable Exit(bool push, bool playAnimation, Modal partnerModal)
        {
            if (push)
            {
                if (this != null)
                {
                    _interactableBeforeCover = _canvasGroup.interactable;
                    _canvasGroup.interactable = false;
                }

                SetTransitionProgress(1.0f);
                return;
            }

            ITransitionAnimation anim = null;
            var animationSucceeded = false;
            try
            {
                if (playAnimation)
                {
                    anim = GetTransitionAnimation(false, partnerModal);
                    if (anim.Duration > 0.0f)
                    {
                        anim.SetPartner(partnerModal != null ? partnerModal.transform as RectTransform : null);
                        anim.Setup(_rectTransform);
                        await anim.PlayAsync(SetTransitionProgress);
                    }
                }

                animationSucceeded = true;
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                // If the modal is already destroyed when the animation fails, there is no state left to apply,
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
                IsTransitioning = false;
                TransitionAnimationType = null;
            }
        }
        
        /// <summary>
        ///     Captures the state that <see cref="BeforeExit" /> changes when another modal is pushed,
        ///     and returns the action to restore it.
        /// </summary>
        internal Action CaptureStateBeforePushExit()
        {
            var progress = TransitionAnimationProgress;

            return () =>
            {
                IsTransitioning = false;
                // Do not notify it as progress because the transition animation has not been played.
                TransitionAnimationProgress = progress;
            };
        }

        internal void CancelEnter()
        {
            IsTransitioning = false;
            TransitionAnimationType = null;
            if (this != null)
                gameObject.SetActive(false);
        }

        internal void RestoreInteraction()
        {
            if (!_interactableBeforeCover.HasValue)
                return;

            var interactable = _interactableBeforeCover.Value;
            _interactableBeforeCover = null;
            _canvasGroup.interactable = interactable;
        }

        internal Awaitable BeforeRelease()
        {
            return _lifecycleEvents.ExecuteCleanupLifecycleEvents(x => x.Cleanup());
        }

        private ITransitionAnimation GetTransitionAnimation(bool enter, Modal partnerModal)
        {
            var anim = _animationContainer.GetAnimation(enter, partnerModal != null ? partnerModal.Identifier : null);
            if (anim == null)
                anim = UnityScreenNavigatorSettings.Instance.GetDefaultModalTransitionAnimation(enter);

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
