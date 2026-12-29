using UnityEngine;
using UnityEngine.UI;

namespace UnityScreenNavigator
{
    public class ModalBackdrop : MonoBehaviour
    {
        [SerializeField] private ModalBackdropTransitionAnimationContainer _animationContainer;
        [SerializeField] private bool _closeModalWhenClicked;

        private CanvasGroup _canvasGroup;
        private RectTransform _parentTransform;
        private RectTransform _rectTransform;

        public ModalBackdropTransitionAnimationContainer AnimationContainer => _animationContainer;

        protected virtual void Awake()
        {
            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            
            if (_closeModalWhenClicked)
            {
                if (!TryGetComponent<Image>(out var image))
                {
                    image = gameObject.AddComponent<Image>();
                    image.color = Color.clear;
                }
                
                if (!TryGetComponent<Button>(out var button))
                {
                    button = gameObject.AddComponent<Button>();
                    button.transition = Selectable.Transition.None;
                }
                button.onClick.AddListener(() =>
                {
                    var modalContainer = ModalContainer.Of(transform);
                    if (modalContainer.IsInTransition)
                        return;
                    modalContainer.Pop(true);
                });
            }
        }

        /// <summary>
        ///     Creates the backdrop from the prefab so that it is drawn just behind the modal.
        ///     If it fails, nothing remains in the scene.
        /// </summary>
        internal static ModalBackdrop CreateDirectlyBehind(ModalBackdrop prefab, Modal modal, int modalIndex)
        {
            var backdrop = Instantiate(prefab);
            try
            {
                backdrop.Setup((RectTransform)modal.transform.parent, modalIndex);
                backdrop.PlaceDirectlyBehind(modal);
                return backdrop;
            }
            catch
            {
                if (backdrop != null)
                    Destroy(backdrop.gameObject);
                throw;
            }
        }

        internal void Setup(RectTransform parentTransform, int modalIndex)
        {
            _rectTransform = (RectTransform)transform;
            if (_canvasGroup == null)
                _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();

            _parentTransform = parentTransform;
            _rectTransform.FillParent(_parentTransform);
            _canvasGroup.interactable = _closeModalWhenClicked;
            OnSetup(parentTransform, modalIndex);
            gameObject.SetActive(false);
        }

        protected virtual void OnSetup(RectTransform parentTransform, int modalIndex)
        {
        }

        /// <summary>
        ///     Move the backdrop so that it is drawn just behind the modal, regardless of the other children of the container.
        /// </summary>
        internal void PlaceDirectlyBehind(Modal modal)
        {
            var modalSiblingIndex = modal.transform.GetSiblingIndex();

            // SetSiblingIndex takes the index after the move.
            // If the backdrop is already behind the modal, moving it shifts the index of the modal down by one.
            var isBehindModal = transform.GetSiblingIndex() < modalSiblingIndex;
            transform.SetSiblingIndex(isBehindModal ? modalSiblingIndex - 1 : modalSiblingIndex);
        }

        internal async Awaitable Enter(bool playAnimation)
        {
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            _canvasGroup.alpha = 1;

            ITransitionAnimation anim = null;
            var animationSucceeded = false;
            try
            {
                if (playAnimation)
                {
                    anim = GetTransitionAnimation(true);
                    if (anim.Duration > 0)
                    {
                        anim.Setup(_rectTransform);
                        await anim.PlayAsync();
                    }
                }

                animationSucceeded = true;
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                // If the backdrop is already destroyed when the animation fails, there is no state left to apply,
                // and accessing it would replace the exception of the animation.
                if (animationSucceeded || this != null)
                {
                    // Keep the alpha at the end of the animation if it succeeds.
                    if (!animationSucceeded)
                        _canvasGroup.alpha = 1;

                    _rectTransform.FillParent(_parentTransform);
                }
            }
        }

        internal async Awaitable Exit(bool playAnimation)
        {
            gameObject.SetActive(true);
            _rectTransform.FillParent(_parentTransform);
            _canvasGroup.alpha = 1;

            ITransitionAnimation anim = null;
            var animationSucceeded = false;
            try
            {
                if (playAnimation)
                {
                    anim = GetTransitionAnimation(false);
                    if (anim.Duration > 0)
                    {
                        anim.Setup(_rectTransform);
                        await anim.PlayAsync();
                    }
                }

                animationSucceeded = true;
            }
            finally
            {
                TransitionAnimationObject.DestroyRuntimeInstance(anim);

                // If the backdrop is already destroyed when the animation fails, there is no state left to apply,
                // and accessing it would replace the exception of the animation.
                if (animationSucceeded || this != null)
                {
                    _canvasGroup.alpha = 0;
                    gameObject.SetActive(false);
                }
            }
        }

        private ITransitionAnimation GetTransitionAnimation(bool enter)
        {
            var anim = _animationContainer.GetAnimation(enter);
            if (anim == null)
            {
                var settings = UnityScreenNavigatorSettings.Instance;
                anim = enter ? settings.ModalBackdropEnterAnimation : settings.ModalBackdropExitAnimation;
            }

            return anim;
        }
    }
}
