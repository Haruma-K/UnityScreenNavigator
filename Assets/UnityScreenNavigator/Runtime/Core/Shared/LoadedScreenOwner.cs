#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    internal sealed class LoadedScreenOwner<TScreen> where TScreen : MonoBehaviour
    {
        private readonly Dictionary<TScreen, LoadedScreen> _loadedScreens = new();
        private readonly string _screenKind;
        private readonly Func<TScreen, Awaitable> _beforeRelease;

        internal LoadedScreenOwner(string screenKind, Func<TScreen, Awaitable> beforeRelease)
        {
            _screenKind = screenKind;
            _beforeRelease = beforeRelease;
        }

        /// <summary>
        ///     Takes ownership of the asset handle.
        ///     If creation or tracking fails, nothing instantiated by this method remains in the scene and the asset is released.
        /// </summary>
        internal TScreen InstantiateAndTrack(
            AssetHandle<GameObject> assetHandle,
            Type screenType,
            string resourceKey,
            Action? throwIfCanceledBeforeTracking = null
        )
        {
            GameObject? instance = null;
            try
            {
                instance = Object.Instantiate(assetHandle.Asset);
                if (!instance.TryGetComponent(screenType, out var component))
                    component = instance.AddComponent(screenType);

                // AddComponent returns null if the prefab already has another type of screen.
                if (!(component is TScreen screen))
                    throw new InvalidCastException(
                        $"The component of type '{screenType}' could not be obtained as a {_screenKind} from the resource '{resourceKey}'.");

                throwIfCanceledBeforeTracking?.Invoke();

                _loadedScreens.Add(screen, new LoadedScreen(screen, assetHandle));
                return screen;
            }
            catch
            {
                if (instance != null)
                    Object.Destroy(instance);
                assetHandle.DisposeAndLogException();
                throw;
            }
        }

        internal void MarkInitializationStarted(TScreen screen)
        {
            _loadedScreens[screen].NeedsCleanup = true;
        }

        /// <summary>
        ///     Runs CleanupAsync on each screen in order and destroys each screen after its CleanupAsync finishes.
        ///     Exceptions are logged so that the remaining screens are always released.
        /// </summary>
        internal async Awaitable CleanupAndReleaseAsync(IReadOnlyList<TScreen> screens, Func<bool> isContainerDestroyed)
        {
            foreach (var screen in screens)
                await CleanupAndReleaseAsync(screen, isContainerDestroyed);
        }

        internal async Awaitable CleanupAndReleaseAsync(TScreen screen, Func<bool> isContainerDestroyed)
        {
            await CleanupIfNeededAsync(screen, isContainerDestroyed);
            ReleaseIfOwned(screen);
        }

        /// <summary>
        ///     Starts CleanupAsync on all the given screens and waits for every CleanupAsync before destroying and releasing them.
        /// </summary>
        internal async Awaitable CleanupAllAndReleaseAsync(IReadOnlyList<TScreen> screens, Func<bool> isContainerDestroyed)
        {
            var cleanups = new Awaitable[screens.Count];
            for (var index = 0; index < screens.Count; index++)
                cleanups[index] = CleanupIfNeededAsync(screens[index], isContainerDestroyed);

            foreach (var cleanup in cleanups)
                await cleanup;

            foreach (var screen in screens)
                ReleaseIfOwned(screen);
        }

        /// <summary>
        ///     Processes the history in stack order before releasing the remaining screens.
        ///     For each screen, starts CleanupAsync if needed, then destroys the screen and releases its asset
        ///     without waiting for CleanupAsync to finish.
        /// </summary>
        internal void ReleaseAllInHistoryOrder(IEnumerable<TScreen> screensInHistory)
        {
            var loadedScreensInHistory = screensInHistory.Select(screen => _loadedScreens[screen]).ToArray();
            var remainingLoadedScreens = _loadedScreens.Values.Except(loadedScreensInHistory);

            // Enumerate a copy because CleanupAsync may complete the release of another screen.
            foreach (var loadedScreen in loadedScreensInHistory.Concat(remainingLoadedScreens).ToArray())
            {
                if (!_loadedScreens.Remove(loadedScreen.Screen))
                    continue;

                StartCleanupIfNeeded(loadedScreen);
                DestroyAndReleaseAsset(loadedScreen);
            }
        }

        /// <summary>
        ///     Destroys all the loaded screens without waiting for their CleanupAsync.
        /// </summary>
        internal void ReleaseAllAfterStartingCleanup()
        {
            // Take ownership of the whole batch before CleanupAsync can resume a registration that would release a screen.
            var loadedScreens = _loadedScreens.Values.ToArray();
            _loadedScreens.Clear();

            foreach (var loadedScreen in loadedScreens)
                StartCleanupIfNeeded(loadedScreen);

            foreach (var loadedScreen in loadedScreens)
                DestroyAndReleaseAsset(loadedScreen);
        }

        /// <summary>
        ///     Destroys and releases the screens outside the given list without running CleanupAsync.
        /// </summary>
        internal void ReleaseAllExcept(IReadOnlyList<TScreen> screensToKeep)
        {
            var screensToRelease = _loadedScreens.Keys.Except(screensToKeep).ToArray();
            foreach (var screen in screensToRelease)
                ReleaseIfOwned(screen);
        }

        private async Awaitable CleanupIfNeededAsync(TScreen screen, Func<bool> isContainerDestroyed)
        {
            if (!_loadedScreens.TryGetValue(screen, out var loadedScreen) || !loadedScreen.NeedsCleanup)
                return;

            loadedScreen.NeedsCleanup = false;
            try
            {
                await _beforeRelease(screen);
            }
            catch (OperationCanceledException) when (isContainerDestroyed())
            {
                // Cancellation when the container is destroyed is expected during normal scene unloads.
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private void ReleaseIfOwned(TScreen screen)
        {
            // The container may have released the screen while waiting for CleanupAsync.
            if (_loadedScreens.Remove(screen, out var loadedScreen))
                DestroyAndReleaseAsset(loadedScreen);
        }

        private void StartCleanupIfNeeded(LoadedScreen loadedScreen)
        {
            if (UnityScreenNavigatorSettings.Instance.CallCleanupWhenDestroy && loadedScreen.NeedsCleanup)
            {
                loadedScreen.NeedsCleanup = false;
                _beforeRelease(loadedScreen.Screen).Forget();
            }
        }

        private static void DestroyAndReleaseAsset(LoadedScreen loadedScreen)
        {
            if (loadedScreen.Screen != null)
                Object.Destroy(loadedScreen.Screen.gameObject);
            loadedScreen.AssetHandle.DisposeAndLogException();
        }

        private sealed class LoadedScreen
        {
            internal LoadedScreen(TScreen screen, AssetHandle<GameObject> assetHandle)
            {
                Screen = screen;
                AssetHandle = assetHandle;
            }

            internal TScreen Screen { get; }
            internal AssetHandle<GameObject> AssetHandle { get; }

            /// <summary>
            ///     True from the start of initialization until the start of CleanupAsync.
            /// </summary>
            internal bool NeedsCleanup { get; set; }
        }
    }
}
