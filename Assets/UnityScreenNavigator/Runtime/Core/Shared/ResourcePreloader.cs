using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class ResourcePreloader
    {
        // The key is the resource key. This includes the resources that are still being loaded.
        private readonly Dictionary<string, PreloadedResource> _preloadedResources = new();

        private readonly Func<bool> _isDestroyed;

        internal ResourcePreloader(Func<bool> isDestroyed)
        {
            _isDestroyed = isDestroyed;
        }

        internal Awaitable Preload(string resourceKey, IAssetLoader assetLoader)
        {
            return Preload(resourceKey, () => assetLoader);
        }

        // Resolve the container's loader after registering the request and inside the preload's exception handling.
        internal Awaitable Preload(string resourceKey, Func<IAssetLoader> getAssetLoader)
        {
            return LogPreloadExceptionsAndRethrow(PreloadAsync(resourceKey, getAssetLoader));
        }

        private async Awaitable PreloadAsync(string resourceKey, Func<IAssetLoader> getAssetLoader)
        {
            if (_isDestroyed())
                throw CreatePreloadCanceledException();

            if (_preloadedResources.ContainsKey(resourceKey))
                throw new InvalidOperationException(
                    $"The resource with key \"${resourceKey}\" has already been preloaded.");

            // Add it before the load because the asset loader may finish immediately or access the container.
            var preloadedResource = new PreloadedResource();
            _preloadedResources.Add(resourceKey, preloadedResource);

            try
            {
                var assetHandle = await getAssetLoader().LoadUntilCanceledAsync<GameObject>(resourceKey,
                    preloadedResource.LoadCancellation.Token);

                // The load is not canceled if it finishes in OnDestroy,
                // or if Unity does not call OnDestroy because the container has never been active.
                if (_isDestroyed())
                {
                    assetHandle.DisposeAndLogException();
                    throw CreatePreloadCanceledException();
                }

                preloadedResource.AssetHandle = assetHandle;
            }
            catch when (preloadedResource.LoadCancellation.IsCancellationRequested)
            {
                // It has already been removed, and another preload may be using the same key.
                throw CreatePreloadCanceledException();
            }
            catch
            {
                _preloadedResources.Remove(resourceKey);
                preloadedResource.LoadCancellation.Dispose();
                throw;
            }
        }

        internal bool IsPreloadRequested(string resourceKey)
        {
            return _preloadedResources.ContainsKey(resourceKey);
        }

        internal bool IsPreloaded(string resourceKey)
        {
            if (!_preloadedResources.TryGetValue(resourceKey, out var preloadedResource)) return false;

            return preloadedResource.AssetHandle != null;
        }

        internal void ReleasePreloaded(string resourceKey)
        {
            if (!_preloadedResources.Remove(resourceKey, out var preloadedResource))
                throw new InvalidOperationException($"The resource with key \"${resourceKey}\" is not preloaded.");

            preloadedResource.Dispose();
        }

        internal void ReleaseAllPreloadedResources()
        {
            var preloadedResources = _preloadedResources.Values.ToArray();
            _preloadedResources.Clear();

            foreach (var preloadedResource in preloadedResources)
                preloadedResource.DisposeAndLogException();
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
            catch (OperationCanceledException) when (_isDestroyed())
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
                _isDestroyed()
                    ? "The preload was canceled because the container has been destroyed."
                    : "The preload was canceled because the resource has been released.");
        }

        private sealed class PreloadedResource : IDisposable
        {
            public CancellationTokenSource LoadCancellation { get; } = new();

            /// <summary>
            ///     Null until the load finishes.
            /// </summary>
            public AssetHandle<GameObject> AssetHandle { get; set; }

            /// <summary>
            ///     Resumes the preload synchronously if it is still being loaded, so remove this from the container first.
            /// </summary>
            public void Dispose()
            {
                if (AssetHandle == null)
                {
                    LoadCancellation.CancelAndLogException();
                }
                else
                {
                    LoadCancellation.Dispose();
                    AssetHandle.Dispose();
                }
            }
        }
    }
}
