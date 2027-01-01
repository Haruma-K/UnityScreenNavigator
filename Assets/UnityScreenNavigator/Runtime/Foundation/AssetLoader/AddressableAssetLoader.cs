#if USN_USE_ADDRESSABLES
using System;
using System.Threading;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    public sealed class AddressableAssetLoader : IAssetLoader
    {
        public async Awaitable<AssetHandle<T>> LoadAsync<T>(string key, CancellationToken cancellationToken = default)
            where T : Object
        {
            cancellationToken.ThrowIfCancellationRequested();

            var operation = Addressables.LoadAssetAsync<T>(key);
            try
            {
                // Do not resume from the Completed event, which runs during the Addressables update.
                // Calling WaitForCompletion after the load would reenter the update and fail.
                while (!operation.IsDone)
                    await Awaitable.NextFrameAsync(cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                if (operation.Status != AsyncOperationStatus.Succeeded)
                    throw operation.OperationException
                          ?? new InvalidOperationException($"Failed to load the asset (Key: {key}).");

                return new AssetHandle<T>(operation.Result, () => Addressables.Release(operation));
            }
            catch
            {
                // Releasing an operation that Addressables has already discarded would mask the original exception.
                if (operation.IsValid())
                    Addressables.Release(operation);
                throw;
            }
        }
    }
}
#endif