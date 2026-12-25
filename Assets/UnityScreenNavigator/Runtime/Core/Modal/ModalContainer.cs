using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace UnityScreenNavigator
{
    [RequireComponent(typeof(RectMask2D))]
    public sealed class ModalContainer : MonoBehaviour, IScreenContainer
    {
#if UNITY_6000_5_OR_NEWER
        private static readonly Dictionary<EntityId, ModalContainer> InstanceCacheByTransform = new();
#else
        private static readonly Dictionary<int, ModalContainer> InstanceCacheByTransform = new();
#endif

        private static readonly Dictionary<string, ModalContainer> InstanceCacheByName = new();

        [SerializeField] private string _name;

        [SerializeField] private ModalBackdropStrategy _backdropStrategy = ModalBackdropStrategy.GeneratePerModal;

        [SerializeField] private ModalBackdrop _overrideBackdropPrefab;

        private readonly List<IModalContainerCallbackReceiver> _callbackReceivers = new();

        // All the modals that the container has to destroy. In addition to the modals in the history,
        // this includes the modal being pushed and the modals waiting for Cleanup after leaving the history.
        private readonly Dictionary<Modal, LoadedModal> _loadedModals = new();

        private readonly Dictionary<string, Modal> _modals = new();

        private readonly List<string> _orderedModalIds = new();

        // The key is the resource key. This includes the resources that are still being loaded.
        private readonly Dictionary<string, PreloadedResource> _preloadedResources = new();

        private IAssetLoader _assetLoader;

        private IModalBackdropHandler _backdropHandler;

        private ModalBackdrop _backdropPrefab;
        private CanvasGroup _canvasGroup;
        private bool _isDestroyed;
        private ModalLifecycleHandler _lifecycleHandler;
        private ScreenContainerTransitionHandler _transitionHandler;
        public static List<ModalContainer> Instances { get; } = new();

        // The container is not yet equal to null in OnDestroy, but the transition may resume synchronously there.
        private bool IsDestroyed => _isDestroyed || this == null;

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
            if (!string.IsNullOrWhiteSpace(_name)) InstanceCacheByName.Add(_name, this);

            _backdropPrefab = _overrideBackdropPrefab
                ? _overrideBackdropPrefab
                : UnityScreenNavigatorSettings.Instance.ModalBackdropPrefab;

            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            _backdropHandler = ModalBackdropHandlerFactory.Create(_backdropStrategy, _backdropPrefab);
            _transitionHandler = new ScreenContainerTransitionHandler(this);
            _lifecycleHandler = new ModalLifecycleHandler(
                (RectTransform)transform,
                _callbackReceivers,
                _backdropHandler,
                () => IsDestroyed);

            // Add last so that a container whose Awake failed is not in Instances.
            Instances.Add(this);
        }

        private void OnDestroy()
        {
            _isDestroyed = true;

            try
            {
                // Release the modals in the history first, in the order they are stacked.
                var loadedModalsInHistory = _orderedModalIds.Select(modalId => _loadedModals[_modals[modalId]]).ToArray();
                var remainingLoadedModals = _loadedModals.Values.Except(loadedModalsInHistory);

                // Enumerate a copy because Cleanup may complete the release of another modal.
                foreach (var loadedModal in loadedModalsInHistory.Concat(remainingLoadedModals).ToArray())
                {
                    if (UnityScreenNavigatorSettings.Instance.CallCleanupWhenDestroy && loadedModal.NeedsCleanup)
                    {
                        loadedModal.NeedsCleanup = false;
                        loadedModal.Modal.BeforeReleaseAndForget();
                    }

                    DestroyModalAndReleaseAsset(loadedModal.Modal);
                }

                // The backdrops remain in the scene if only the component of the container is destroyed.
                // Null if Awake failed before creating it.
                _backdropHandler?.DestroyAllBackdrops();

                _modals.Clear();
                _orderedModalIds.Clear();

                InstanceCacheByName.Remove(_name);
                RemoveFromInstanceCacheByTransform();
            }
            finally
            {
                // Release them after the modals because Cleanup of a modal may call ReleasePreloaded.
                ReleaseAllPreloadedResources();

                Instances.Remove(this);

                // Null if Awake failed before creating it.
                _transitionHandler?.End();
            }
        }

        private void RemoveFromInstanceCacheByTransform()
        {
#if UNITY_6000_5_OR_NEWER
            var keysToRemove = new List<EntityId>();
#else
            var keysToRemove = new List<int>();
#endif
            foreach (var cache in InstanceCacheByTransform)
                if (Equals(cache.Value))
                    keysToRemove.Add(cache.Key);

            foreach (var keyToRemove in keysToRemove) InstanceCacheByTransform.Remove(keyToRemove);
        }

        /// <summary>
        ///     True if in transition.
        /// </summary>
        public bool IsInTransition => _transitionHandler.IsInTransition;

        public bool Interactable
        {
            get => _canvasGroup.interactable;
            set => _canvasGroup.interactable = value;
        }

        /// <summary>
        ///     Get the <see cref="ModalContainer" /> that manages the modal to which <see cref="transform" /> belongs.
        /// </summary>
        /// <param name="transform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="transform" />.</param>
        /// <returns></returns>
        public static ModalContainer Of(Transform transform, bool useCache = true)
        {
            return Of((RectTransform)transform, useCache);
        }

        /// <summary>
        ///     Get the <see cref="ModalContainer" /> that manages the modal to which <see cref="rectTransform" /> belongs.
        /// </summary>
        /// <param name="rectTransform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="rectTransform" />.</param>
        /// <returns></returns>
        public static ModalContainer Of(RectTransform rectTransform, bool useCache = true)
        {
#if UNITY_6000_5_OR_NEWER
            var id = rectTransform.GetEntityId();
#else
            var id = rectTransform.GetInstanceID();
#endif
            if (useCache && InstanceCacheByTransform.TryGetValue(id, out var container)) return container;

            container = rectTransform.GetComponentInParent<ModalContainer>();
            if (container != null)
            {
                InstanceCacheByTransform.Add(id, container);
                return container;
            }

            return null;
        }

        /// <summary>
        ///     Find the <see cref="ModalContainer" /> of <see cref="containerName" />.
        /// </summary>
        /// <param name="containerName"></param>
        /// <returns></returns>
        public static ModalContainer Find(string containerName)
        {
            if (InstanceCacheByName.TryGetValue(containerName, out var instance)) return instance;

            return null;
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
        /// <param name="loadAsync"></param>
        /// <param name="onLoad"></param>
        /// <returns></returns>
        public Awaitable Push(
            string resourceKey,
            bool playAnimation,
            string modalId = null,
            bool loadAsync = true,
            Action<(string modalId, Modal modal)> onLoad = null
        )
        {
            return LogTransitionExceptionsAndRethrow(PushAsync(typeof(Modal),
                resourceKey,
                playAnimation,
                onLoad,
                loadAsync,
                modalId));
        }

        /// <summary>
        ///     Push new modal.
        /// </summary>
        /// <param name="modalType"></param>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="modalId"></param>
        /// <param name="loadAsync"></param>
        /// <param name="onLoad"></param>
        /// <returns></returns>
        public Awaitable Push(
            Type modalType,
            string resourceKey,
            bool playAnimation,
            string modalId = null,
            bool loadAsync = true,
            Action<(string modalId, Modal modal)> onLoad = null
        )
        {
            return LogTransitionExceptionsAndRethrow(PushAsync(modalType,
                resourceKey,
                playAnimation,
                onLoad,
                loadAsync,
                modalId));
        }

        /// <summary>
        ///     Push new modal.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="modalId"></param>
        /// <param name="loadAsync"></param>
        /// <param name="onLoad"></param>
        /// <typeparam name="TModal"></typeparam>
        /// <returns></returns>
        public Awaitable Push<TModal>(
            string resourceKey,
            bool playAnimation,
            string modalId = null,
            bool loadAsync = true,
            Action<(string modalId, TModal modal)> onLoad = null
        )
            where TModal : Modal
        {
            return LogTransitionExceptionsAndRethrow(PushAsync(typeof(TModal),
                resourceKey,
                playAnimation,
                x => onLoad?.Invoke((x.modalId, (TModal)x.modal)),
                loadAsync,
                modalId));
        }

        /// <summary>
        ///     Pop modals.
        /// </summary>
        /// <param name="playAnimation"></param>
        /// <param name="popCount"></param>
        /// <returns></returns>
        public Awaitable Pop(bool playAnimation, int popCount = 1)
        {
            return LogTransitionExceptionsAndRethrow(PopAsync(playAnimation, popCount));
        }

        /// <summary>
        ///     Pop modals.
        /// </summary>
        /// <param name="playAnimation"></param>
        /// <param name="destinationModalId"></param>
        /// <returns></returns>
        public Awaitable Pop(bool playAnimation, string destinationModalId)
        {
            var popCount = 0;
            for (var i = _orderedModalIds.Count - 1; i >= 0; i--)
            {
                var modalId = _orderedModalIds[i];
                if (modalId == destinationModalId)
                    break;

                popCount++;
            }

            if (popCount == _orderedModalIds.Count)
                throw new Exception($"The modal with id '{destinationModalId}' is not found.");

            return LogTransitionExceptionsAndRethrow(PopAsync(playAnimation, popCount));
        }

        private async Awaitable PushAsync(
            Type modalType,
            string resourceKey,
            bool playAnimation,
            Action<(string modalId, Modal modal)> onLoad = null,
            bool loadAsync = true,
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
            try
            {
                // If the user explicitly specifies modalId, use it, otherwise generate it
                modalId ??= Guid.NewGuid().ToString();

                var enterModal = await LoadModalAsync(modalType, resourceKey, loadAsync);
                var context = ModalPushContext.Create(modalId, enterModal, _orderedModalIds, _modals);
                await PreparePushAsync(context, onLoad);

                // The transition is committed here. Even if the subsequent steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(
                    await _lifecycleHandler.PushAndCollectExceptions(context, playAnimation));
                if (!IsDestroyed)
                    transitionExceptions.AddRange(
                        _lifecycleHandler.AfterPushAndCollectExceptions(context, playAnimation));

                if (!IsDestroyed)
                {
                    _modals.Add(context.ModalId, context.EnterModal);
                    _orderedModalIds.Add(context.ModalId);
                }
            }
            catch (Exception exception)
            {
                transitionExceptions.Add(exception);
            }
            finally
            {
                _transitionHandler.End();
            }

            if (IsDestroyed)
                throw await CreateContainerDestroyedExceptionAsync(transitionExceptions);

            await ThrowFlattenedExceptions(transitionExceptions);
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

                _loadedModals[context.EnterModal].NeedsCleanup = true;
                await _lifecycleHandler.AfterLoad(context);
                ThrowIfContainerDestroyed();

                await _lifecycleHandler.BeforePush(context);
                ThrowIfContainerDestroyed();
            }
            catch
            {
                // Hide it now because it is not destroyed until Cleanup finishes.
                if (context.EnterModal != null)
                    context.EnterModal.gameObject.SetActive(false);

                CleanupAndReleaseAsync(new[] { context.EnterModal }).Forget();
                throw;
            }
        }

        private async Awaitable PopAsync(bool playAnimation, int popCount = 1)
        {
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
                transitionExceptions.AddRange(await _lifecycleHandler.BeforePopAndCollectExceptions(context));
                if (!IsDestroyed)
                    transitionExceptions.AddRange(
                        await _lifecycleHandler.PopAndCollectExceptions(context, playAnimation));
                if (!IsDestroyed)
                    transitionExceptions.AddRange(
                        _lifecycleHandler.AfterPopAndCollectExceptions(context, playAnimation));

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
            finally
            {
                _transitionHandler.End();
            }

            if (IsDestroyed)
                throw await CreateContainerDestroyedExceptionAsync(transitionExceptions);

            // Resource cleanup isn't tied to the transition itself, so it should be handled asynchronously in the background.
            CleanupAndReleaseAsync(removedModals).Forget();

            await ThrowFlattenedExceptions(transitionExceptions);
        }

        /// <summary>
        ///     Unity drops the exception of an <see cref="Awaitable" /> that nobody awaits, so log it before passing it to the caller.
        ///     The cancellation by the destruction of the container is not logged because it also happens
        ///     when the scene is unloaded normally.
        /// </summary>
        private async Awaitable LogTransitionExceptionsAndRethrow(Awaitable transition)
        {
            try
            {
                await transition;
            }
            catch (OperationCanceledException) when (IsDestroyed)
            {
                throw;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                throw;
            }
        }

        /// <summary>
        ///     Throws the exceptions by the same rules as <see cref="LifecycleEventExecutor.ThrowCollectedExceptions" />,
        ///     but does not nest <see cref="AggregateException" /> even if multiple lifecycle events of a modal fail.
        /// </summary>
        private static async Awaitable ThrowFlattenedExceptions(IReadOnlyList<Exception> exceptions)
        {
            try
            {
                await LifecycleEventExecutor.ThrowCollectedExceptions(exceptions);
            }
            catch (AggregateException aggregateException)
            {
                throw aggregateException.Flatten();
            }
        }

        /// <summary>
        ///     Creates the only exception that is passed to the caller when the container is destroyed during the transition.
        ///     The exceptions collected until then are set to <see cref="Exception.InnerException" />.
        /// </summary>
        private static async Awaitable<OperationCanceledException> CreateContainerDestroyedExceptionAsync(
            IReadOnlyList<Exception> transitionExceptions
        )
        {
            try
            {
                await ThrowFlattenedExceptions(transitionExceptions);
            }
            catch (OperationCanceledException)
            {
                // The exception created below represents the cancellation, so there is no failure to add.
            }
            catch (Exception exception)
            {
                return CreateContainerDestroyedException(exception);
            }

            return CreateContainerDestroyedException();
        }

        private void RemoveFromHistory(string modalId)
        {
            _modals.Remove(modalId);
            _orderedModalIds.Remove(modalId);
        }

        /// <summary>
        ///     Executes Cleanup of the modals in order, and destroys each modal after its Cleanup finishes.
        ///     The exceptions are logged so that the remaining modals are always released.
        /// </summary>
        private async Awaitable CleanupAndReleaseAsync(IReadOnlyList<Modal> modals)
        {
            foreach (var modal in modals)
            {
                // If the container is destroyed while waiting for Cleanup, OnDestroy releases the remaining modals.
                if (!_loadedModals.TryGetValue(modal, out var loadedModal))
                    continue;

                if (loadedModal.NeedsCleanup)
                {
                    loadedModal.NeedsCleanup = false;
                    try
                    {
                        await modal.BeforeRelease();
                    }
                    catch (OperationCanceledException) when (IsDestroyed)
                    {
                        // The cancellation by the destruction of the container also happens when the scene is unloaded normally.
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                    }
                }

                DestroyModalAndReleaseAsset(modal);
            }
        }

        /// <summary>
        ///     Does nothing if the modal has already been released, so that the asset is released only once
        ///     even if the container is destroyed while waiting for Cleanup.
        /// </summary>
        private void DestroyModalAndReleaseAsset(Modal modal)
        {
            if (!_loadedModals.Remove(modal, out var loadedModal))
                return;

            if (modal != null)
                Destroy(modal.gameObject);
            ReleaseAsset(loadedModal.AssetLoader, loadedModal.AssetLoadHandle);
        }

        private static void ReleaseAsset(IAssetLoader assetLoader, AssetLoadHandle<GameObject> assetLoadHandle)
        {
            try
            {
                assetLoader.Release(assetLoadHandle);
            }
            catch (Exception exception)
            {
                // Log it here so that it neither replaces the exception of the transition nor stops releasing the other modals.
                Debug.LogException(exception);
            }
        }

        private void ThrowIfContainerDestroyed()
        {
            if (IsDestroyed)
                throw CreateContainerDestroyedException();
        }

        private static OperationCanceledException CreateContainerDestroyedException(Exception innerException = null)
        {
            return new OperationCanceledException(
                "The transition was canceled because the container has been destroyed.", innerException);
        }

        /// <summary>
        ///     Preload the resource.
        ///     If it fails, the resource is released automatically, so the same key can be preloaded again.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="loadAsync"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentNullException"></exception>
        /// <exception cref="InvalidOperationException">The resource has already been preloaded.</exception>
        /// <exception cref="OperationCanceledException">
        ///     The resource was released by <see cref="ReleasePreloaded" /> before the load finished,
        ///     or the container has been destroyed.
        /// </exception>
        public Awaitable Preload(string resourceKey, bool loadAsync = true)
        {
            return LogPreloadExceptionsAndRethrow(PreloadAsync(resourceKey, loadAsync));
        }

        private async Awaitable PreloadAsync(string resourceKey, bool loadAsync = true)
        {
            if (IsDestroyed)
                throw CreatePreloadCanceledException();

            if (_preloadedResources.ContainsKey(resourceKey))
                throw new InvalidOperationException(
                    $"The resource with key \"${resourceKey}\" has already been preloaded.");

            // AssetLoader may be replaced before the release, so keep the one that loads the asset.
            var assetLoader = AssetLoader;
            var assetLoadHandle = loadAsync
                ? assetLoader.LoadAsync<GameObject>(resourceKey)
                : assetLoader.Load<GameObject>(resourceKey);
            var preloadedResource = new PreloadedResource(assetLoader, assetLoadHandle);
            _preloadedResources.Add(resourceKey, preloadedResource);

            try
            {
                // Stop waiting once the handle is released, because the asset loader may never complete it after that.
                while (!assetLoadHandle.IsDone)
                {
                    await Awaitable.NextFrameAsync();

                    if (IsDestroyed || !IsRegisteredAsPreloaded(resourceKey, preloadedResource))
                        throw CreatePreloadCanceledException();
                }

                await assetLoadHandle.WaitForCompletionAsync();
            }
            catch
            {
                // If it has already been released, another preload may be using the same key.
                if (IsRegisteredAsPreloaded(resourceKey, preloadedResource))
                {
                    _preloadedResources.Remove(resourceKey);
                    ReleaseAsset(assetLoader, assetLoadHandle);
                }

                throw;
            }
        }

        public bool IsPreloadRequested(string resourceKey)
        {
            return _preloadedResources.ContainsKey(resourceKey);
        }

        public bool IsPreloaded(string resourceKey)
        {
            if (!_preloadedResources.TryGetValue(resourceKey, out var preloadedResource)) return false;

            return preloadedResource.AssetLoadHandle.Status == AssetLoadStatus.Success;
        }

        public void ReleasePreloaded(string resourceKey)
        {
            if (!_preloadedResources.Remove(resourceKey, out var preloadedResource))
                throw new InvalidOperationException($"The resource with key \"${resourceKey}\" is not preloaded.");

            preloadedResource.AssetLoader.Release(preloadedResource.AssetLoadHandle);
        }

        private void ReleaseAllPreloadedResources()
        {
            var preloadedResources = _preloadedResources.Values.ToArray();
            _preloadedResources.Clear();

            foreach (var preloadedResource in preloadedResources)
                ReleaseAsset(preloadedResource.AssetLoader, preloadedResource.AssetLoadHandle);
        }

        /// <summary>
        ///     Returns false if the resource has been released, even if another preload is using the same key.
        /// </summary>
        private bool IsRegisteredAsPreloaded(string resourceKey, PreloadedResource preloadedResource)
        {
            return _preloadedResources.TryGetValue(resourceKey, out var registeredResource)
                   && ReferenceEquals(registeredResource, preloadedResource);
        }

        /// <summary>
        ///     Unity drops the exception of an <see cref="Awaitable" /> that nobody awaits, so log it before passing it to the caller.
        ///     The cancellation by the destruction of the container is not logged because it also happens
        ///     when the scene is unloaded normally.
        /// </summary>
        private async Awaitable LogPreloadExceptionsAndRethrow(Awaitable preload)
        {
            try
            {
                await preload;
            }
            catch (OperationCanceledException) when (IsDestroyed)
            {
                throw;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                throw;
            }
        }

        private OperationCanceledException CreatePreloadCanceledException()
        {
            return new OperationCanceledException(
                IsDestroyed
                    ? "The preload was canceled because the container has been destroyed."
                    : "The preload was canceled because the resource has been released.");
        }

        /// <summary>
        ///     Loads the modal and adds it to <see cref="_loadedModals" />.
        ///     If it fails, nothing remains in the scene and the asset is released.
        /// </summary>
        private async Awaitable<Modal> LoadModalAsync(Type modalType, string resourceKey, bool loadAsync)
        {
            // AssetLoader may be replaced before the release, so keep the one that loads the asset.
            var assetLoader = AssetLoader;
            var assetLoadHandle = loadAsync
                ? assetLoader.LoadAsync<GameObject>(resourceKey)
                : assetLoader.Load<GameObject>(resourceKey);

            GameObject instance = null;
            try
            {
                await assetLoadHandle.WaitForCompletionAsync();
                ThrowIfContainerDestroyed();

                instance = Instantiate(assetLoadHandle.Result);
                if (!instance.TryGetComponent(modalType, out var c))
                    c = instance.AddComponent(modalType);

                // AddComponent returns null if the prefab already has another type of modal.
                if (!(c is Modal modal))
                    throw new InvalidCastException(
                        $"The component of type '{modalType}' could not be obtained as a modal from the resource '{resourceKey}'.");

                _loadedModals.Add(modal, new LoadedModal(modal, assetLoader, assetLoadHandle));
                return modal;
            }
            catch
            {
                if (instance != null)
                    Destroy(instance);
                ReleaseAsset(assetLoader, assetLoadHandle);
                throw;
            }
        }

        private sealed class LoadedModal
        {
            public LoadedModal(Modal modal, IAssetLoader assetLoader, AssetLoadHandle<GameObject> assetLoadHandle)
            {
                Modal = modal;
                AssetLoader = assetLoader;
                AssetLoadHandle = assetLoadHandle;
            }

            public Modal Modal { get; }
            public IAssetLoader AssetLoader { get; }
            public AssetLoadHandle<GameObject> AssetLoadHandle { get; }

            /// <summary>
            ///     True from the start of the initialization until the start of Cleanup.
            /// </summary>
            public bool NeedsCleanup { get; set; }
        }

        private sealed class PreloadedResource
        {
            public PreloadedResource(IAssetLoader assetLoader, AssetLoadHandle<GameObject> assetLoadHandle)
            {
                AssetLoader = assetLoader;
                AssetLoadHandle = assetLoadHandle;
            }

            public IAssetLoader AssetLoader { get; }
            public AssetLoadHandle<GameObject> AssetLoadHandle { get; }
        }
    }
}
