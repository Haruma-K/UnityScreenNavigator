using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    /// <summary>
    ///     Allows you to register preloaded assets.
    /// </summary>
    public sealed class PreloadedAssetLoader : IAssetLoader
    {
        public Dictionary<string, Object> PreloadedObjects { get; } = new Dictionary<string, Object>();

        public async Awaitable<AssetHandle<T>> LoadAsync<T>(string key, CancellationToken cancellationToken = default)
            where T : Object
        {
            // Completes immediately on the main thread, so the load finishes in the same frame.
            await Awaitable.MainThreadAsync();
            cancellationToken.ThrowIfCancellationRequested();

            if (!PreloadedObjects.TryGetValue(key, out var obj) || !(obj is T asset) || asset == null)
                throw new InvalidOperationException($"Requested asset（Key: {key}）was not found.");

            // Dispose does nothing because the loader does not own the registered objects.
            return new AssetHandle<T>(asset);
        }

        /// <summary>
        ///     The asset name is used as the key.
        ///     To use a custom key, add the asset directly to <see cref="PreloadedObjects" />.
        /// </summary>
        public void AddObject(Object obj)
        {
            PreloadedObjects.Add(obj.name, obj);
        }
    }
}
