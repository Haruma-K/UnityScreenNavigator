using System;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    public interface IAssetLoader
    {
        /// <summary>
        ///     Loads the asset. It is called on the main thread.
        ///     The loader owns the resources until the returned <see cref="Awaitable{T}" /> succeeds,
        ///     so it has to release them by itself before throwing an exception, including cancellation.
        ///     After it succeeds, the caller owns the handle and disposes it when the asset is no longer needed.
        ///     Every call has to return a new handle that can be disposed independently of the others.
        /// </summary>
        /// <param name="key"></param>
        /// <param name="cancellationToken">
        ///     Cancels only the load in progress. It does not affect the handle that has already been returned.
        /// </param>
        /// <exception cref="OperationCanceledException">The load was canceled.</exception>
        Awaitable<AssetHandle<T>> LoadAsync<T>(string key, CancellationToken cancellationToken = default)
            where T : Object;
    }
}
