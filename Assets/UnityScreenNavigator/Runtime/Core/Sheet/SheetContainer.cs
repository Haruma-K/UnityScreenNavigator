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

        // All the sheets that the container has to destroy. In addition to the registered sheets,
        // this includes the sheets waiting for Cleanup after their registration fails.
        private readonly LoadedScreenOwner<Sheet> _loadedSheetOwner =
            new("sheet", sheet => sheet.BeforeRelease());

        // The key is SheetId. It is reserved from the start of the registration, before the sheet is loaded.
        private readonly Dictionary<string, SheetRegistration> _registrationsInProgress = new();

        // SheetIds that share a resource key, sorted in the order they are registered. The last one is shown by the key.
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

        private void Awake()
        {
            _callbackReceivers.AddRange(GetComponents<ISheetContainerCallbackReceiver>());

            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            _interactable = ScreenContainerTransitionHandler.GetInitialInteractable(_canvasGroup);
            _lifecycleHandler = new SheetLifecycleHandler(
                _callbackReceivers,
                () => IsDestroyed,
                IsRegistered);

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
            var canceledRegistrations = RemoveRegistrationsInProgress();

            try
            {
                // Keep the registered IDs, unlike UnregisterAll, so that Show after this fails
                // because the container is destroyed, not because the ID is unknown.
                _loadedSheetOwner.ReleaseAllAfterStartingCleanup();

                Registry.RemoveName(_name, this);
                Registry.RemoveFromTransformCache(this);
            }
            finally
            {
                Registry.RemoveInstance(this);

                ScreenContainerTransitionHandler.PreserveInteractableOnDestroy(_canvasGroup,
                    _isInteractionLocked ? _interactable : null, () =>
                    {
                        CancelLoads(canceledRegistrations);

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
        ///     Get the <see cref="SheetContainer" /> that manages the sheet to which <see cref="transform" /> belongs.
        /// </summary>
        /// <param name="transform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="transform" />.</param>
        /// <returns></returns>
        public static SheetContainer Of(Transform transform, bool useCache = true)
        {
            return Registry.Of(transform, useCache);
        }

        /// <summary>
        ///     Get the <see cref="SheetContainer" /> that manages the sheet to which <see cref="rectTransform" /> belongs.
        /// </summary>
        /// <param name="rectTransform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="rectTransform" />.</param>
        /// <returns></returns>
        public static SheetContainer Of(RectTransform rectTransform, bool useCache = true)
        {
            return Registry.Of(rectTransform, useCache);
        }

        /// <summary>
        ///     Find the <see cref="SheetContainer" /> of <see cref="containerName" />.
        /// </summary>
        /// <param name="containerName"></param>
        /// <returns></returns>
        public static SheetContainer Find(string containerName)
        {
            return Registry.Find(containerName);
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
            return ShowByResourceKeyAsync(resourceKey, playAnimation)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Show a sheet.
        /// </summary>
        /// <param name="sheetId"></param>
        /// <param name="playAnimation"></param>
        /// <returns></returns>
        public Awaitable Show(string sheetId, bool playAnimation)
        {
            return ShowAsync(sheetId, playAnimation)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Hide a sheet.
        /// </summary>
        /// <param name="playAnimation"></param>
        public Awaitable Hide(bool playAnimation)
        {
            return HideAsync(playAnimation)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Register a sheet.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="onLoad"></param>
        /// <param name="sheetId"></param>
        /// <returns>The ID of the registered sheet.</returns>
        /// <exception cref="ArgumentNullException"></exception>
        public Awaitable<string> Register(string resourceKey,
            Action<(string sheetId, Sheet sheet)> onLoad = null, string sheetId = null)
        {
            return RegisterAsync(typeof(Sheet), resourceKey, onLoad, sheetId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Register a sheet.
        /// </summary>
        /// <param name="sheetType"></param>
        /// <param name="resourceKey"></param>
        /// <param name="onLoad"></param>
        /// <param name="sheetId"></param>
        /// <returns>The ID of the registered sheet.</returns>
        /// <exception cref="ArgumentNullException"></exception>
        public Awaitable<string> Register(Type sheetType, string resourceKey,
            Action<(string sheetId, Sheet sheet)> onLoad = null, string sheetId = null)
        {
            return RegisterAsync(sheetType, resourceKey, onLoad, sheetId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Register a sheet.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="onLoad"></param>
        /// <param name="sheetId"></param>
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

            // If the user explicitly specifies sheetId, use it, otherwise generate it
            sheetId ??= Guid.NewGuid().ToString();

            if (_sheets.ContainsKey(sheetId) || _registrationsInProgress.ContainsKey(sheetId))
                throw new ArgumentException($"The sheet with id '{sheetId}' already exists.", nameof(sheetId));

            if (!IsDestroyed && !didAwake && !_isWatchingForDestructionBeforeAwake)
            {
                _isWatchingForDestructionBeforeAwake = true;
                MonoBehaviourDestroyedEventDispatcher.WatchBeforeAwake(this, _loadedSheetOwner.ReleaseAllAfterStartingCleanup);
            }

            var registration = new SheetRegistration();
            _registrationsInProgress.Add(sheetId, registration);
            try
            {
                var sheet = await LoadSheetAsync(sheetType, resourceKey, registration);
                var context = new SheetRegisterContext(resourceKey, sheetId, sheet);
                await AddAndInitializeSheetAsync(context, registration, onLoad);
                return sheetId;
            }
            catch (Exception exception) when (IsDestroyed || registration.IsCanceled)
            {
                // If it is already a cancellation, there is no failure to add.
                throw CreateRegistrationCanceledException(exception is OperationCanceledException ? null : exception);
            }
            finally
            {
                // If canceled, it has already been removed and another registration may be using the same ID.
                if (!registration.IsCanceled)
                {
                    _registrationsInProgress.Remove(sheetId);
                    registration.LoadCancellation.Dispose();
                }
            }
        }

        /// <summary>
        ///     Adds the loaded sheet to <see cref="Sheets" /> and initializes it.
        ///     If any of the steps fail, the sheet is discarded and the exception is passed to the caller.
        /// </summary>
        private async Awaitable AddAndInitializeSheetAsync(
            SheetRegisterContext context,
            SheetRegistration registration,
            Action<(string sheetId, Sheet sheet)> onLoad
        )
        {
            try
            {
                AddToRegisteredSheets(context);
                onLoad?.Invoke((context.SheetId, context.Sheet));
                ThrowIfRegistrationCanceled(registration);

                _loadedSheetOwner.MarkInitializationStarted(context.Sheet);
                await context.Sheet.AfterLoad((RectTransform)transform);
                if (context.Sheet == null)
                    throw CreateRegistrationCanceledException();

                ThrowIfRegistrationCanceled(registration);
            }
            catch
            {
                RemoveFromRegisteredSheets(context.SheetId, context.Sheet);
                DiscardSheet(context.Sheet);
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

        private void DiscardSheet(Sheet sheet)
        {
            // Hide it now because it is not destroyed until Cleanup finishes.
            _loadedSheetOwner.Hide(sheet);
            _loadedSheetOwner.CleanupAndReleaseAsync(sheet, () => IsDestroyed).Forget();
        }

        private bool RemoveFromRegisteredSheets(string sheetId, Sheet sheet)
        {
            // After UnregisterAll, another sheet may have been registered with the same ID.
            if (!IsRegistered(sheetId, sheet))
                return false;

            var registration = _sheetNameToIds.First(entry => entry.Value.Contains(sheetId));
            _sheets.Remove(sheetId);
            registration.Value.Remove(sheetId);
            if (registration.Value.Count == 0)
                _sheetNameToIds.Remove(registration.Key);

            // The sheet can be shown before its initialization finishes.
            if (ActiveSheetId == sheetId)
                ActiveSheetId = null;

            return true;
        }

        private bool RemoveDestroyedSheet(string sheetId, Sheet sheet)
        {
            if (sheet != null || !RemoveFromRegisteredSheets(sheetId, sheet))
                return false;

            if (_registrationsInProgress.Remove(sheetId, out var registration))
            {
                registration.IsCanceled = true;
                // A shown sheet has already finished loading.
                registration.LoadCancellation.Dispose();
            }

            return true;
        }

        private bool IsRegistered(string sheetId, Sheet sheet)
        {
            return _sheets.TryGetValue(sheetId, out var registeredSheet) && ReferenceEquals(registeredSheet, sheet);
        }

        private void ThrowIfRegistrationCanceled(SheetRegistration registration)
        {
            if (IsDestroyed || registration.IsCanceled)
                throw CreateRegistrationCanceledException();
        }

        private OperationCanceledException CreateRegistrationCanceledException(Exception innerException = null)
        {
            return new OperationCanceledException(
                IsDestroyed
                    ? "The registration was canceled because the container has been destroyed."
                    : "The registration was canceled because the sheet is no longer registered.",
                innerException);
        }

        private async Awaitable ShowByResourceKeyAsync(string resourceKey, bool playAnimation)
        {
            if (!_sheetNameToIds.TryGetValue(resourceKey, out var sheetIds))
                throw new ArgumentException($"The sheet with resource key '{resourceKey}' is not registered.",
                    nameof(resourceKey));

            var sheetId = sheetIds.Last();
            await ShowAsync(sheetId, playAnimation);
        }

        private async Awaitable ShowAsync(string sheetId, bool playAnimation)
        {
            ThrowIfCannotShow(sheetId);

            var context = SheetShowContext.Create(sheetId, ActiveSheetId, _sheets);

            _transitionHandler.Begin();

            var transitionExceptions = new List<Exception>();
            var removedDestroyedEnterSheet = false;
            var removedDestroyedExitSheet = false;
            try
            {
                await _lifecycleHandler.BeforeShow(context);
                ThrowIfContainerDestroyed();

                // The transition is committed here. Even if the subsequent steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(await _lifecycleHandler.ExecuteShow(context, playAnimation));

                // During the transition, the sheet may have been unregistered, or another sheet may have been registered with the same ID.
                if (!IsDestroyed)
                {
                    removedDestroyedEnterSheet = RemoveDestroyedSheet(sheetId, context.EnterSheet);
                    ActiveSheetId = context.EnterSheet != null && IsRegistered(sheetId, context.EnterSheet)
                        ? sheetId
                        : null;
                }
            }
            catch (Exception exception)
            {
                transitionExceptions.Add(exception);
                if (!IsDestroyed)
                    removedDestroyedEnterSheet = RemoveDestroyedSheet(sheetId, context.EnterSheet);
            }
            finally
            {
                if (!IsDestroyed && context.ExitSheetId != null)
                    removedDestroyedExitSheet = RemoveDestroyedSheet(context.ExitSheetId, context.ExitSheet);

                _transitionHandler.End(transitionExceptions);
            }

            if (IsDestroyed)
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedExceptionFromTransitionExceptions(
                    transitionExceptions);

            if (removedDestroyedEnterSheet)
                DiscardSheet(context.EnterSheet);

            if (removedDestroyedExitSheet)
                DiscardSheet(context.ExitSheet);

            ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(transitionExceptions);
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
                _transitionHandler.End(transitionExceptions);
            }

            if (IsDestroyed)
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedExceptionFromTransitionExceptions(
                    transitionExceptions);

            ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(transitionExceptions);
        }

        private void ThrowIfContainerDestroyed()
        {
            if (IsDestroyed)
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedException();
        }

        /// <summary>
        ///     Destroy and release all sheets.
        ///     The registrations in progress are canceled.
        /// </summary>
        public void UnregisterAll()
        {
            // Clear them first because Cleanup may register a sheet with the same ID.
            _sheets.Clear();
            _sheetNameToIds.Clear();
            ActiveSheetId = null;
            var canceledRegistrations = RemoveRegistrationsInProgress();

            _loadedSheetOwner.ReleaseAllAfterStartingCleanup();
            CancelLoads(canceledRegistrations);
        }

        /// <summary>
        ///     Marks the registrations in progress as canceled. Call <see cref="CancelLoads" /> after updating the state of the container.
        /// </summary>
        private IReadOnlyList<SheetRegistration> RemoveRegistrationsInProgress()
        {
            var registrations = _registrationsInProgress.Values.ToArray();
            _registrationsInProgress.Clear();

            foreach (var registration in registrations)
                registration.IsCanceled = true;

            return registrations;
        }

        /// <summary>
        ///     Resumes the registrations synchronously, and their callers may access the container or register a sheet again.
        /// </summary>
        private static void CancelLoads(IReadOnlyList<SheetRegistration> canceledRegistrations)
        {
            foreach (var registration in canceledRegistrations)
                registration.LoadCancellation.CancelAndLogException();
        }

        /// <summary>
        ///     Loads the sheet and adds it to <see cref="_loadedSheetOwner" />.
        ///     If it fails, nothing remains in the scene and the asset is released.
        /// </summary>
        private async Awaitable<Sheet> LoadSheetAsync(
            Type sheetType,
            string resourceKey,
            SheetRegistration registration
        )
        {
            ThrowIfRegistrationCanceled(registration);

            var assetHandle = await AssetLoader.LoadUntilCanceledAsync<GameObject>(resourceKey,
                registration.LoadCancellation.Token);

            // The load may finish after the registration is canceled but before its load is canceled.
            if (IsDestroyed || registration.IsCanceled)
            {
                var cancellationException = CreateRegistrationCanceledException();
                assetHandle.DisposeAndLogException();
                throw cancellationException;
            }

            // Awake of the sheet may cancel the registration.
            return _loadedSheetOwner.InstantiateAndTrack(assetHandle, sheetType, resourceKey,
                throwIfCanceledBeforeTracking: () => ThrowIfRegistrationCanceled(registration));
        }

        private sealed class SheetRegistration
        {
            /// <summary>
            ///     True if the sheet is unregistered or the container is destroyed before the registration finishes.
            /// </summary>
            public bool IsCanceled { get; set; }

            /// <summary>
            ///     Canceled after <see cref="IsCanceled" /> becomes true and the loaded sheets are released.
            /// </summary>
            public CancellationTokenSource LoadCancellation { get; } = new();
        }
    }
}
