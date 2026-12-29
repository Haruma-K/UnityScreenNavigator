using System;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    internal static class AssetLoaderExtensions
    {
        /// <summary>
        ///     Loads the asset, but stops waiting as soon as it is canceled even if the loader ignores the cancellation.
        ///     If the loader returns the handle after that, it is disposed because nobody receives it.
        ///     The result is always returned on the main thread, even if the loader finishes on another thread.
        /// </summary>
        internal static async Awaitable<AssetHandle<T>> LoadUntilCanceledAsync<T>(this IAssetLoader assetLoader,
            string resourceKey, CancellationToken cancellationToken) where T : Object
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Completed by either the load or the cancellation, whichever comes first.
            var loadCompletion = new AwaitableCompletionSource<AssetHandle<T>>();
            using (cancellationToken.Register(() => loadCompletion.TrySetCanceled()))
            {
                Load();
                return await loadCompletion.Awaitable;
            }

            async void Load()
            {
                AssetHandle<T> assetHandle = null;
                Exception loadException = null;
                try
                {
                    assetHandle = await assetLoader.LoadAsync<T>(resourceKey, cancellationToken);
                    if (assetHandle == null)
                        loadException = new InvalidOperationException(
                            $"The asset loader returned null instead of the handle (Key: {resourceKey}).");
                }
                catch (Exception exception)
                {
                    loadException = exception;
                }

                await Awaitable.MainThreadAsync();

                // The loader's cancellation callback can finish the load before our callback runs.
                if (loadException != null)
                    loadCompletion.TrySetException(loadException);
                else if (cancellationToken.IsCancellationRequested || !loadCompletion.TrySetResult(assetHandle))
                    assetHandle.DisposeAndLogException();
            }
        }

        /// <summary>
        ///     Logs the exception so that it neither replaces the original exception nor stops the remaining cleanup.
        /// </summary>
        internal static void DisposeAndLogException(this IDisposable disposable)
        {
            try
            {
                disposable.Dispose();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        /// <summary>
        ///     Resumes the canceled operations synchronously, so update the state before calling this.
        ///     The exceptions thrown by the callbacks that the asset loaders registered are logged
        ///     so that they do not stop the remaining cleanup.
        /// </summary>
        internal static void CancelAndLogException(this CancellationTokenSource cancellation)
        {
            try
            {
                cancellation.Cancel();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

            cancellation.Dispose();
        }
    }
}
