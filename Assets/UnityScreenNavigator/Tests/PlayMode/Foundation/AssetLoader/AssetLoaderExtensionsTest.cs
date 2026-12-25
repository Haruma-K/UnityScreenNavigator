using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.PlayMode.Foundation.AssetLoader
{
    public sealed class AssetLoaderExtensionsTest
    {
        public sealed class LoadUntilCanceledAsync
        {
            [Test]
            public void ローダーがハンドルの代わりにnullを返す_InvalidOperationExceptionを返す()
            {
                var assetLoader = new AssetLoaderReturningNull();

                var load = assetLoader.LoadUntilCanceledAsync<GameObject>("home", CancellationToken.None).AsTask();

                Assert.That(load.Exception?.InnerException, Is.TypeOf<InvalidOperationException>());
            }

            [Test]
            public async Task ローダーが別スレッドで完了する_メインスレッドで結果を返す()
            {
                var asset = new GameObject("home");
                try
                {
                    var mainThreadId = Thread.CurrentThread.ManagedThreadId;
                    var resultThreadId = 0;

                    await TransitionWaiter.WaitAsync(LoadAsync());

                    Assert.That(resultThreadId, Is.EqualTo(mainThreadId));

                    async Awaitable LoadAsync()
                    {
                        var assetLoader = new AssetLoaderFinishingOnBackgroundThread(asset);
                        await assetLoader.LoadUntilCanceledAsync<GameObject>("home", CancellationToken.None);
                        resultThreadId = Thread.CurrentThread.ManagedThreadId;
                    }
                }
                finally
                {
                    Object.Destroy(asset);
                }
            }

            private sealed class AssetLoaderReturningNull : IAssetLoader
            {
                public Awaitable<AssetHandle<T>> LoadAsync<T>(string key,
                    CancellationToken cancellationToken = default) where T : Object
                {
                    var completionSource = new AwaitableCompletionSource<AssetHandle<T>>();
                    completionSource.SetResult(null);
                    return completionSource.Awaitable;
                }
            }

            private sealed class AssetLoaderFinishingOnBackgroundThread : IAssetLoader
            {
                private readonly Object _asset;

                public AssetLoaderFinishingOnBackgroundThread(Object asset)
                {
                    _asset = asset;
                }

                public async Awaitable<AssetHandle<T>> LoadAsync<T>(string key,
                    CancellationToken cancellationToken = default) where T : Object
                {
                    var assetHandle = new AssetHandle<T>((T)_asset);
                    await Awaitable.BackgroundThreadAsync();
                    return assetHandle;
                }
            }
        }
    }
}
