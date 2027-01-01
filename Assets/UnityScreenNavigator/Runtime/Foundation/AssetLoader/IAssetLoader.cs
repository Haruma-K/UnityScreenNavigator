using System;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    public interface IAssetLoader
    {
        /// <summary>
        ///     Called on the main thread.
        ///     The loader owns the resources until the returned <see cref="Awaitable{T}" /> succeeds.
        ///     On failure or cancellation, the loader must release them before throwing.
        ///     On success, the caller owns the handle and disposes of it when the asset is no longer needed.
        ///     Each call must return a new handle that can be disposed of independently.
        /// </summary>
        /// <param name="cancellationToken">
        ///     Cancels only the load in progress. It does not affect a handle that has already been returned.
        /// </param>
        /// <exception cref="OperationCanceledException">The load was canceled.</exception>
        Awaitable<AssetHandle<T>> LoadAsync<T>(string key, CancellationToken cancellationToken = default)
            where T : Object;
    }
}
