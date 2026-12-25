using System;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    public sealed class ResourcesAssetLoader : IAssetLoader
    {
        public async Awaitable<AssetHandle<T>> LoadAsync<T>(string key, CancellationToken cancellationToken = default)
            where T : Object
        {
            cancellationToken.ThrowIfCancellationRequested();

            var request = Resources.LoadAsync<T>(key);
            await Awaitable.FromAsyncOperation(request, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var asset = request.asset as T;
            if (asset == null)
                throw new InvalidOperationException($"Requested asset（Key: {key}）was not found.");

            // Resources.UnloadUnusedAssets() is responsible for releasing assets loaded by Resources.LoadAsync(), so nothing is done on Dispose.
            return new AssetHandle<T>(asset);
        }
    }
}