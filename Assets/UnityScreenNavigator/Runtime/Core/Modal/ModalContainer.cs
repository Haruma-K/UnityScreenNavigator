using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace UnityScreenNavigator
{
    [RequireComponent(typeof(RectMask2D))]
    public sealed class ModalContainer : MonoBehaviour, IScreenContainer
    {
        private static readonly ContainerRegistry<ModalContainer> Registry = new();

        [SerializeField] private string _name;

        [SerializeField] private ModalBackdropStrategy _backdropStrategy = ModalBackdropStrategy.GeneratePerModal;

        [SerializeField] private ModalBackdrop _overrideBackdropPrefab;

        private readonly List<IModalContainerCallbackReceiver> _callbackReceivers = new();

        // Not destroyCancellationToken, because the load has to be canceled after the modals are released in OnDestroy.
        private readonly CancellationTokenSource _destroyCancellation = new();

        // All the modals that the container has to destroy. In addition to the modals in the history,
        // this includes the modal being pushed and the modals waiting for Cleanup after leaving the history.
        private readonly LoadedScreenOwner<Modal> _loadedModalOwner =
            new("modal", modal => modal.BeforeRelease());

        private readonly Dictionary<string, Modal> _modals = new();

        private readonly List<string> _orderedModalIds = new();

        private IAssetLoader _assetLoader;

        private IModalBackdropHandler _backdropHandler;

        private CanvasGroup _canvasGroup;
        private bool _interactable;
        private bool _isInteractionLocked;
        private bool _isDestroyed;
        private ModalLifecycleHandler _lifecycleHandler;
        private ResourcePreloader _resourcePreloader;
        private ScreenContainerTransitionHandler _transitionHandler;
        public static IReadOnlyList<ModalContainer> Instances => Registry.Instances;

        // The container is not yet equal to null in OnDestroy, but the transition may resume synchronously there.
        private bool IsDestroyed => _isDestroyed || this == null;

        private ResourcePreloader ResourcePreloader =>
            _resourcePreloader ??= ResourcePreloader.CreateForContainer(this, () => IsDestroyed);

        /// <summary>
        ///     By default, <see cref="IAssetLoader" /> in <see cref="UnityScreenNavigatorSettings" /> is used.
        ///     If this property is set, it is used instead.
        /// </summary>
        public IAssetLoader AssetLoader
        {
            get => _assetLoader ?? UnityScreenNavigatorSettings.Instance.AssetLoader;
            set => _assetLoader = value;
        }

        /// <summary>
        ///     List of ModalIds sorted in the order they are stacked.
        /// </summary>
        public IReadOnlyList<string> OrderedModalIds => _orderedModalIds;

        /// <summary>
        ///     Map of ModalId to Modal.
        /// </summary>
        public IReadOnlyDictionary<string, Modal> Modals => _modals;

        private void Awake()
        {
            _callbackReceivers.AddRange(GetComponents<IModalContainerCallbackReceiver>());

            var backdropPrefab = _overrideBackdropPrefab
                ? _overrideBackdropPrefab
                : UnityScreenNavigatorSettings.Instance.ModalBackdropPrefab;

            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            _interactable = ScreenContainerTransitionHandler.GetInitialInteractable(_canvasGroup);
            _backdropHandler = ModalBackdropHandlerFactory.Create(_backdropStrategy, backdropPrefab);
            _lifecycleHandler = new ModalLifecycleHandler(
                _callbackReceivers,
                _backdropHandler,
                () => IsDestroyed);

            if (!string.IsNullOrWhiteSpace(_name)) Registry.AddName(_name, this);
            try
            {
                _transitionHandler = new ScreenContainerTransitionHandler(this);

                // The lock callback can finish a transition and start another one.
                Registry.AddInstance(this);
                _transitionHandler.InitializeInteractionLock();
            }
            catch
            {
                Registry.RemoveInstance(this);
                Registry.RemoveName(_name, this);
                Registry.RemoveFromTransformCache(this);
                throw;
            }
        }

        private void OnDestroy()
        {
            _isDestroyed = true;

            try
            {
                _loadedModalOwner.ReleaseAllInHistoryOrder(_orderedModalIds.Select(modalId => _modals[modalId]));

                // The backdrops remain in the scene if only the component of the container is destroyed.
                // Null if Awake failed before creating it.
                _backdropHandler?.DestroyAllBackdrops();

                _modals.Clear();
                _orderedModalIds.Clear();

                Registry.RemoveName(_name, this);
                Registry.RemoveFromTransformCache(this);
            }
            finally
            {
                Registry.RemoveInstance(this);

                ScreenContainerTransitionHandler.PreserveInteractableOnDestroy(_canvasGroup,
                    _isInteractionLocked ? _interactable : null, () =>
                    {
                        // Release them after the modals because Cleanup of a modal may call ReleasePreloaded.
                        ResourcePreloader.ReleaseAllPreloadedResources();
                        _destroyCancellation.CancelAndLogException();

                        try
                        {
                            // Null if Awake failed before creating it.
                            _transitionHandler?.End();
                        }
                        finally
                        {
                            if (_isInteractionLocked &&
                                !ScreenContainerTransitionHandler.HasRegisteredContainerUsingCanvasGroup(_canvasGroup))
                                ((IScreenContainer)this).SetInteractionLocked(false);
                        }
                    });
            }
        }

        /// <summary>
        ///     True if in transition.
        /// </summary>
        public bool IsInTransition => _transitionHandler.IsInTransition;

        /// <summary>
        ///     The requested interaction state. A transition can temporarily disable interaction.
        /// </summary>
        public bool Interactable
        {
            get => _interactable;
            set
            {
                _interactable = value;
                UpdateCanvasGroupInteractable();
            }
        }

        internal bool LocksCanvasGroup(CanvasGroup canvasGroup) =>
            _isInteractionLocked && _canvasGroup == canvasGroup;

        internal bool UsesCanvasGroup(CanvasGroup canvasGroup) =>
            !IsDestroyed && _canvasGroup == canvasGroup;

        void IScreenContainer.SetInteractionLocked(bool locked)
        {
            _isInteractionLocked = locked;
            UpdateCanvasGroupInteractable();
        }

        private void UpdateCanvasGroupInteractable()
        {
            if (_canvasGroup != null)
                _canvasGroup.interactable = _interactable && !_isInteractionLocked &&
                                            !ScreenContainerTransitionHandler.IsCanvasGroupInteractionLocked(_canvasGroup);
        }

        /// <summary>
        ///     Get the <see cref="ModalContainer" /> that manages the modal to which <see cref="transform" /> belongs.
        /// </summary>
        /// <param name="transform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="transform" />.</param>
        /// <returns></returns>
        public static ModalContainer Of(Transform transform, bool useCache = true)
        {
            return Registry.Of(transform, useCache);
        }

        /// <summary>
        ///     Get the <see cref="ModalContainer" /> that manages the modal to which <see cref="rectTransform" /> belongs.
        /// </summary>
        /// <param name="rectTransform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="rectTransform" />.</param>
        /// <returns></returns>
        public static ModalContainer Of(RectTransform rectTransform, bool useCache = true)
        {
            return Registry.Of(rectTransform, useCache);
        }

        /// <summary>
        ///     Find the <see cref="ModalContainer" /> of <see cref="containerName" />.
        /// </summary>
        /// <param name="containerName"></param>
        /// <returns></returns>
        public static ModalContainer Find(string containerName)
        {
            return Registry.Find(containerName);
        }

        /// <summary>
        ///     Add a callback receiver.
        /// </summary>
        /// <param name="callbackReceiver"></param>
        public void AddCallbackReceiver(IModalContainerCallbackReceiver callbackReceiver)
        {
            _callbackReceivers.Add(callbackReceiver);
        }

        /// <summary>
        ///     Remove a callback receiver.
        /// </summary>
        /// <param name="callbackReceiver"></param>
        public void RemoveCallbackReceiver(IModalContainerCallbackReceiver callbackReceiver)
        {
            _callbackReceivers.Remove(callbackReceiver);
        }

        /// <summary>
        ///     Push new modal.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="modalId"></param>
        /// <param name="onLoad"></param>
        /// <returns></returns>
        public Awaitable Push(
            string resourceKey,
            bool playAnimation,
            string modalId = null,
            Action<(string modalId, Modal modal)> onLoad = null
        )
        {
            return PushAsync(typeof(Modal),
                resourceKey,
                playAnimation,
                onLoad,
                modalId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Push new modal.
        /// </summary>
        /// <param name="modalType"></param>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="modalId"></param>
        /// <param name="onLoad"></param>
        /// <returns></returns>
        public Awaitable Push(
            Type modalType,
            string resourceKey,
            bool playAnimation,
            string modalId = null,
            Action<(string modalId, Modal modal)> onLoad = null
        )
        {
            return PushAsync(modalType,
                resourceKey,
                playAnimation,
                onLoad,
                modalId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Push new modal.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="modalId"></param>
        /// <param name="onLoad"></param>
        /// <typeparam name="TModal"></typeparam>
        /// <returns></returns>
        public Awaitable Push<TModal>(
            string resourceKey,
            bool playAnimation,
            string modalId = null,
            Action<(string modalId, TModal modal)> onLoad = null
        )
            where TModal : Modal
        {
            return PushAsync(typeof(TModal),
                resourceKey,
                playAnimation,
                x => onLoad?.Invoke((x.modalId, (TModal)x.modal)),
                modalId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Pop modals.
        /// </summary>
        /// <param name="playAnimation"></param>
        /// <param name="popCount"></param>
        /// <returns></returns>
        public Awaitable Pop(bool playAnimation, int popCount = 1)
        {
            return PopAsync(playAnimation, popCount)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Pop modals.
        /// </summary>
        /// <param name="playAnimation"></param>
        /// <param name="destinationModalId"></param>
        /// <returns></returns>
        public Awaitable Pop(bool playAnimation, string destinationModalId)
        {
            return PopToDestinationAsync(playAnimation, destinationModalId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        private async Awaitable PushAsync(
            Type modalType,
            string resourceKey,
            bool playAnimation,
            Action<(string modalId, Modal modal)> onLoad = null,
            string modalId = null
        )
        {
            if (resourceKey == null)
                throw new ArgumentNullException(nameof(resourceKey));

            if (IsInTransition)
                throw new InvalidOperationException(
                    "Cannot transition because the screen is already in transition.");

            if (modalId != null && _modals.ContainsKey(modalId))
                throw new ArgumentException($"The modal with id '{modalId}' already exists.", nameof(modalId));

            _transitionHandler.Begin();

            var transitionExceptions = new List<Exception>();
            var destroyedModals = new List<Modal>();
            try
            {
                // If the user explicitly specifies modalId, use it, otherwise generate it
                modalId ??= Guid.NewGuid().ToString();

                var enterModal = await LoadModalAsync(modalType, resourceKey);
                var context = ModalPushContext.Create(modalId, enterModal, _orderedModalIds, _modals);
                await PreparePushAsync(context, onLoad);

                // The transition is committed here. Even if the subsequent steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(await _lifecycleHandler.ExecutePush(context, playAnimation));

                if (!IsDestroyed)
                {
                    if (context.EnterModal != null)
                    {
                        _modals.Add(context.ModalId, context.EnterModal);
                        _orderedModalIds.Add(context.ModalId);
                    }
                    else
                    {
                        destroyedModals.Add(context.EnterModal);
                    }
                }
            }
            catch (Exception exception)
            {
                transitionExceptions.Add(exception);
            }
            finally
            {
                try
                {
                    if (!IsDestroyed)
                        RemoveDestroyedModals(destroyedModals);
                }
                catch (Exception exception)
                {
                    transitionExceptions.Add(exception);
                }

                _transitionHandler.End(transitionExceptions);
            }

            if (IsDestroyed)
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedExceptionFromTransitionExceptions(
                    transitionExceptions);

            _loadedModalOwner.CleanupAndReleaseAsync(destroyedModals, () => IsDestroyed).Forget();

            ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(transitionExceptions);
        }

        private void RemoveDestroyedModals(List<Modal> destroyedModals)
        {
            for (var i = _orderedModalIds.Count - 1; i >= 0; i--)
            {
                var modalId = _orderedModalIds[i];
                var modal = _modals[modalId];
                if (modal != null)
                    continue;

                _modals.Remove(modalId);
                _orderedModalIds.RemoveAt(i);
                destroyedModals.Add(modal);
            }

            if (destroyedModals.Count > 0)
            {
                var activeModal = _orderedModalIds.Count > 0 ? _modals[_orderedModalIds.Last()] : null;
                _backdropHandler.RemoveDestroyedModals(destroyedModals, activeModal);
                if (activeModal != null)
                    activeModal.RestoreInteraction();
            }
        }

        /// <summary>
        ///     Executes the steps before the transition is committed.
        ///     If any of them fail, the modal being pushed is discarded and the exception is passed to the caller.
        /// </summary>
        private async Awaitable PreparePushAsync(
            ModalPushContext context,
            Action<(string modalId, Modal modal)> onLoad
        )
        {
            try
            {
                onLoad?.Invoke((context.ModalId, context.EnterModal));
                ThrowIfContainerDestroyed();

                _loadedModalOwner.MarkInitializationStarted(context.EnterModal);
                await context.EnterModal.AfterLoad((RectTransform)transform);
                ThrowIfContainerDestroyed();

                await _lifecycleHandler.BeforePush(context);
                ThrowIfContainerDestroyed();
            }
            catch
            {
                // Hide it now because it is not destroyed until Cleanup finishes.
                context.EnterModal.CancelEnter();
                if (context.EnterModal == null)
                    _loadedModalOwner.Hide(context.EnterModal);

                _loadedModalOwner.CleanupAndReleaseAsync(context.EnterModal, () => IsDestroyed).Forget();
                throw;
            }
        }

        private async Awaitable PopToDestinationAsync(bool playAnimation, string destinationModalId)
        {
            ThrowIfContainerDestroyed();

            var popCount = ModalPopContext.CalculatePopCount(_orderedModalIds, destinationModalId);
            await PopAsync(playAnimation, popCount);
        }

        private async Awaitable PopAsync(bool playAnimation, int popCount = 1)
        {
            ThrowIfContainerDestroyed();

            if (popCount < 1)
                throw new ArgumentOutOfRangeException(nameof(popCount), popCount,
                    "Cannot transition because the pop count is less than 1.");

            if (_orderedModalIds.Count < popCount)
                throw new ArgumentOutOfRangeException(nameof(popCount), popCount,
                    "Cannot transition because the modal count is less than the pop count.");

            if (IsInTransition)
                throw new InvalidOperationException(
                    "Cannot transition because the screen is already in transition.");

            _transitionHandler.Begin();

            var transitionExceptions = new List<Exception>();
            var removedModals = new List<Modal>();
            try
            {
                var context = ModalPopContext.Create(_orderedModalIds, _modals, popCount);

                // Pop is never rolled back. Even if any of the steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(await _lifecycleHandler.ExecutePop(context, playAnimation));

                if (!IsDestroyed)
                {
                    foreach (var exitModal in context.ExitModals)
                        if (exitModal != null)
                            exitModal.gameObject.SetActive(false);

                    foreach (var exitModalId in context.ExitModalIds)
                        RemoveFromHistory(exitModalId);

                    removedModals.AddRange(context.ExitModals);
                }
            }
            catch (Exception exception)
            {
                transitionExceptions.Add(exception);
            }
            finally
            {
                _transitionHandler.End(transitionExceptions);
            }

            if (IsDestroyed)
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedExceptionFromTransitionExceptions(
                    transitionExceptions);

            // Resource cleanup isn't tied to the transition itself, so it should be handled asynchronously in the background.
            _loadedModalOwner.CleanupAndReleaseAsync(removedModals, () => IsDestroyed).Forget();

            ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(transitionExceptions);
        }

        private void ThrowIfContainerDestroyed()
        {
            if (IsDestroyed)
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedException();
        }

        private void RemoveFromHistory(string modalId)
        {
            _modals.Remove(modalId);
            _orderedModalIds.Remove(modalId);
        }

        /// <summary>
        ///     Preload the resource.
        ///     If it fails, the resource is released automatically, so the same key can be preloaded again.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentNullException"></exception>
        /// <exception cref="InvalidOperationException">The resource has already been preloaded.</exception>
        /// <exception cref="OperationCanceledException">
        ///     The resource was released by <see cref="ReleasePreloaded" /> before the load finished,
        ///     or the container has been destroyed.
        /// </exception>
        public Awaitable Preload(string resourceKey)
        {
            return ResourcePreloader.Preload(resourceKey, () => AssetLoader);
        }

        public bool IsPreloadRequested(string resourceKey)
        {
            return ResourcePreloader.IsPreloadRequested(resourceKey);
        }

        public bool IsPreloaded(string resourceKey)
        {
            return ResourcePreloader.IsPreloaded(resourceKey);
        }

        public void ReleasePreloaded(string resourceKey)
        {
            ResourcePreloader.ReleasePreloaded(resourceKey);
        }

        /// <summary>
        ///     Loads the modal and adds it to <see cref="_loadedModalOwner" />.
        ///     If it fails, nothing remains in the scene and the asset is released.
        /// </summary>
        private async Awaitable<Modal> LoadModalAsync(Type modalType, string resourceKey)
        {
            ThrowIfContainerDestroyed();

            var assetHandle = await AssetLoader.LoadUntilCanceledAsync<GameObject>(resourceKey,
                _destroyCancellation.Token);

            // The load may finish in OnDestroy before it is canceled.
            if (IsDestroyed)
            {
                var cancellationException = ScreenTransitionExceptionHandler.CreateContainerDestroyedException();
                assetHandle.DisposeAndLogException();
                throw cancellationException;
            }

            return _loadedModalOwner.InstantiateAndTrack(assetHandle, modalType, resourceKey);
        }
    }
}
