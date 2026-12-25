using System;
using System.Collections.Generic;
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

        private readonly Dictionary<string, AssetLoadHandle<GameObject>> _assetLoadHandles = new();

        private readonly List<IModalContainerCallbackReceiver> _callbackReceivers = new();

        private readonly Dictionary<string, Modal> _modals = new();

        private readonly List<string> _orderedModalIds = new();

        private readonly Dictionary<string, AssetLoadHandle<GameObject>> _preloadedResourceHandles = new();

        private IAssetLoader _assetLoader;

        private IModalBackdropHandler _backdropHandler;

        private ModalBackdrop _backdropPrefab;
        private CanvasGroup _canvasGroup;
        private ModalLifecycleHandler _lifecycleHandler;
        private ScreenContainerTransitionHandler _transitionHandler;
        public static List<ModalContainer> Instances { get; } = new();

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
                _backdropHandler);

            // Add last so that a container whose Awake failed is not in Instances.
            Instances.Add(this);
        }

        private void OnDestroy()
        {
            try
            {
                foreach (var modalId in _orderedModalIds)
                {
                    var modal = _modals[modalId];
                    var assetLoadHandle = _assetLoadHandles[modalId];

                    if (UnityScreenNavigatorSettings.Instance.CallCleanupWhenDestroy)
                        modal.BeforeReleaseAndForget();
                    Destroy(modal.gameObject);
                    AssetLoader.Release(assetLoadHandle);
                }

                _assetLoadHandles.Clear();
                _orderedModalIds.Clear();

                InstanceCacheByName.Remove(_name);
                RemoveFromInstanceCacheByTransform();
            }
            finally
            {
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
            return PushAsync(typeof(Modal),
                resourceKey,
                playAnimation,
                onLoad,
                loadAsync,
                modalId).LogExceptionsAndRethrow();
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
            return PushAsync(modalType,
                resourceKey,
                playAnimation,
                onLoad,
                loadAsync,
                modalId).LogExceptionsAndRethrow();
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
            return PushAsync(typeof(TModal),
                resourceKey,
                playAnimation,
                x => onLoad?.Invoke((x.modalId, (TModal)x.modal)),
                loadAsync,
                modalId).LogExceptionsAndRethrow();
        }

        /// <summary>
        ///     Pop modals.
        /// </summary>
        /// <param name="playAnimation"></param>
        /// <param name="popCount"></param>
        /// <returns></returns>
        public Awaitable Pop(bool playAnimation, int popCount = 1)
        {
            return PopAsync(playAnimation, popCount).LogExceptionsAndRethrow();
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

            return PopAsync(playAnimation, popCount).LogExceptionsAndRethrow();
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

            _transitionHandler.Begin();

            // If the user explicitly specifies modalId, use it, otherwise generate it
            modalId ??= Guid.NewGuid().ToString();

            Modal modal = null;
            await LoadModalAsync(modalType,
                resourceKey,
                loadAsync,
                (m, lh) =>
                {
                    modal = m;
                    _assetLoadHandles.Add(modalId, lh);
                    onLoad?.Invoke((modalId, m));
                }).LogExceptionsAndStayPending();

            var context = ModalPushContext.Create(modalId, modal, _orderedModalIds, _modals);

            await _lifecycleHandler.AfterLoad(context).LogExceptionsAndStayPending();

            await _lifecycleHandler.BeforePush(context).LogExceptionsAndStayPending();

            await _lifecycleHandler.Push(context, playAnimation).LogExceptionsAndStayPending();

            _lifecycleHandler.AfterPush(context);

            _modals.Add(context.ModalId, context.EnterModal);
            _orderedModalIds.Add(context.ModalId);

            _transitionHandler.End();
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

            var context = ModalPopContext.Create(_orderedModalIds, _modals, popCount);

            await _lifecycleHandler.BeforePop(context).LogExceptionsAndStayPending();

            await _lifecycleHandler.Pop(context, playAnimation).LogExceptionsAndStayPending();

            _lifecycleHandler.AfterPop(context);

            for (var i = 0; i < context.ExitModalIds.Count; i++)
            {
                var exitModal = context.ExitModals[i];
                var exitModalId = context.ExitModalIds[i];

                exitModal.gameObject.SetActive(false);
                _modals.Remove(exitModalId);
                _orderedModalIds.Remove(exitModalId);
            }

            _transitionHandler.End();

            // Resource cleanup isn't tied to the transition itself, so it should be handled asynchronously in the background.
            AfterPopAsync(context).LogExceptionsAndContinue().Forget();
        }

        private async Awaitable AfterPopAsync(
            ModalPopContext context
        )
        {
            await _lifecycleHandler.AfterPopAsync(context);
            if (this == null)
                return;

            for (var i = 0; i < context.ExitModalIds.Count; i++)
            {
                var exitModalId = context.ExitModalIds[i];
                var exitModal = context.ExitModals[i];
                var loadHandle = _assetLoadHandles[exitModalId];

                Destroy(exitModal.gameObject);
                AssetLoader.Release(loadHandle);
                _assetLoadHandles.Remove(exitModalId);
            }
        }

        public Awaitable Preload(string resourceKey, bool loadAsync = true)
        {
            return PreloadAsync(resourceKey, loadAsync).LogExceptionsAndRethrow();
        }

        private async Awaitable PreloadAsync(string resourceKey, bool loadAsync = true)
        {
            if (_preloadedResourceHandles.ContainsKey(resourceKey))
                throw new InvalidOperationException(
                    $"The resource with key \"${resourceKey}\" has already been preloaded.");

            var assetLoadHandle = loadAsync
                ? AssetLoader.LoadAsync<GameObject>(resourceKey)
                : AssetLoader.Load<GameObject>(resourceKey);
            _preloadedResourceHandles.Add(resourceKey, assetLoadHandle);

            await assetLoadHandle.WaitForCompletionAsync();
        }

        public bool IsPreloadRequested(string resourceKey)
        {
            return _preloadedResourceHandles.ContainsKey(resourceKey);
        }

        public bool IsPreloaded(string resourceKey)
        {
            if (!_preloadedResourceHandles.TryGetValue(resourceKey, out var handle)) return false;

            return handle.Status == AssetLoadStatus.Success;
        }

        public void ReleasePreloaded(string resourceKey)
        {
            if (!_preloadedResourceHandles.ContainsKey(resourceKey))
                throw new InvalidOperationException($"The resource with key \"${resourceKey}\" is not preloaded.");

            var handle = _preloadedResourceHandles[resourceKey];
            AssetLoader.Release(handle);
        }

        private async Awaitable LoadModalAsync(
            Type modalType,
            string resourceKey,
            bool loadAsync,
            Action<Modal, AssetLoadHandle<GameObject>> onLoaded
        )
        {
            var assetLoadHandle = loadAsync
                ? AssetLoader.LoadAsync<GameObject>(resourceKey)
                : AssetLoader.Load<GameObject>(resourceKey);

            await assetLoadHandle.WaitForCompletionAsync();

            var instance = Instantiate(assetLoadHandle.Result);
            if (!instance.TryGetComponent(modalType, out var c))
                c = instance.AddComponent(modalType);

            var modal = (Modal)c;
            onLoaded?.Invoke(modal, assetLoadHandle);
        }
    }
}
