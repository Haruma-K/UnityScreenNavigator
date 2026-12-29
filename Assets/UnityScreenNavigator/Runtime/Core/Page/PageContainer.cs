using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace UnityScreenNavigator
{
    [RequireComponent(typeof(RectMask2D))]
    public sealed class PageContainer : MonoBehaviour, IScreenContainer
    {
        private static readonly ContainerRegistry<PageContainer> Registry = new();

        [SerializeField] private string _name;

        private readonly List<IPageContainerCallbackReceiver> _callbackReceivers = new();

        // Not destroyCancellationToken, because the load has to be canceled after the pages are released in OnDestroy.
        private readonly CancellationTokenSource _destroyCancellation = new();

        // All the pages that the container has to destroy. In addition to the pages in the history,
        // this includes the page being pushed and the pages waiting for Cleanup after leaving the history.
        private readonly LoadedScreenOwner<Page> _loadedPageOwner =
            new("page", page => page.BeforeRelease());

        private readonly List<string> _orderedPageIds = new();

        private readonly Dictionary<string, Page> _pages = new();

        private IAssetLoader _assetLoader;

        private CanvasGroup _canvasGroup;
        private bool _interactable;
        private bool _isInteractionLocked;

        private bool _isActivePageStacked;
        private bool _isDestroyed;
        private PageLifecycleHandler _lifecycleHandler;

        private ResourcePreloader _resourcePreloader;
        private ScreenContainerTransitionHandler _transitionHandler;
        public static IReadOnlyList<PageContainer> Instances => Registry.Instances;

        // The container is not yet equal to null in OnDestroy, but the transition or the preload may resume synchronously there.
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
        ///     List of PageIds sorted in the order they are stacked.
        /// </summary>
        public IReadOnlyList<string> OrderedPageIds => _orderedPageIds;

        /// <summary>
        ///     Map of PageId to Page.
        /// </summary>
        public IReadOnlyDictionary<string, Page> Pages => _pages;

        private void Awake()
        {
            _callbackReceivers.AddRange(GetComponents<IPageContainerCallbackReceiver>());

            _canvasGroup = gameObject.GetOrAddComponent<CanvasGroup>();
            _interactable = ScreenContainerTransitionHandler.GetInitialInteractable(_canvasGroup);
            _lifecycleHandler = new PageLifecycleHandler(_callbackReceivers, () => IsDestroyed);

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
                _loadedPageOwner.ReleaseAllInHistoryOrder(_orderedPageIds.Select(pageId => _pages[pageId]));

                _pages.Clear();
                _orderedPageIds.Clear();

                Registry.RemoveName(_name, this);
                Registry.RemoveFromTransformCache(this);
            }
            finally
            {
                Registry.RemoveInstance(this);

                ScreenContainerTransitionHandler.PreserveInteractableOnDestroy(_canvasGroup,
                    _isInteractionLocked ? _interactable : null, () =>
                    {
                        // Release them after the pages because Cleanup of a page may call ReleasePreloaded.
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
        ///     Get the <see cref="PageContainer" /> that manages the page to which <see cref="transform" /> belongs.
        /// </summary>
        /// <param name="transform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="transform" />.</param>
        /// <returns></returns>
        public static PageContainer Of(Transform transform, bool useCache = true)
        {
            return Registry.Of(transform, useCache);
        }

        /// <summary>
        ///     Get the <see cref="PageContainer" /> that manages the page to which <see cref="rectTransform" /> belongs.
        /// </summary>
        /// <param name="rectTransform"></param>
        /// <param name="useCache">Use the previous result for the <see cref="rectTransform" />.</param>
        /// <returns></returns>
        public static PageContainer Of(RectTransform rectTransform, bool useCache = true)
        {
            return Registry.Of(rectTransform, useCache);
        }

        /// <summary>
        ///     Find the <see cref="PageContainer" /> of <see cref="containerName" />.
        /// </summary>
        /// <param name="containerName"></param>
        /// <returns></returns>
        public static PageContainer Find(string containerName)
        {
            return Registry.Find(containerName);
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
        /// <param name="onLoad"></param>
        /// <returns></returns>
        public Awaitable Push(
            string resourceKey,
            bool playAnimation,
            bool stack = true,
            string pageId = null,
            Action<(string pageId, Page page)> onLoad = null
        )
        {
            return PushAsync(typeof(Page),
                resourceKey,
                playAnimation,
                stack,
                onLoad,
                pageId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Push new page.
        /// </summary>
        /// <param name="pageType"></param>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="stack"></param>
        /// <param name="pageId"></param>
        /// <param name="onLoad"></param>
        /// <returns></returns>
        public Awaitable Push(
            Type pageType,
            string resourceKey,
            bool playAnimation,
            bool stack = true,
            string pageId = null,
            Action<(string pageId, Page page)> onLoad = null
        )
        {
            return PushAsync(pageType,
                resourceKey,
                playAnimation,
                stack,
                onLoad,
                pageId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Push new page.
        /// </summary>
        /// <param name="resourceKey"></param>
        /// <param name="playAnimation"></param>
        /// <param name="stack"></param>
        /// <param name="pageId"></param>
        /// <param name="onLoad"></param>
        /// <typeparam name="TPage"></typeparam>
        /// <returns></returns>
        public Awaitable Push<TPage>(
            string resourceKey,
            bool playAnimation,
            bool stack = true,
            string pageId = null,
            Action<(string pageId, TPage page)> onLoad = null
        )
            where TPage : Page
        {
            return PushAsync(typeof(TPage),
                resourceKey,
                playAnimation,
                stack,
                x => onLoad?.Invoke((x.pageId, (TPage)x.page)),
                pageId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        /// <summary>
        ///     Pop pages.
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
        ///     Pop pages.
        /// </summary>
        /// <param name="playAnimation"></param>
        /// <param name="destinationPageId"></param>
        /// <returns></returns>
        public Awaitable Pop(bool playAnimation, string destinationPageId)
        {
            return PopToDestinationAsync(playAnimation, destinationPageId)
                .LogContainerOperationExceptionsAndRethrow(() => IsDestroyed);
        }

        private async Awaitable PushAsync(
            Type pageType,
            string resourceKey,
            bool playAnimation,
            bool stack = true,
            Action<(string pageId, Page page)> onLoad = null,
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
            var restoreTopPage = false;
            try
            {
                pageId ??= Guid.NewGuid().ToString();

                var enterPage = await LoadPageAsync(pageType, resourceKey);
                var context = PagePushContext.Create(pageId, enterPage, _orderedPageIds, _pages, _isActivePageStacked);
                await PreparePushAsync(context, onLoad);

                // The transition is committed here. Even if the subsequent steps fail, it proceeds to the final state.
                transitionExceptions.AddRange(await _lifecycleHandler.ExecutePush(context, playAnimation));

                if (!IsDestroyed)
                {
                    if (context.ShouldRemoveExitPage)
                    {
                        RemoveFromHistory(context.ExitPageId);
                        removedPages.Add(context.ExitPage);
                    }

                    if (context.EnterPage != null)
                    {
                        _pages.Add(context.EnterPageId, context.EnterPage);
                        _orderedPageIds.Add(context.EnterPageId);
                        _isActivePageStacked = stack;
                    }
                    else
                    {
                        removedPages.Add(context.EnterPage);
                        restoreTopPage = true;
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
                        RestoreHistoryAfterPush(removedPages, restoreTopPage);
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

            // Resource cleanup isn't tied to the transition itself, so it should be handled asynchronously in the background.
            _loadedPageOwner.CleanupAndReleaseAsync(removedPages, () => IsDestroyed).Forget();

            ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(transitionExceptions);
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

                _loadedPageOwner.MarkInitializationStarted(context.EnterPage);
                await context.EnterPage.AfterLoad((RectTransform)transform);
                ThrowIfContainerDestroyed();

                await _lifecycleHandler.BeforePush(context);
                ThrowIfContainerDestroyed();
            }
            catch
            {
                // Hide it now because it is not destroyed until Cleanup finishes.
                context.EnterPage.CancelEnter();
                if (context.EnterPage == null)
                    _loadedPageOwner.Hide(context.EnterPage);

                _loadedPageOwner.CleanupAndReleaseAsync(context.EnterPage, () => IsDestroyed).Forget();
                throw;
            }
        }

        private async Awaitable PopToDestinationAsync(bool playAnimation, string destinationPageId)
        {
            ThrowIfContainerDestroyed();

            var popCount = PagePopContext.CalculatePopCount(_orderedPageIds, destinationPageId);
            await PopAsync(playAnimation, popCount);
        }

        private async Awaitable PopAsync(bool playAnimation, int popCount = 1)
        {
            ThrowIfContainerDestroyed();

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
                transitionExceptions.AddRange(await _lifecycleHandler.ExecutePop(context, playAnimation));

                if (!IsDestroyed)
                {
                    foreach (var exitPageId in context.ExitPageIds)
                        RemoveFromHistory(exitPageId);

                    removedPages.AddRange(context.ExitPages);
                    _isActivePageStacked = true;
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
            _loadedPageOwner.CleanupAndReleaseAsync(removedPages, () => IsDestroyed).Forget();

            ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(transitionExceptions);
        }

        private void ThrowIfContainerDestroyed()
        {
            if (IsDestroyed)
                throw ScreenTransitionExceptionHandler.CreateContainerDestroyedException();
        }

        private void RemoveFromHistory(string pageId)
        {
            _pages.Remove(pageId);
            _orderedPageIds.Remove(pageId);
        }

        private void RestoreHistoryAfterPush(List<Page> removedPages, bool restoreTopPage)
        {
            for (var i = _orderedPageIds.Count - 1; i >= 0; i--)
            {
                var pageId = _orderedPageIds[i];
                var page = _pages[pageId];
                if (page != null)
                    continue;

                if (i == _orderedPageIds.Count - 1)
                    restoreTopPage = true;

                _pages.Remove(pageId);
                _orderedPageIds.RemoveAt(i);
                removedPages.Add(page);
            }

            if (!restoreTopPage)
                return;

            _isActivePageStacked = true;
            if (_orderedPageIds.Count > 0)
                _pages[_orderedPageIds[_orderedPageIds.Count - 1]].RestoreVisibility();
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
        ///     Loads the page and adds it to <see cref="_loadedPageOwner" />.
        ///     If it fails, nothing remains in the scene and the asset is released.
        /// </summary>
        private async Awaitable<Page> LoadPageAsync(Type pageType, string resourceKey)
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

            return _loadedPageOwner.InstantiateAndTrack(assetHandle, pageType, resourceKey);
        }
    }
}
