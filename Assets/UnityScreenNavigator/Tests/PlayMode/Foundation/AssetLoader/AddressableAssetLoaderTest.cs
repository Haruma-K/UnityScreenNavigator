#if USN_USE_ADDRESSABLES
using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.TestTools;

namespace UnityScreenNavigator.Tests.PlayMode.Foundation.AssetLoader
{
    public abstract class AddressableAssetLoaderTest
    {
        private const string PrefabKey = "AddressableAssetLoaderTest/Backdrop";
        private const string PrefabPath = "DefaultModalBackdrop";

        private static readonly ResourcesPrefabProvider Provider = new ResourcesPrefabProvider();
        private readonly AddressableAssetLoader _loader = new AddressableAssetLoader();
        private ResourceLocationMap _locator;
        private PrefabLoad _prefabLoad;

        [SetUp]
        public async Task SetUp()
        {
            await Addressables.InitializeAsync().Task;
            _prefabLoad = new PrefabLoad();
            var location = new ResourceLocationBase(PrefabKey, PrefabPath, Provider.ProviderId, typeof(GameObject))
            {
                Data = _prefabLoad
            };
            _locator = new ResourceLocationMap(nameof(AddressableAssetLoaderTest));
            _locator.Add(PrefabKey, location);
            Addressables.ResourceManager.ResourceProviders.Add(Provider);
            Addressables.AddResourceLocator(_locator);
        }

        [TearDown]
        public void TearDown()
        {
            Addressables.RemoveResourceLocator(_locator);
            Addressables.ResourceManager.ResourceProviders.Remove(Provider);
        }

        public sealed class LoadAsync : AddressableAssetLoaderTest
        {
            [Test]
            public async Task 登録済みのキーを指定する_対応するプレハブを持つハンドルを返す()
            {
                var load = _loader.LoadAsync<GameObject>(PrefabKey);
                _prefabLoad.Complete();

                using var handle = await load;
                Assert.That(handle.Asset, Is.SameAs(Resources.Load<GameObject>(PrefabPath)));
            }

            [Test]
            public async Task 存在しないキーを指定する_InvalidKeyExceptionを返す()
            {
                const string missingKey = "AddressableAssetLoaderTest/Missing";
                LogAssert.Expect(LogType.Error, new Regex($"{nameof(InvalidKeyException)}.*{missingKey}"));

                var loadTask = _loader.LoadAsync<GameObject>(missingKey).AsTask();
                var exception = await CaptureLoadExceptionAsync(loadTask);

                Assert.That(exception, Is.TypeOf<InvalidKeyException>());
            }

            [Test]
            public async Task ロード中にキャンセルを要求する_タスクがキャンセル状態になる()
            {
                using var cancellation = new CancellationTokenSource();
                var loadTask = _loader.LoadAsync<GameObject>(PrefabKey, cancellation.Token).AsTask();
                try
                {
                    Assert.That(loadTask.IsCompleted, Is.False);
                    cancellation.Cancel();
                }
                finally
                {
                    _prefabLoad.Complete();
                }

                await CaptureLoadExceptionAsync(loadTask);
                Assert.That(loadTask.IsCanceled, Is.True);
            }

            [Test]
            public async Task 同じキーを二度ロードする_両方のハンドルを破棄するとアセットを一度だけ解放する()
            {
                var firstLoad = _loader.LoadAsync<GameObject>(PrefabKey);
                var secondLoad = _loader.LoadAsync<GameObject>(PrefabKey);
                _prefabLoad.Complete();
                using var firstHandle = await firstLoad;
                using var secondHandle = await secondLoad;

                firstHandle.Dispose();
                firstHandle.Dispose();
                Assert.That(_prefabLoad.ReleaseCount, Is.Zero);

                secondHandle.Dispose();
                Assert.That(_prefabLoad.ReleaseCount, Is.EqualTo(1));
            }
        }

        private static async Task<Exception> CaptureLoadExceptionAsync(Task<AssetHandle<GameObject>> loadTask)
        {
            try
            {
                using var handle = await loadTask;
            }
            catch (Exception exception)
            {
                return exception;
            }

            return null;
        }

        // ResourceManager caches providers by ID, so keep each test's state on its location.
        private sealed class PrefabLoad
        {
            public ProvideHandle? PendingLoad { get; set; }
            public int ReleaseCount { get; set; }

            public void Complete()
            {
                var pendingLoad = PendingLoad ?? throw new InvalidOperationException("No prefab load is pending.");
                PendingLoad = null;
                var prefab = Resources.Load<GameObject>(pendingLoad.Location.InternalId);
                pendingLoad.Complete(prefab, prefab != null, null);
            }
        }

        private sealed class ResourcesPrefabProvider : ResourceProviderBase
        {
            public override void Provide(ProvideHandle provideHandle)
            {
                var load = (PrefabLoad)provideHandle.Location.Data;
                load.PendingLoad = provideHandle;
            }

            public override void Release(IResourceLocation location, object obj)
            {
                var load = (PrefabLoad)location.Data;
                load.ReleaseCount++;
            }
        }
    }
}
#endif
