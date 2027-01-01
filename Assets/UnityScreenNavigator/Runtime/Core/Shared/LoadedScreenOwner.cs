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

                var destroyedEventDispatcher = instance.GetOrAddComponent<MonoBehaviourDestroyedEventDispatcher>();
                _loadedScreens.Add(screen, new LoadedScreen(screen, instance, assetHandle, destroyedEventDispatcher));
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

        internal void Hide(TScreen screen)
        {
            if (_loadedScreens.TryGetValue(screen, out var loadedScreen) && loadedScreen.GameObject != null)
                loadedScreen.GameObject.SetActive(false);
        }

        /// <summary>
        ///     Runs Cleanup on each screen in order and destroys each screen after its Cleanup finishes.
        ///     Exceptions are logged so that the remaining screens are always released.
        /// </summary>
        internal async Awaitable CleanupAndReleaseAsync(IReadOnlyList<TScreen> screens, Func<bool> isContainerDestroyed)
        {
            foreach (var screen in screens)
                await CleanupAndReleaseAsync(screen, isContainerDestroyed);
        }

        internal async Awaitable CleanupAndReleaseAsync(TScreen screen, Func<bool> isContainerDestroyed)
        {
            // Another failure path may already be waiting for this screen's Cleanup.
            if (!_loadedScreens.TryGetValue(screen, out var loadedScreen) || loadedScreen.IsReleasing)
                return;

            loadedScreen.IsReleasing = true;
            if (loadedScreen.NeedsCleanup)
            {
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

            // The container may have released the screen while waiting for Cleanup.
            if (_loadedScreens.Remove(screen))
                DestroyAndReleaseAsset(loadedScreen);
        }

        /// <summary>
        ///     Processes the history in stack order before releasing the remaining screens.
        ///     For each screen, starts Cleanup if needed, then destroys the screen and releases its asset
        ///     without waiting for Cleanup to finish.
        /// </summary>
        internal void ReleaseAllInHistoryOrder(IEnumerable<TScreen> screensInHistory)
        {
            var loadedScreensInHistory = screensInHistory.Select(screen => _loadedScreens[screen]).ToArray();
            var remainingLoadedScreens = _loadedScreens.Values.Except(loadedScreensInHistory);

            // Enumerate a copy because Cleanup may complete the release of another screen.
            foreach (var loadedScreen in loadedScreensInHistory.Concat(remainingLoadedScreens).ToArray())
            {
                if (!_loadedScreens.Remove(loadedScreen.Screen))
                    continue;

                StartCleanupIfNeeded(loadedScreen);
                DestroyAndReleaseAsset(loadedScreen);
            }
        }

        /// <summary>
        ///     Destroys all the loaded screens without waiting for their Cleanup.
        /// </summary>
        internal void ReleaseAllAfterStartingCleanup()
        {
            // Take ownership of the whole batch before Cleanup can resume a registration that would release a screen.
            var loadedScreens = _loadedScreens.Values.ToArray();
            _loadedScreens.Clear();

            foreach (var loadedScreen in loadedScreens)
                StartCleanupIfNeeded(loadedScreen);

            foreach (var loadedScreen in loadedScreens)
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
            // Unity only calls OnDestroy on GameObjects that have previously been active.
            loadedScreen.DestroyedEventDispatcher.Dispatch();

            if (loadedScreen.GameObject != null)
                Object.Destroy(loadedScreen.GameObject);
            loadedScreen.AssetHandle.DisposeAndLogException();
        }

        private sealed class LoadedScreen
        {
            internal LoadedScreen(TScreen screen, GameObject gameObject, AssetHandle<GameObject> assetHandle,
                MonoBehaviourDestroyedEventDispatcher destroyedEventDispatcher)
            {
                Screen = screen;
                GameObject = gameObject;
                AssetHandle = assetHandle;
                DestroyedEventDispatcher = destroyedEventDispatcher;
            }

            internal TScreen Screen { get; }
            internal GameObject GameObject { get; }
            internal AssetHandle<GameObject> AssetHandle { get; }
            internal MonoBehaviourDestroyedEventDispatcher DestroyedEventDispatcher { get; }
            internal bool IsReleasing { get; set; }

            /// <summary>
            ///     True from the start of initialization until the start of Cleanup.
            /// </summary>
            internal bool NeedsCleanup { get; set; }
        }
    }
}
