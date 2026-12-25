using System;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    /// <summary>
    ///     Ownership of a loaded asset. The owner calls <see cref="Dispose" /> when the asset is no longer needed.
    /// </summary>
    public sealed class AssetHandle<T> : IDisposable where T : Object
    {
        private Action _onDispose;

        /// <param name="asset"></param>
        /// <param name="onDispose">Releases the asset. It is called at most once.</param>
        /// <exception cref="ArgumentNullException"><paramref name="asset" /> is null or has been destroyed.</exception>
        public AssetHandle(T asset, Action onDispose = null)
        {
            if (asset == null)
                throw new ArgumentNullException(nameof(asset));

            Asset = asset;
            _onDispose = onDispose;
        }

        public T Asset { get; }

        public void Dispose()
        {
            // Clear it first so that it is never called again, even if it throws an exception or disposes this handle.
            var onDispose = _onDispose;
            _onDispose = null;
            onDispose?.Invoke();
        }
    }
}
