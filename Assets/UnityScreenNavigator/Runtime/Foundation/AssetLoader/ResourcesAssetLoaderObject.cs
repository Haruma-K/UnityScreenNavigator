using System.Threading;
using UnityEngine;

namespace UnityScreenNavigator
{
    [CreateAssetMenu(fileName = "ResourcesAssetLoader", menuName = "Resource Loader/Resources Asset Loader")]
    public sealed class ResourcesAssetLoaderObject : AssetLoaderObject, IAssetLoader
    {
        private readonly ResourcesAssetLoader _loader = new ResourcesAssetLoader();

        public override Awaitable<AssetHandle<T>> LoadAsync<T>(string key,
            CancellationToken cancellationToken = default)
        {
            return _loader.LoadAsync<T>(key, cancellationToken);
        }
    }
}