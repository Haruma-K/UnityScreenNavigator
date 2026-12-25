using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    /// <summary>
    ///     <see cref="IAssetLoader" /> that allows you to register preloaded assets.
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

            // The registered objects are not owned by this class, so nothing is done on Dispose.
            return new AssetHandle<T>(asset);
        }

        /// <summary>
        ///     Add a object to <see cref="PreloadedObjects" />. The asset name is used as the key.
        ///     If you want to set your own key, add item to <see cref="PreloadedObjects" /> directly.
        /// </summary>
        /// <param name="obj"></param>
        public void AddObject(Object obj)
        {
            PreloadedObjects.Add(obj.name, obj);
        }
    }
}
