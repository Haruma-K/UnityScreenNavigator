using System;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    internal static class AssetLoaderExtensions
    {
        /// <summary>
        ///     Resumes the caller on the main thread even if the loader finishes on another thread.
        /// </summary>
        internal static async Awaitable<AssetHandle<T>> LoadUntilCanceledAsync<T>(this IAssetLoader assetLoader,
            string resourceKey, CancellationToken cancellationToken) where T : Object
        {
            try
            {
                return await assetLoader.LoadAsync<T>(resourceKey, cancellationToken);
            }
            finally
            {
                await Awaitable.MainThreadAsync();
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
        ///     Resumes canceled operations synchronously, so update the state before calling this method.
        ///     Exceptions from cancellation callbacks registered by asset loaders are logged
        ///     so that cleanup can continue.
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
