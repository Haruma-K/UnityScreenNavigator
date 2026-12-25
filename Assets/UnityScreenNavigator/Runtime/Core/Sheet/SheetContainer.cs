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

        private readonly List<ISheetContainerCallbackReceiver> _callbackReceivers =
            new List<ISheetContainerCallbackReceiver>();

        // All the sheets that the container has to destroy. In addition to the registered sheets,
        // this includes the sheets waiting for Cleanup after their registration fails.
        private readonly Dictionary<Sheet, LoadedSheet> _loadedSheets = new();

        // The key is SheetId. It is reserved from the start of the registration, before the sheet is loaded.
        private readonly Dictionary<string, SheetRegistration> _registrationsInProgress = new();

        // SheetIds that share a resource key, sorted in the order they are registered. The last one is shown by the key.
        private readonly Dictionary<string, List<string>> _sheetNameToIds = new();
        private readonly Dictionary<string, Sheet> _sheets = new Dictionary<string, Sheet>();

        private IAssetLoader _assetLoader;
        private CanvasGroup _canvasGroup;
        private bool _isDestroyed;
        public static List<SheetContainer> Instances { get; } = new List<SheetContainer>();

        private ScreenContainerTransitionHandler _transitionHandler;
        private SheetLifecycleHandler _lifecycleHandler;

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
            _lifecycleHandler = new SheetLifecycleHandler(
                (RectTransform)transform,
                _callbackReceivers,
                () => IsDestroyed,
                IsRegistered);

            // Add last so that a container whose Awake failed is not in Instances.
            Instances.Add(this);
        }

        private void OnDestroy()
        {
            _isDestroyed = true;
            var canceledRegistrations = RemoveRegistrationsInProgress();

            try
            {
                // Keep the registered IDs, unlike UnregisterAll, so that Show after this fails
                // because the container is destroyed, not because the ID is unknown.
                ReleaseAllSheets();

                InstanceCacheByName.Remove(_name);
                RemoveFromInstanceCacheByTransform();
            }
            finally
            {
                Instances.Remove(this);

                CancelLoads(canceledRegistrations);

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
            return LogTransitionExceptionsAndRethrow(ShowByResourceKeyAsync(resourceKey, playAnimation));
        }

        /// <summary>
        ///     Show a sheet.
        /// </summary>
        /// <param name="sheetId"></param>
        /// <param name="playAnimation"></param>
        /// <returns></returns>
        public Awaitable Show(string sheetId, bool playAnimation)
        {
            return LogTransitionExceptionsAndRethrow(ShowAsync(sheetId, playAnimation));
        }

        /// <summary>
        ///     Hide a sheet.
        /// </summary>
        /// <param name="playAnimation"></param>
        public Awaitable Hide(bool playAnimation)
        {
            return LogTransitionExceptionsAndRethrow(HideAsync(playAnimation));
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
            return LogRegistrationExceptionsAndRethrow(
                RegisterAsync(typeof(Sheet), resourceKey, onLoad, sheetId));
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
            return LogRegistrationExceptionsAndRethrow(
                RegisterAsync(sheetType, resourceKey, onLoad, sheetId));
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
            return LogRegistrationExceptionsAndRethrow(RegisterAsync(typeof(TSheet), resourceKey,
                x => onLoad?.Invoke((x.sheetId, (TSheet)x.sheet)), sheetId));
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

                _loadedSheets[context.Sheet].NeedsCleanup = true;
                await _lifecycleHandler.AfterLoad(context);
                ThrowIfRegistrationCanceled(registration);
            }
            catch
            {
                // Hide it now because it is not destroyed until Cleanup finishes.
                if (context.Sheet != null)
                    context.Sheet.gameObject.SetActive(false);

                RemoveFromRegisteredSheets(context);
                CleanupAndReleaseAsync(context.Sheet).Forget();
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
            // After UnregisterAll, another sheet may have been registered with the same ID.
            if (!_sheets.TryGetValue(context.SheetId, out var registeredSheet) || registeredSheet != context.Sheet)
                return;

            _sheets.Remove(context.SheetId);

            var sheetIds = _sheetNameToIds[context.ResourceKey];
            sheetIds.Remove(context.SheetId);
            if (sheetIds.Count == 0)
                _sheetNameToIds.Remove(context.ResourceKey);

            // The sheet can be shown before its initialization finishes.
            if (ActiveSheetId == context.SheetId)
                ActiveSheetId = null;
        }

        /// <summary>
        ///     Unity drops the exception of an <see cref="Awaitable" /> that nobody awaits, so log it before passing it to the caller.
        ///     The cancellation by the destruction of the container is not logged because it also happens
        ///     when the scene is unloaded normally.
        /// </summary>
        private async Awaitable<string> LogRegistrationExceptionsAndRethrow(Awaitable<string> registration)
        {
            try
            {
                return await registration;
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
                    : "The registration was canceled because all the sheets have been unregistered.",
                innerException);
        }

        private async Awaitable ShowByResourceKeyAsync(string resourceKey, bool playAnimation)
        {
            var sheetId = _sheetNameToIds[resourceKey].Last();
            await ShowAsync(sheetId, playAnimation);
        }

        private async Awaitable ShowAsync(string sheetId, bool playAnimation)
        {
            ThrowIfCannotShow(sheetId);

            var context = SheetShowContext.Create(sheetId, ActiveSheetId, _sheets);

            _transitionHandler.Begin();

            var transitionExceptions = new List<Exception>();
            try
            {
                await _lifecycleHandler.BeforeShow(context);
                ThrowIfContainerDestroyed();

                // The transition is committed here. Even if the subsequent steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(
                    await _lifecycleHandler.ShowAndCollectExceptions(context, playAnimation));
                if (!IsDestroyed)
                    transitionExceptions.AddRange(_lifecycleHandler.AfterShowAndCollectExceptions(context));

                // During the transition, the sheet may have been unregistered, or another sheet may have been registered with the same ID.
                if (!IsDestroyed)
                    ActiveSheetId = IsRegistered(sheetId, context.EnterSheet) ? sheetId : null;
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

        private bool IsRegistered(string sheetId, Sheet sheet)
        {
            return _sheets.TryGetValue(sheetId, out var registeredSheet) && registeredSheet == sheet;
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
                transitionExceptions.AddRange(await _lifecycleHandler.BeforeHideAndCollectExceptions(context));
                if (!IsDestroyed)
                    transitionExceptions.AddRange(
                        await _lifecycleHandler.HideAndCollectExceptions(context, playAnimation));
                if (!IsDestroyed)
                    transitionExceptions.AddRange(_lifecycleHandler.AfterHideAndCollectExceptions(context));

                if (!IsDestroyed)
                    ActiveSheetId = null;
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
        ///     but does not nest <see cref="AggregateException" /> even if multiple lifecycle events of a sheet fail.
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

            ReleaseAllSheets();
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
        ///     Destroys all the loaded sheets without waiting for their Cleanup.
        /// </summary>
        private void ReleaseAllSheets()
        {
            // Enumerate a copy because Cleanup may register a sheet or complete the release of another sheet.
            var loadedSheets = _loadedSheets.Values.ToArray();

            foreach (var loadedSheet in loadedSheets)
                if (UnityScreenNavigatorSettings.Instance.CallCleanupWhenDestroy && loadedSheet.NeedsCleanup)
                {
                    loadedSheet.NeedsCleanup = false;
                    loadedSheet.Sheet.BeforeReleaseAndForget();
                }

            foreach (var loadedSheet in loadedSheets)
                DestroySheetAndReleaseAsset(loadedSheet.Sheet);
        }

        /// <summary>
        ///     Executes Cleanup of the sheet whose registration failed, and destroys it after Cleanup finishes.
        ///     The exception is logged so that the sheet is always released.
        /// </summary>
        private async Awaitable CleanupAndReleaseAsync(Sheet sheet)
        {
            // If the registration is canceled, the sheet has already been released.
            if (!_loadedSheets.TryGetValue(sheet, out var loadedSheet))
                return;

            if (loadedSheet.NeedsCleanup)
            {
                loadedSheet.NeedsCleanup = false;
                try
                {
                    await sheet.BeforeRelease();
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

            DestroySheetAndReleaseAsset(sheet);
        }

        /// <summary>
        ///     Does nothing if the sheet has already been released, so that the asset is released only once
        ///     even if the container is destroyed or all the sheets are unregistered while waiting for Cleanup.
        /// </summary>
        private void DestroySheetAndReleaseAsset(Sheet sheet)
        {
            if (!_loadedSheets.Remove(sheet, out var loadedSheet))
                return;

            if (sheet != null)
                Destroy(sheet.gameObject);
            loadedSheet.AssetHandle.DisposeAndLogException();
        }

        /// <summary>
        ///     Loads the sheet and adds it to <see cref="_loadedSheets" />.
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

            GameObject instance = null;
            try
            {
                // The load may finish after the registration is canceled but before its load is canceled.
                ThrowIfRegistrationCanceled(registration);

                instance = Instantiate(assetHandle.Asset);
                if (!instance.TryGetComponent(sheetType, out var c))
                    c = instance.AddComponent(sheetType);

                // AddComponent returns null if the prefab already has another type of sheet.
                if (!(c is Sheet sheet))
                    throw new InvalidCastException(
                        $"The component of type '{sheetType}' could not be obtained as a sheet from the resource '{resourceKey}'.");

                // Awake of the sheet may cancel the registration.
                ThrowIfRegistrationCanceled(registration);

                _loadedSheets.Add(sheet, new LoadedSheet(sheet, assetHandle));
                return sheet;
            }
            catch
            {
                if (instance != null)
                    Destroy(instance);
                assetHandle.DisposeAndLogException();
                throw;
            }
        }

        private sealed class SheetRegistration
        {
            /// <summary>
            ///     True if all the sheets are unregistered or the container is destroyed before the registration finishes.
            /// </summary>
            public bool IsCanceled { get; set; }

            /// <summary>
            ///     Canceled after <see cref="IsCanceled" /> becomes true and the loaded sheets are released.
            /// </summary>
            public CancellationTokenSource LoadCancellation { get; } = new();
        }

        private sealed class LoadedSheet
        {
            public LoadedSheet(Sheet sheet, AssetHandle<GameObject> assetHandle)
            {
                Sheet = sheet;
                AssetHandle = assetHandle;
            }

            public Sheet Sheet { get; }
            public AssetHandle<GameObject> AssetHandle { get; }

            /// <summary>
            ///     True from the start of the initialization until the start of Cleanup.
            /// </summary>
            public bool NeedsCleanup { get; set; }
        }
    }
}
