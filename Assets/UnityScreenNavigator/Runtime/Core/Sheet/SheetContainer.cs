using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UnityScreenNavigator
{
    [RequireComponent(typeof(RectMask2D))]
    public sealed class SheetContainer : MonoBehaviour, IScreenContainer
    {
#if UNITY_6000_5_OR_NEWER
        private static readonly Dictionary<EntityId, SheetContainer> InstanceCacheByTransform =
            new Dictionary<EntityId, SheetContainer>();
#else
        private static readonly Dictionary<int, SheetContainer> InstanceCacheByTransform =
            new Dictionary<int, SheetContainer>();
#endif

        private static readonly Dictionary<string, SheetContainer> InstanceCacheByName =
            new Dictionary<string, SheetContainer>();

        [SerializeField] private string _name;

        private readonly Dictionary<string, AssetLoadHandle<GameObject>> _assetLoadHandles
            = new Dictionary<string, AssetLoadHandle<GameObject>>();

        private readonly List<ISheetContainerCallbackReceiver> _callbackReceivers =
            new List<ISheetContainerCallbackReceiver>();

        private readonly Dictionary<string, string> _sheetNameToId = new Dictionary<string, string>();
        private readonly Dictionary<string, Sheet> _sheets = new Dictionary<string, Sheet>();

        private IAssetLoader _assetLoader;
        private CanvasGroup _canvasGroup;
        public static List<SheetContainer> Instances { get; } = new List<SheetContainer>();

        private ScreenContainerTransitionHandler _transitionHandler;
        private SheetLifecycleHandler _lifecycleHandler;

        /// <summary>
        ///     By default, <see cref="IAssetLoader" /> in <see cref="UnityScreenNavigatorSettings" /> is used.
        ///     If this property is set, it is used instead.
        /// </summary>
        public IAssetLoader AssetLoader
        {
            get => _assetLoader ?? UnityScreenNavigatorSettings.Instance.AssetLoader;
            set => _assetLoader = value;
        }

        public string ActiveSheetId { get; private set; }

        public Sheet ActiveSheet
        {
            get
            {
                if (ActiveSheetId == null)
                    return null;

                return _sheets[ActiveSheetId];
            }
        }

        /// <summary>
        ///     True if in transition.
        /// </summary>
        public bool IsInTransition => _transitionHandler.IsInTransition;

        /// <summary>
        ///     Registered sheets.
        /// </summary>
        public IReadOnlyDictionary<string, Sheet> Sheets => _sheets;

        public bool Interactable
        {
            get => _canvasGroup.interactable;
            set => _canvasGroup.interactable = value;
        }

        private void Awake()
        {
            _callbackReceivers.AddRange(GetComponents<ISheetContainerCallbackReceiver>());

            if (!string.IsNullOrWhiteSpace(_name)) InstanceCacheByName.Add(_name, this);
            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            _transitionHandler = new ScreenContainerTransitionHandler(this);
            _lifecycleHandler = new SheetLifecycleHandler((RectTransform)transform, _callbackReceivers);

            // Add last so that a container whose Awake failed is not in Instances.
            Instances.Add(this);
        }

        private void OnDestroy()
        {
            try
            {
                UnregisterAll();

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
        ///     Get the <see cref="SheetContainer" /> that manages the sheet to which <see cref="transform" /> belongs.
        /// </summary>
        /// <param name="transform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="transform" />.</param>
        /// <returns></returns>
        public static SheetContainer Of(Transform transform, bool useCache = true)
        {
            return Of((RectTransform)transform, useCache);
        }

        /// <summary>
        ///     Get the <see cref="SheetContainer" /> that manages the sheet to which <see cref="rectTransform" /> belongs.
        /// </summary>
        /// <param name="rectTransform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="rectTransform" />.</param>
        /// <returns></returns>
        public static SheetContainer Of(RectTransform rectTransform, bool useCache = true)
        {
#if UNITY_6000_5_OR_NEWER
            var hashCode = rectTransform.GetEntityId();
#else
            var hashCode = rectTransform.GetInstanceID();
#endif

            if (useCache && InstanceCacheByTransform.TryGetValue(hashCode, out var container)) return container;

            container = rectTransform.GetComponentInParent<SheetContainer>();
            if (container != null)
            {
                InstanceCacheByTransform.Add(hashCode, container);
                return container;
            }

            return null;
        }

        /// <summary>
        ///     Find the <see cref="SheetContainer" /> of <see cref="containerName" />.
        /// </summary>
        /// <param name="containerName"></param>
        /// <returns></returns>
        public static SheetContainer Find(string containerName)
        {
            if (InstanceCacheByName.TryGetValue(containerName, out var instance)) return instance;

            return null;
        }

        /// <summary>
        ///     Add a callback receiver.
        /// </summary>
        /// <param name="callbackReceiver"></param>
        public void AddCallbackReceiver(ISheetContainerCallbackReceiver callbackReceiver)
        {
            _callbackReceivers.Add(callbackReceiver);
        }

        /// <summary>
        ///     Remove a callback receiver.
        /// </summary>
        /// <param name="callbackReceiver"></param>
        public void RemoveCallbackReceiver(ISheetContainerCallbackReceiver callbackReceiver)
        {
            _callbackReceivers.Remove(callbackReceiver);
        }

        /// <summary>
        ///     Show a sheet.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <returns></returns>
        public Awaitable ShowByResourceKey(string resourceKey, bool playAnimation)
        {
            return ShowByResourceKeyAsync(resourceKey, playAnimation).LogExceptionsAndRethrow();
        }

        /// <summary>
        ///     Show a sheet.
        /// </summary>
        /// <param name="sheetId"></param>
        /// <param name="playAnimation"></param>
        /// <returns></returns>
        public Awaitable Show(string sheetId, bool playAnimation)
        {
            return ShowAsync(sheetId, playAnimation).LogExceptionsAndRethrow();
        }

        /// <summary>
        ///     Hide a sheet.
        /// </summary>
        /// <param name="playAnimation"></param>
        public Awaitable Hide(bool playAnimation)
        {
            return HideAsync(playAnimation).LogExceptionsAndRethrow();
        }

        /// <summary>
        ///     Register a sheet.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="onLoad"></param>
        /// <param name="loadAsync"></param>
        /// <param name="sheetId"></param>
        /// <returns>The ID of the registered sheet.</returns>
        /// <exception cref="ArgumentNullException"></exception>
        public Awaitable<string> Register(string resourceKey,
            Action<(string sheetId, Sheet sheet)> onLoad = null, bool loadAsync = true, string sheetId = null)
        {
            return RegisterAsync(typeof(Sheet), resourceKey, onLoad, loadAsync, sheetId).LogExceptionsAndRethrow();
        }

        /// <summary>
        ///     Register a sheet.
        /// </summary>
        /// <param name="sheetType"></param>
        /// <param name="resourceKey"></param>
        /// <param name="onLoad"></param>
        /// <param name="loadAsync"></param>
        /// <param name="sheetId"></param>
        /// <returns>The ID of the registered sheet.</returns>
        /// <exception cref="ArgumentNullException"></exception>
        public Awaitable<string> Register(Type sheetType, string resourceKey,
            Action<(string sheetId, Sheet sheet)> onLoad = null, bool loadAsync = true, string sheetId = null)
        {
            return RegisterAsync(sheetType, resourceKey, onLoad, loadAsync, sheetId).LogExceptionsAndRethrow();
        }

        /// <summary>
        ///     Register a sheet.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="onLoad"></param>
        /// <param name="loadAsync"></param>
        /// <param name="sheetId"></param>
        /// <returns>The ID of the registered sheet.</returns>
        /// <exception cref="ArgumentNullException"></exception>
        public Awaitable<string> Register<TSheet>(string resourceKey,
            Action<(string sheetId, TSheet sheet)> onLoad = null, bool loadAsync = true, string sheetId = null)
            where TSheet : Sheet
        {
            return RegisterAsync(typeof(TSheet), resourceKey, x => onLoad?.Invoke((x.sheetId, (TSheet)x.sheet)),
                loadAsync, sheetId).LogExceptionsAndRethrow();
        }

        private async Awaitable<string> RegisterAsync(Type sheetType, string resourceKey,
            Action<(string sheetId, Sheet sheet)> onLoad = null, bool loadAsync = true, string sheetId = null)
        {
            if (resourceKey == null)
                throw new ArgumentNullException(nameof(resourceKey));

            sheetId ??= Guid.NewGuid().ToString();

            Sheet sheet = null;
            await LoadSheetAsync(sheetType,
                resourceKey,
                loadAsync,
                (s, lh) =>
                {
                    sheet = s;
                    _sheets.Add(sheetId, sheet);
                    _sheetNameToId[resourceKey] = sheetId;
                    _assetLoadHandles.Add(sheetId, lh);
                    onLoad?.Invoke((sheetId, s));
                }).LogExceptionsAndStayPending();

            var context = new SheetRegisterContext(sheetId, sheet);

            await _lifecycleHandler.AfterLoad(context).LogExceptionsAndStayPending();

            // In v1 Register finished one frame after the initialization.
            await Awaitable.NextFrameAsync();
            return context.SheetId;
        }

        private async Awaitable ShowByResourceKeyAsync(string resourceKey, bool playAnimation)
        {
            var sheetId = _sheetNameToId[resourceKey];
            ThrowIfCannotShow(sheetId);

            await ShowAsync(sheetId, playAnimation).LogExceptionsAndStayPending();
        }

        private async Awaitable ShowAsync(string sheetId, bool playAnimation)
        {
            ThrowIfCannotShow(sheetId);

            var context = SheetShowContext.Create(sheetId, ActiveSheetId, _sheets);

            _transitionHandler.Begin();

            await _lifecycleHandler.BeforeShow(context).LogExceptionsAndStayPending();

            await _lifecycleHandler.Show(context, playAnimation).LogExceptionsAndStayPending();

            _lifecycleHandler.AfterShow(context);

            ActiveSheetId = sheetId;
            
            _transitionHandler.End();
        }

        private void ThrowIfCannotShow(string sheetId)
        {
            if (IsInTransition)
                throw new InvalidOperationException(
                    "Cannot transition because the screen is already in transition.");

            if (ActiveSheetId != null && ActiveSheetId == sheetId)
                throw new InvalidOperationException(
                    "Cannot transition because the sheet is already active.");
        }

        private async Awaitable HideAsync(bool playAnimation)
        {
            if (IsInTransition)
                throw new InvalidOperationException(
                    "Cannot transition because the screen is already in transition.");

            if (ActiveSheetId == null)
                throw new InvalidOperationException(
                    "Cannot transition because there is no active sheets.");

            _transitionHandler.Begin();

            var context = SheetHideContext.Create(_sheets[ActiveSheetId]);

            await _lifecycleHandler.BeforeHide(context).LogExceptionsAndStayPending();

            await _lifecycleHandler.Hide(context, playAnimation).LogExceptionsAndStayPending();

            _lifecycleHandler.AfterHide(context);

            ActiveSheetId = null;
            
            _transitionHandler.End();
        }

        /// <summary>
        ///     Destroy and release all sheets.
        /// </summary>
        public void UnregisterAll()
        {
            foreach (var sheet in _sheets.Values)
            {
                if (UnityScreenNavigatorSettings.Instance.CallCleanupWhenDestroy)
                    sheet.BeforeReleaseAndForget();
                Destroy(sheet.gameObject);
            }

            foreach (var assetLoadHandle in _assetLoadHandles.Values)
                AssetLoader.Release(assetLoadHandle);

            _assetLoadHandles.Clear();
        }

        private async Awaitable LoadSheetAsync(
            Type sheetType,
            string resourceKey,
            bool loadAsync,
            Action<Sheet, AssetLoadHandle<GameObject>> onLoaded
        )
        {
            var assetLoadHandle = loadAsync
                ? AssetLoader.LoadAsync<GameObject>(resourceKey)
                : AssetLoader.Load<GameObject>(resourceKey);

            await assetLoadHandle.WaitForCompletionAsync();

            var instance = Instantiate(assetLoadHandle.Result);
            if (!instance.TryGetComponent(sheetType, out var c))
                c = instance.AddComponent(sheetType);

            var sheet = (Sheet)c;
            onLoaded?.Invoke(sheet, assetLoadHandle);
        }
    }
}
