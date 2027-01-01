using System;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityScreenNavigator.Tests.Shared;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public abstract class ResourcePreloaderTest
    {
        private const string ResourceKey = "prefab";
        private const string ReleasedCancellationMessage =
            "The preload was canceled because the resource has been released.";

        private GameObject _asset;
        private FakeAssetLoader _assetLoader;
        private ResourcePreloader _resourcePreloader;
        private bool _isDestroyed;

        [SetUp]
        public void SetUp()
        {
            _asset = new GameObject(ResourceKey);
            _assetLoader = new FakeAssetLoader();
            _assetLoader.Register(ResourceKey, _asset);
            _isDestroyed = false;
            _resourcePreloader = new ResourcePreloader(() => _isDestroyed);
        }

        [TearDown]
        public void TearDown()
        {
            _isDestroyed = true;
            _resourcePreloader.ReleaseAllPreloadedResources();
            Object.DestroyImmediate(_asset);
        }

        public sealed class ReleasePreloaded : ResourcePreloaderTest
        {
            [Test]
            public void 未要求のキーを指定する_例外を投げる()
            {
                var exception = Assert.Throws<InvalidOperationException>(
                    () => _resourcePreloader.ReleasePreloaded(ResourceKey));

                Assert.That(exception.Message, Is.EqualTo("The resource with key \"prefab\" is not preloaded."));
            }

            [Test]
            public async Task コンテナの破棄で解放されたキーを指定する_例外を投げない()
            {
                await _resourcePreloader.Preload(ResourceKey, () => _assetLoader);
                _isDestroyed = true;
                _resourcePreloader.ReleaseAllPreloadedResources();

                Assert.DoesNotThrow(() => _resourcePreloader.ReleasePreloaded(ResourceKey));
            }

            [Test]
            public async Task ロード中のキーを指定する_ロードと先読みをキャンセルする()
            {
                _assetLoader.CompletesImmediately = false;
                var preload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);

                _resourcePreloader.ReleasePreloaded(ResourceKey);

                var exception = await CapturePreloadExceptionAsync(preload);
                Assert.That(exception, Is.TypeOf<OperationCanceledException>());
                Assert.That(exception.Message, Is.EqualTo(ReleasedCancellationMessage));
                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.False);
                Assert.That(_assetLoader.PendingLoadCount(ResourceKey), Is.Zero);
                LogAssert.NoUnexpectedReceived();
            }
        }

        public sealed class ReleaseAllPreloadedResources : ResourcePreloaderTest
        {
            [Test]
            public async Task キャンセル通知中にロードが成功する_先読みをキャンセルしてハンドルを一度だけ解放する()
            {
                _assetLoader.CompletesImmediately = false;
                _assetLoader.CompletesDuringCancellation = true;
                var preload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);

                _resourcePreloader.ReleaseAllPreloadedResources();

                Assert.That(await CapturePreloadExceptionAsync(preload), Is.TypeOf<OperationCanceledException>());
                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.False);
                Assert.That(_assetLoader.ReleaseCount(ResourceKey), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }
        }

        private static async Task<Exception> CapturePreloadExceptionAsync(Awaitable preload)
        {
            try
            {
                await preload;
            }
            catch (Exception exception)
            {
                return exception;
            }

            return null;
        }
    }
}
