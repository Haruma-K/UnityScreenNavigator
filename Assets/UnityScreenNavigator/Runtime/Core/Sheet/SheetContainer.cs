using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace UnityScreenNavigator
{
    [RequireComponent(typeof(RectMask2D))]
    public sealed class SheetContainer : MonoBehaviour, IScreenContainer
    {
        private static readonly ContainerRegistry<SheetContainer> Registry = new();

        [SerializeField] private string _name;

        private readonly List<ISheetContainerCallbackReceiver> _callbackReceivers = new();

        // Avoid destroyCancellationToken because OnDestroy must release the sheets before canceling the load.
        private readonly CancellationTokenSource _destroyCancellation = new();

        // All the sheets that the container has to destroy. In addition to the registered sheets,
        // this includes the sheets waiting for Cleanup after their registration fails.
        private readonly LoadedScreenOwner<Sheet> _loadedSheetOwner =
            new("sheet", sheet => sheet.BeforeRelease());

        private readonly HashSet<string> _registeringSheetIds = new();

        // Sheet IDs for each resource key in registration order. ShowByResourceKey uses the last ID.
        private readonly Dictionary<string, List<string>> _sheetNameToIds = new();
        private readonly Dictionary<string, Sheet> _sheets = new();

        private IAssetLoader _assetLoader;
        private CanvasGroup _canvasGroup;
        private bool _interactable;
        private bool _isInteractionLocked;
        private bool _isDestroyed;
        private bool _isWatchingForDestructionBeforeAwake;
        private SheetLifecycleHandler _lifecycleHandler;
        private ScreenContainerTransitionHandler _transitionHandler;
        public static IReadOnlyList<SheetContainer> Instances => Registry.Instances;

        // The container is not yet equal to null in OnDestroy, but the registration or the transition may resume synchronously there.
        private bool IsDestroyed => _isDestroyed || this == null;

        /// <summary>
        ///     Defaults to the asset loader from <see cref="UnityScreenNavigatorSettings" />.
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

        public bool IsInTransition => _transitionHandler.IsInTransition;

        /// <summary>
        ///     Registered sheets.
        /// </summary>
        public IReadOnlyDictionary<string, Sheet> Sheets => _sheets;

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

        void IScreenContainer.SetInteractionLocked(bool locked)
        {
            _isInteractionLocked = locked;
            UpdateCanvasGroupInteractable();
        }

        private void UpdateCanvasGroupInteractable()
        {
            if (_canvasGroup != null)
                _canvasGroup.interactable = _interactable && !_isInteractionLocked;
        }

        private void Awake()
        {
            _callbackReceivers.AddRange(GetComponents<ISheetContainerCallbackReceiver>());

            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            _interactable = _canvasGroup.interactable;
            _lifecycleHandler = new SheetLifecycleHandler(_callbackReceivers, () => IsDestroyed);

            if (!string.IsNullOrWhiteSpace(_name)) Registry.AddName(_name, this);
            _transitionHandler = new ScreenContainerTransitionHandler(this);

            // The lock callback can finish a transition and start another one.
            Registry.AddInstance(this);
            _transitionHandler.InitializeInteractionLock();
        }

        private void OnDestroy()
        {
            // The watcher can also report destruction if Awake and OnDestroy occur in the same frame.
            if (_isDestroyed)
                return;

            _isDestroyed = true;
            _sheets.Clear();
            _sheetNameToIds.Clear();
            _registeringSheetIds.Clear();
            ActiveSheetId = null;

            try
            {
                _loadedSheetOwner.ReleaseAllAfterStartingCleanup();

                Registry.RemoveName(_name, this);
                Registry.RemoveFromTransformCache(this);
            }
            finally
            {
                Registry.RemoveInstance(this);

                _destroyCancellation.CancelAndLogException();

                // The transition handler is null if Awake failed before creating it.
                _transitionHandler?.End();

                // Restore the CanvasGroup when only the container component is destroyed.
                if (_isInteractionLocked)
                    ((IScreenContainer)this).SetInteractionLocked(false);
            }
        }

        /// <summary>
        ///     Looks for a <see cref="SheetContainer" /> on <paramref name="transform" /> or one of its ancestors.
        /// </summary>
        /// <param name="useCache">Use the cached result for <paramref name="transform" /> if available.</param>
        public static SheetContainer Of(Transform transform, bool useCache = true)
        {
            return Registry.Of(transform, useCache);
        }

        /// <summary>
        ///     Looks for a <see cref="SheetContainer" /> on <paramref name="rectTransform" /> or one of its ancestors.
        /// </summary>
        /// <param name="useCache">Use the cached result for <paramref name="rectTransform" /> if available.</param>
        public static SheetContainer Of(RectTransform rectTransform, bool useCache = true)
        {
            return Registry.Of(rectTransform, useCache);
        }

        public static SheetContainer Find(string containerName)
        {
            return Registry.Find(containerName);
        }

        public void AddCallbackReceiver(ISheetContainerCallbackReceiver callbackReceiver)
        {
            _callbackReceivers.Add(callbackReceiver);
        }

        public void RemoveCallbackReceiver(ISheetContainerCallbackReceiver callbackReceiver)
        {
            _callbackReceivers.Remove(callbackReceiver);
        }

        public Awaitable ShowByResourceKey(string resourceKey, bool playAnimation)
        {
            return ShowByResourceKeyAsync(resourceKey, playAnimation)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        public Awaitable Show(string sheetId, bool playAnimation)
        {
            return ShowAsync(sheetId, playAnimation)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        public Awaitable Hide(bool playAnimation)
        {
            return HideAsync(playAnimation)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <returns>The ID of the registered sheet.</returns>
        /// <exception cref="ArgumentNullException"></exception>
        public Awaitable<string> Register(string resourceKey,
            Action<(string sheetId, Sheet sheet)> onLoad = null, string sheetId = null)
        {
            return RegisterAsync(typeof(Sheet), resourceKey, onLoad, sheetId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <returns>The ID of the registered sheet.</returns>
        /// <exception cref="ArgumentNullException"></exception>
        public Awaitable<string> Register(Type sheetType, string resourceKey,
            Action<(string sheetId, Sheet sheet)> onLoad = null, string sheetId = null)
        {
            return RegisterAsync(sheetType, resourceKey, onLoad, sheetId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <returns>The ID of the registered sheet.</returns>
        /// <exception cref="ArgumentNullException"></exception>
        public Awaitable<string> Register<TSheet>(string resourceKey,
            Action<(string sheetId, TSheet sheet)> onLoad = null, string sheetId = null)
            where TSheet : Sheet
        {
            return RegisterAsync(typeof(TSheet), resourceKey,
                    x => onLoad?.Invoke((x.sheetId, (TSheet)x.sheet)), sheetId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        private async Awaitable<string> RegisterAsync(Type sheetType, string resourceKey,
            Action<(string sheetId, Sheet sheet)> onLoad = null, string sheetId = null)
        {
            if (resourceKey == null)
                throw new ArgumentNullException(nameof(resourceKey));

            sheetId ??= Guid.NewGuid().ToString();

            if (_sheets.ContainsKey(sheetId) || _registeringSheetIds.Contains(sheetId))
                throw new ArgumentException($"The sheet with id '{sheetId}' already exists.", nameof(sheetId));

            if (!IsDestroyed && !didAwake && !_isWatchingForDestructionBeforeAwake)
            {
                _isWatchingForDestructionBeforeAwake = true;
                MonoBehaviourDestroyedEventDispatcher.WatchBeforeAwake(this, OnDestroy);
            }

            _registeringSheetIds.Add(sheetId);
            try
            {
                var sheet = await LoadSheetAsync(sheetType, resourceKey);
                var context = new SheetRegisterContext(resourceKey, sheetId, sheet);
                await AddAndInitializeSheetAsync(context, onLoad);
                return sheetId;
            }
            catch (Exception exception) when (IsDestroyed)
            {
                // If the exception represents cancellation, there is no failure to report.
                throw CreateRegistrationCanceledException(exception is OperationCanceledException ? null : exception);
            }
            finally
            {
                _registeringSheetIds.Remove(sheetId);
            }
        }

        /// <summary>
        ///     Adds the loaded sheet to <see cref="Sheets" /> and initializes it.
        ///     If any of the steps fail, the sheet is discarded and the exception is passed to the caller.
        /// </summary>
        private async Awaitable AddAndInitializeSheetAsync(
            SheetRegisterContext context,
            Action<(string sheetId, Sheet sheet)> onLoad
        )
        {
            try
            {
                AddToRegisteredSheets(context);
                onLoad?.Invoke((context.SheetId, context.Sheet));
                ThrowIfRegistrationCanceled();

                _loadedSheetOwner.MarkInitializationStarted(context.Sheet);
                await context.Sheet.AfterLoad((RectTransform)transform);
                ThrowIfRegistrationCanceled();
            }
            catch
            {
                RemoveFromRegisteredSheets(context);
                // Hide the sheet now because it is not destroyed until Cleanup finishes.
                _loadedSheetOwner.Hide(context.Sheet);
                _loadedSheetOwner.CleanupAndReleaseAsync(context.Sheet, () => IsDestroyed).Forget();
                throw;
            }
        }

        private void AddToRegisteredSheets(SheetRegisterContext context)
        {
            _sheets.Add(context.SheetId, context.Sheet);

            if (!_sheetNameToIds.TryGetValue(context.ResourceKey, out var sheetIds))
            {
                sheetIds = new List<string>();
                _sheetNameToIds.Add(context.ResourceKey, sheetIds);
            }

            sheetIds.Add(context.SheetId);
        }

        private void RemoveFromRegisteredSheets(SheetRegisterContext context)
        {
            _sheets.Remove(context.SheetId);
            if (_sheetNameToIds.TryGetValue(context.ResourceKey, out var sheetIds))
            {
                sheetIds.Remove(context.SheetId);
                if (sheetIds.Count == 0)
                    _sheetNameToIds.Remove(context.ResourceKey);
            }
        }

        private void ThrowIfRegistrationCanceled()
        {
            if (IsDestroyed)
                throw CreateRegistrationCanceledException();
        }

        private static OperationCanceledException CreateRegistrationCanceledException(Exception innerException = null)
        {
            return new OperationCanceledException(
                "The registration was canceled because the container has been destroyed.",
                innerException);
        }

        private async Awaitable ShowByResourceKeyAsync(string resourceKey, bool playAnimation)
        {
            if (IsDestroyed)
                throw new InvalidOperationException("Cannot transition because the container has been destroyed.");

            if (!_sheetNameToIds.TryGetValue(resourceKey, out var sheetIds))
                throw new ArgumentException($"The sheet with resource key '{resourceKey}' is not registered.",
                    nameof(resourceKey));

            var sheetId = sheetIds.Last();
            await ShowAsync(sheetId, playAnimation);
        }

        private async Awaitable ShowAsync(string sheetId, bool playAnimation)
        {
            if (IsDestroyed)
                throw new InvalidOperationException("Cannot transition because the container has been destroyed.");

            if (_registeringSheetIds.Contains(sheetId))
                throw new InvalidOperationException(
                    $"Cannot show the sheet with id '{sheetId}' because it is still being registered.");

            if (ActiveSheetId != null && ActiveSheetId == sheetId)
                throw new InvalidOperationException(
                    "Cannot transition because the sheet is already active.");

            var context = SheetShowContext.Create(sheetId, ActiveSheetId, _sheets);

            _transitionHandler.Begin();

            var transitionExceptions = new List<Exception>();
            try
            {
                await _lifecycleHandler.BeforeShow(context);
                ThrowIfContainerDestroyed();

                // The transition is committed here. Even if the subsequent steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(await _lifecycleHandler.ExecuteShow(context, playAnimation));

                if (!IsDestroyed)
                    ActiveSheetId = context.SheetId;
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
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedExceptionFromTransitionExceptions(
                    transitionExceptions);

            ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(transitionExceptions);
            ThrowIfSheetDestroyedExternally();
        }

        private async Awaitable HideAsync(bool playAnimation)
        {
            if (IsDestroyed)
                throw new InvalidOperationException("Cannot transition because the container has been destroyed.");

            if (ActiveSheetId == null)
                throw new InvalidOperationException(
                    "Cannot transition because there is no active sheets.");

            _transitionHandler.Begin();

            var transitionExceptions = new List<Exception>();
            try
            {
                var context = SheetHideContext.Create(ActiveSheetId, _sheets[ActiveSheetId]);

                // Hide is never rolled back. Even if any of the steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(await _lifecycleHandler.ExecuteHide(context, playAnimation));

                if (!IsDestroyed)
                    ActiveSheetId = null;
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
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedExceptionFromTransitionExceptions(
                    transitionExceptions);

            ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(transitionExceptions);
            ThrowIfSheetDestroyedExternally();
        }

        private void ThrowIfContainerDestroyed()
        {
            if (IsDestroyed)
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedException();
        }

        private void ThrowIfSheetDestroyedExternally()
        {
            foreach (var (sheetId, sheet) in _sheets)
                if (sheet == null)
                    throw new InvalidOperationException(
                        $"The sheet with id '{sheetId}' was destroyed outside the container.");
        }

        /// <summary>
        ///     Destroys and releases all sheets.
        /// </summary>
        /// <exception cref="InvalidOperationException">A transition or registration is in progress.</exception>
        public void UnregisterAll()
        {
            if (_transitionHandler?.IsInTransition == true)
                throw new InvalidOperationException("Cannot unregister sheets while a transition is in progress.");

            if (_registeringSheetIds.Count > 0)
                throw new InvalidOperationException("Cannot unregister sheets while a registration is in progress.");

            // Clear the registrations first because Cleanup may register a sheet with the same ID.
            _sheets.Clear();
            _sheetNameToIds.Clear();
            ActiveSheetId = null;
            _loadedSheetOwner.ReleaseAllAfterStartingCleanup();
        }

        /// <summary>
        ///     Loads the sheet and adds it to <see cref="_loadedSheetOwner" />.
        ///     On failure, nothing instantiated by this method remains in the scene and the asset is released.
        /// </summary>
        private async Awaitable<Sheet> LoadSheetAsync(Type sheetType, string resourceKey)
        {
            ThrowIfRegistrationCanceled();

            var assetHandle = await AssetLoader.LoadUntilCanceledAsync<GameObject>(resourceKey,
                _destroyCancellation.Token);

            // The load may finish in OnDestroy before it is canceled.
            if (IsDestroyed)
            {
                var cancellationException = CreateRegistrationCanceledException();
                assetHandle.DisposeAndLogException();
                throw cancellationException;
            }

            // The sheet's Awake method may destroy the container.
            return _loadedSheetOwner.InstantiateAndTrack(assetHandle, sheetType, resourceKey,
                throwIfCanceledBeforeTracking: ThrowIfRegistrationCanceled);
        }
    }
}
