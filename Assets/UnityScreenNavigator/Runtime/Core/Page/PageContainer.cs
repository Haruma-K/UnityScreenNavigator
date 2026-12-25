using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace UnityScreenNavigator
{
    [RequireComponent(typeof(RectMask2D))]
    public sealed class PageContainer : MonoBehaviour, IScreenContainer
    {
#if UNITY_6000_5_OR_NEWER
        private static readonly Dictionary<EntityId, PageContainer> InstanceCacheByTransform = new();
#else
        private static readonly Dictionary<int, PageContainer> InstanceCacheByTransform = new();
#endif

        private static readonly Dictionary<string, PageContainer> InstanceCacheByName = new();

        [SerializeField] private string _name;

        private readonly List<IPageContainerCallbackReceiver> _callbackReceivers = new();

        // All the pages that the container has to destroy. In addition to the pages in the history,
        // this includes the page being pushed and the pages waiting for Cleanup after leaving the history.
        private readonly Dictionary<Page, LoadedPage> _loadedPages = new();

        private readonly List<string> _orderedPageIds = new();

        private readonly Dictionary<string, Page> _pages = new();

        // The key is the resource key. This includes the resources that are still being loaded.
        private readonly Dictionary<string, PreloadedResource> _preloadedResources = new();

        private IAssetLoader _assetLoader;

        private CanvasGroup _canvasGroup;

        private bool _isActivePageStacked;
        private bool _isDestroyed;
        private PageLifecycleHandler _lifecycleHandler;

        private ScreenContainerTransitionHandler _transitionHandler;
        public static List<PageContainer> Instances { get; } = new();

        // The container is not yet equal to null in OnDestroy, but Cleanup may request the preload there.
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
        ///     List of PageIds sorted in the order they are stacked.
        /// </summary>
        public IReadOnlyList<string> OrderedPagesIds => _orderedPageIds;

        /// <summary>
        ///     Map of PageId to Page.
        /// </summary>
        public IReadOnlyDictionary<string, Page> Pages => _pages;

        private void Awake()
        {
            _callbackReceivers.AddRange(GetComponents<IPageContainerCallbackReceiver>());
            if (!string.IsNullOrWhiteSpace(_name)) InstanceCacheByName.Add(_name, this);

            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            _transitionHandler = new ScreenContainerTransitionHandler(this);
            _lifecycleHandler = new PageLifecycleHandler((RectTransform)transform, _callbackReceivers);

            // Add last so that a container whose Awake failed is not in Instances.
            Instances.Add(this);
        }

        private void OnDestroy()
        {
            _isDestroyed = true;

            try
            {
                // Release the pages in the history first, in the order they are stacked.
                var loadedPagesInHistory = _orderedPageIds.Select(pageId => _loadedPages[_pages[pageId]]).ToArray();
                var remainingLoadedPages = _loadedPages.Values.Except(loadedPagesInHistory);

                // Enumerate a copy because Cleanup may complete the release of another page.
                foreach (var loadedPage in loadedPagesInHistory.Concat(remainingLoadedPages).ToArray())
                {
                    if (UnityScreenNavigatorSettings.Instance.CallCleanupWhenDestroy && loadedPage.NeedsCleanup)
                    {
                        loadedPage.NeedsCleanup = false;
                        loadedPage.Page.BeforeReleaseAndForget();
                    }

                    DestroyPageAndReleaseAsset(loadedPage.Page);
                }

                _pages.Clear();
                _orderedPageIds.Clear();

                InstanceCacheByName.Remove(_name);
                RemoveFromInstanceCacheByTransform();
            }
            finally
            {
                // Release them after the pages because Cleanup of a page may call ReleasePreloaded.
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
        ///     Get the <see cref="PageContainer" /> that manages the page to which <see cref="transform" /> belongs.
        /// </summary>
        /// <param name="transform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="transform" />.</param>
        /// <returns></returns>
        public static PageContainer Of(Transform transform, bool useCache = true)
        {
            return Of((RectTransform)transform, useCache);
        }

        /// <summary>
        ///     Get the <see cref="PageContainer" /> that manages the page to which <see cref="rectTransform" /> belongs.
        /// </summary>
        /// <param name="rectTransform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="rectTransform" />.</param>
        /// <returns></returns>
        public static PageContainer Of(RectTransform rectTransform, bool useCache = true)
        {
#if UNITY_6000_5_OR_NEWER
            var id = rectTransform.GetEntityId();
#else
            var id = rectTransform.GetInstanceID();
#endif
            if (useCache && InstanceCacheByTransform.TryGetValue(id, out var container)) return container;

            container = rectTransform.GetComponentInParent<PageContainer>();
            if (container != null)
            {
                InstanceCacheByTransform.Add(id, container);
                return container;
            }

            return null;
        }

        /// <summary>
        ///     Find the <see cref="PageContainer" /> of <see cref="containerName" />.
        /// </summary>
        /// <param name="containerName"></param>
        /// <returns></returns>
        public static PageContainer Find(string containerName)
        {
            if (InstanceCacheByName.TryGetValue(containerName, out var instance)) return instance;

            return null;
        }

        /// <summary>
        ///     Add a callback receiver.
        /// </summary>
        /// <param name="callbackReceiver"></param>
        public void AddCallbackReceiver(IPageContainerCallbackReceiver callbackReceiver)
        {
            _callbackReceivers.Add(callbackReceiver);
        }

        /// <summary>
        ///     Remove a callback receiver.
        /// </summary>
        /// <param name="callbackReceiver"></param>
        public void RemoveCallbackReceiver(IPageContainerCallbackReceiver callbackReceiver)
        {
            _callbackReceivers.Remove(callbackReceiver);
        }

        /// <summary>
        ///     Push new page.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="stack"></param>
        /// <param name="pageId"></param>
        /// <param name="loadAsync"></param>
        /// <param name="onLoad"></param>
        /// <returns></returns>
        public Awaitable Push(
            string resourceKey,
            bool playAnimation,
            bool stack = true,
            string pageId = null,
            bool loadAsync = true,
            Action<(string pageId, Page page)> onLoad = null
        )
        {
            return LogTransitionExceptionsAndRethrow(PushAsync(typeof(Page),
                resourceKey,
                playAnimation,
                stack,
                onLoad,
                loadAsync,
                pageId));
        }

        /// <summary>
        ///     Push new page.
        /// </summary>
        /// <param name="pageType"></param>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="stack"></param>
        /// <param name="pageId"></param>
        /// <param name="loadAsync"></param>
        /// <param name="onLoad"></param>
        /// <returns></returns>
        public Awaitable Push(
            Type pageType,
            string resourceKey,
            bool playAnimation,
            bool stack = true,
            string pageId = null,
            bool loadAsync = true,
            Action<(string pageId, Page page)> onLoad = null
        )
        {
            return LogTransitionExceptionsAndRethrow(PushAsync(pageType,
                resourceKey,
                playAnimation,
                stack,
                onLoad,
                loadAsync,
                pageId));
        }

        /// <summary>
        ///     Push new page.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="stack"></param>
        /// <param name="pageId"></param>
        /// <param name="loadAsync"></param>
        /// <param name="onLoad"></param>
        /// <typeparam name="TPage"></typeparam>
        /// <returns></returns>
        public Awaitable Push<TPage>(
            string resourceKey,
            bool playAnimation,
            bool stack = true,
            string pageId = null,
            bool loadAsync = true,
            Action<(string pageId, TPage page)> onLoad = null
        )
            where TPage : Page
        {
            return LogTransitionExceptionsAndRethrow(PushAsync(typeof(TPage),
                resourceKey,
                playAnimation,
                stack,
                x => onLoad?.Invoke((x.pageId, (TPage)x.page)),
                loadAsync,
                pageId));
        }

        /// <summary>
        ///     Pop pages.
        /// </summary>
        /// <param name="playAnimation"></param>
        /// <param name="popCount"></param>
        /// <returns></returns>
        public Awaitable Pop(bool playAnimation, int popCount = 1)
        {
            return LogTransitionExceptionsAndRethrow(PopAsync(playAnimation, popCount));
        }

        /// <summary>
        ///     Pop pages.
        /// </summary>
        /// <param name="playAnimation"></param>
        /// <param name="destinationPageId"></param>
        /// <returns></returns>
        public Awaitable Pop(bool playAnimation, string destinationPageId)
        {
            var popCount = 0;
            for (var i = _orderedPageIds.Count - 1; i >= 0; i--)
            {
                var pageId = _orderedPageIds[i];
                if (pageId == destinationPageId)
                    break;

                popCount++;
            }

            if (popCount == _orderedPageIds.Count)
                throw new Exception($"The page with id '{destinationPageId}' is not found.");

            return LogTransitionExceptionsAndRethrow(PopAsync(playAnimation, popCount));
        }

        private async Awaitable PushAsync(
            Type pageType,
            string resourceKey,
            bool playAnimation,
            bool stack = true,
            Action<(string pageId, Page page)> onLoad = null,
            bool loadAsync = true,
            string pageId = null
        )
        {
            if (resourceKey == null)
                throw new ArgumentNullException(nameof(resourceKey));

            if (IsInTransition)
                throw new InvalidOperationException(
                    "Cannot transition because the screen is already in transition.");

            if (pageId != null && _pages.ContainsKey(pageId))
                throw new ArgumentException($"The page with id '{pageId}' already exists.", nameof(pageId));

            _transitionHandler.Begin();

            var transitionExceptions = new List<Exception>();
            var removedPages = new List<Page>();
            try
            {
                pageId ??= Guid.NewGuid().ToString();

                var enterPage = await LoadPageAsync(pageType, resourceKey, loadAsync);
                var context = PagePushContext.Create(pageId, enterPage, _orderedPageIds, _pages, stack,
                    _isActivePageStacked);
                await PreparePushAsync(context, onLoad);

                // The transition is committed here. Even if the subsequent steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(
                    await _lifecycleHandler.PushAndCollectExceptions(context, playAnimation));
                if (this != null)
                    transitionExceptions.AddRange(_lifecycleHandler.AfterPushAndCollectExceptions(context));

                if (this != null)
                {
                    if (context.ShouldRemoveExitPage)
                    {
                        RemoveFromHistory(context.ExitPageId);
                        removedPages.Add(context.ExitPage);
                    }

                    _pages.Add(context.EnterPageId, context.EnterPage);
                    _orderedPageIds.Add(context.EnterPageId);
                    _isActivePageStacked = stack;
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

            if (this == null)
                throw await CreateContainerDestroyedExceptionAsync(transitionExceptions);

            // Resource cleanup isn't tied to the transition itself, so it should be handled asynchronously in the background.
            CleanupAndReleaseAsync(removedPages).Forget();

            await ThrowFlattenedExceptions(transitionExceptions);
        }

        /// <summary>
        ///     Executes the steps before the transition is committed.
        ///     If any of them fail, the page being pushed is discarded and the exception is passed to the caller.
        /// </summary>
        private async Awaitable PreparePushAsync(
            PagePushContext context,
            Action<(string pageId, Page page)> onLoad
        )
        {
            try
            {
                onLoad?.Invoke((context.EnterPageId, context.EnterPage));
                ThrowIfContainerDestroyed();

                _loadedPages[context.EnterPage].NeedsCleanup = true;
                await _lifecycleHandler.AfterLoad(context);
                ThrowIfContainerDestroyed();

                await _lifecycleHandler.BeforePush(context);
                ThrowIfContainerDestroyed();
            }
            catch
            {
                // Hide it now because it is not destroyed until Cleanup finishes.
                if (context.EnterPage != null)
                    context.EnterPage.gameObject.SetActive(false);

                CleanupAndReleaseAsync(new[] { context.EnterPage }).Forget();
                throw;
            }
        }

        private async Awaitable PopAsync(bool playAnimation, int popCount = 1)
        {
            if (popCount < 1)
                throw new ArgumentOutOfRangeException(nameof(popCount), popCount,
                    "Cannot transition because the pop count is less than 1.");

            if (_pages.Count < popCount)
                throw new ArgumentOutOfRangeException(nameof(popCount), popCount,
                    "Cannot transition because the page count is less than the pop count.");

            if (IsInTransition)
                throw new InvalidOperationException(
                    "Cannot transition because the screen is already in transition.");

            _transitionHandler.Begin();

            var transitionExceptions = new List<Exception>();
            var removedPages = new List<Page>();
            try
            {
                var context = PagePopContext.Create(_orderedPageIds, _pages, popCount);

                // Pop is never rolled back. Even if any of the steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(await _lifecycleHandler.BeforePopAndCollectExceptions(context));
                if (this != null)
                    transitionExceptions.AddRange(
                        await _lifecycleHandler.PopAndCollectExceptions(context, playAnimation));
                if (this != null)
                    transitionExceptions.AddRange(_lifecycleHandler.AfterPopAndCollectExceptions(context));

                if (this != null)
                {
                    foreach (var exitPageId in context.ExitPageIds)
                        RemoveFromHistory(exitPageId);

                    removedPages.AddRange(context.ExitPages);
                    _isActivePageStacked = true;
                }
            }
            finally
            {
                _transitionHandler.End();
            }

            if (this == null)
                throw await CreateContainerDestroyedExceptionAsync(transitionExceptions);

            // Resource cleanup isn't tied to the transition itself, so it should be handled asynchronously in the background.
            CleanupAndReleaseAsync(removedPages).Forget();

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
            catch (OperationCanceledException) when (this == null)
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
        ///     but does not nest <see cref="AggregateException" /> even if multiple lifecycle events of a page fail.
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

        private void RemoveFromHistory(string pageId)
        {
            _pages.Remove(pageId);
            _orderedPageIds.Remove(pageId);
        }

        /// <summary>
        ///     Executes Cleanup of the pages in order, and destroys each page after its Cleanup finishes.
        ///     The exceptions are logged so that the remaining pages are always released.
        /// </summary>
        private async Awaitable CleanupAndReleaseAsync(IReadOnlyList<Page> pages)
        {
            foreach (var page in pages)
            {
                // If the container is destroyed while waiting for Cleanup, OnDestroy releases the remaining pages.
                if (!_loadedPages.TryGetValue(page, out var loadedPage))
                    continue;

                if (loadedPage.NeedsCleanup)
                {
                    loadedPage.NeedsCleanup = false;
                    try
                    {
                        await page.BeforeRelease();
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                    }
                }

                DestroyPageAndReleaseAsset(page);
            }
        }

        /// <summary>
        ///     Does nothing if the page has already been released, so that the asset is released only once
        ///     even if the container is destroyed while waiting for Cleanup.
        /// </summary>
        private void DestroyPageAndReleaseAsset(Page page)
        {
            if (!_loadedPages.Remove(page, out var loadedPage))
                return;

            if (page != null)
                Destroy(page.gameObject);
            ReleaseAsset(loadedPage.AssetLoader, loadedPage.AssetLoadHandle);
        }

        private static void ReleaseAsset(IAssetLoader assetLoader, AssetLoadHandle<GameObject> assetLoadHandle)
        {
            try
            {
                assetLoader.Release(assetLoadHandle);
            }
            catch (Exception exception)
            {
                // Log it here so that it neither replaces the exception of the transition nor stops releasing the other pages.
                Debug.LogException(exception);
            }
        }

        private void ThrowIfContainerDestroyed()
        {
            if (this == null)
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
        ///     Loads the page and adds it to <see cref="_loadedPages" />.
        ///     If it fails, nothing remains in the scene and the asset is released.
        /// </summary>
        private async Awaitable<Page> LoadPageAsync(Type pageType, string resourceKey, bool loadAsync)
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
                if (!instance.TryGetComponent(pageType, out var c))
                    c = instance.AddComponent(pageType);

                // AddComponent returns null if the prefab already has another type of page.
                if (!(c is Page page))
                    throw new InvalidCastException(
                        $"The component of type '{pageType}' could not be obtained as a page from the resource '{resourceKey}'.");

                _loadedPages.Add(page, new LoadedPage(page, assetLoader, assetLoadHandle));
                return page;
            }
            catch
            {
                if (instance != null)
                    Destroy(instance);
                ReleaseAsset(assetLoader, assetLoadHandle);
                throw;
            }
        }

        private sealed class LoadedPage
        {
            public LoadedPage(Page page, IAssetLoader assetLoader, AssetLoadHandle<GameObject> assetLoadHandle)
            {
                Page = page;
                AssetLoader = assetLoader;
                AssetLoadHandle = assetLoadHandle;
            }

            public Page Page { get; }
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
