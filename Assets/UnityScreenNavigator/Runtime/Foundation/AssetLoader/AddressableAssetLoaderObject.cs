#if USN_USE_ADDRESSABLES
using System.Threading;
using UnityEngine;

namespace UnityScreenNavigator
{
    [CreateAssetMenu(fileName = "AddressableAssetLoader", menuName = "Resource Loader/Addressable Asset Loader")]
    public sealed class AddressableAssetLoaderObject : AssetLoaderObject, IAssetLoader
    {
        private readonly AddressableAssetLoader _loader = new AddressableAssetLoader();

        public override Awaitable<AssetHandle<T>> LoadAsync<T>(string key,
            CancellationToken cancellationToken = default)
        {
            return _loader.LoadAsync<T>(key, cancellationToken);
        }
    }
}
#endif