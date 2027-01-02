using System.Threading;
using UnityEngine;

namespace UnityScreenNavigator
{
    public abstract class AssetLoaderObject : ScriptableObject, IAssetLoader
    {
        public abstract Awaitable<AssetHandle<T>> LoadAsync<T>(string key,
            CancellationToken cancellationToken = default) where T : Object;
    }
}