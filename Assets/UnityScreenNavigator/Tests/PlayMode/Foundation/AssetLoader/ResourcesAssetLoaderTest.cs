using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;

namespace UnityScreenNavigator.Tests.PlayMode.Foundation.AssetLoader
{
    public sealed class ResourcesAssetLoaderTest
    {
        public sealed class LoadAsync
        {
            // The prefab included in the Resources folder of this package.
            private const string ExistingKey = "DefaultModalBackdrop";

            private readonly ResourcesAssetLoader _assetLoader = new();

            [Test]
            public async Task 存在するキーを指定する_アセットを返す()
            {
                var load = _assetLoader.LoadAsync<GameObject>(ExistingKey).AsTask();

                await TransitionWaiter.WaitAsync(load);

                Assert.That(load.Result.Asset.name, Is.EqualTo(ExistingKey));
            }

            [Test]
            public async Task 存在しないキーを指定する_InvalidOperationExceptionを返す()
            {
                var load = _assetLoader.LoadAsync<GameObject>("missing").AsTask();

                await TransitionWaiter.WaitUntilAsync(() => load.IsCompleted, "the load to fail");

                Assert.That(load.Exception?.InnerException, Is.TypeOf<InvalidOperationException>());
            }

            [Test]
            public void トークンがキャンセル済み_ロードを始めずキャンセルする()
            {
                var load = _assetLoader.LoadAsync<GameObject>(ExistingKey, new CancellationToken(canceled: true))
                    .AsTask();

                Assert.That(load.IsCanceled, Is.True);
            }

            [Test]
            public async Task ロード中にキャンセルする_アセットを返さずキャンセルする()
            {
                using var cancellation = new CancellationTokenSource();
                var load = _assetLoader.LoadAsync<GameObject>(ExistingKey, cancellation.Token).AsTask();

                cancellation.Cancel();
                await TransitionWaiter.WaitUntilAsync(() => load.IsCompleted, "the load to be canceled");

                Assert.That(load.IsCanceled, Is.True);
            }
        }
    }
}
