using System;
using System.Threading;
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

        public sealed class Preload : ResourcePreloaderTest
        {
            [Test]
            public async Task ロードが同期完了する_要求と完了を取得できる()
            {
                var preload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);

                Assert.That(preload.IsCompleted, Is.True);
                await preload;

                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.True);
                Assert.That(_resourcePreloader.IsPreloaded(ResourceKey), Is.True);
            }

            [Test]
            public async Task ロードが保留される_要求と完了を区別できる()
            {
                _assetLoader.CompletesImmediately = false;

                var wasRequestedWhenResolvingLoader = false;
                var preload = _resourcePreloader.Preload(ResourceKey, () =>
                {
                    wasRequestedWhenResolvingLoader = _resourcePreloader.IsPreloadRequested(ResourceKey);
                    return _assetLoader;
                });

                Assert.That(wasRequestedWhenResolvingLoader, Is.True);
                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.True);
                Assert.That(_resourcePreloader.IsPreloaded(ResourceKey), Is.False);
                Assert.That(preload.IsCompleted, Is.False);

                _assetLoader.CompleteLoad(ResourceKey);
                await preload;

                Assert.That(_resourcePreloader.IsPreloaded(ResourceKey), Is.True);
            }

            [Test]
            public async Task 要求済みのキーを指定する_追加のロードを始めず例外を投げる()
            {
                _assetLoader.CompletesImmediately = false;
                var firstPreload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);
                const string message = "The resource with key \"prefab\" has already been preloaded.";
                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {message}");

                var duplicatePreload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);
                var exception = await CapturePreloadExceptionAsync(duplicatePreload);

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo(message));
                Assert.That(_assetLoader.LoadCount(ResourceKey), Is.EqualTo(1));

                _assetLoader.CompleteLoad(ResourceKey);
                await firstPreload;
            }

            [Test]
            public async Task ロードに失敗する_元の例外を返し同じキーを再要求できる()
            {
                _assetLoader.CompletesImmediately = false;
                var loadException = new TimeoutException("Load failed.");
                LogAssert.Expect(LogType.Exception, "TimeoutException: Load failed.");
                var preload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);

                _assetLoader.FailLoad(ResourceKey, loadException);

                Assert.That(await CapturePreloadExceptionAsync(preload), Is.SameAs(loadException));
                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.False);

                _assetLoader.CompletesImmediately = true;
                await _resourcePreloader.Preload(ResourceKey, () => _assetLoader);
                Assert.That(_resourcePreloader.IsPreloaded(ResourceKey), Is.True);
            }

            [Test]
            public async Task ローダーが独自にキャンセルする_元の例外をログに出して返す()
            {
                _assetLoader.CompletesImmediately = false;
                using var loaderCancellation = new CancellationTokenSource();
                loaderCancellation.Cancel();
                var loadException = new OperationCanceledException("Load canceled by the loader.",
                    loaderCancellation.Token);
                LogAssert.Expect(LogType.Exception, "OperationCanceledException: Load canceled by the loader.");
                var preload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);

                _assetLoader.FailLoad(ResourceKey, loadException);

                Assert.That(await CapturePreloadExceptionAsync(preload), Is.SameAs(loadException));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task コンテナが破棄済み_ロードせず先読みをキャンセルする()
            {
                _isDestroyed = true;

                var preload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);
                var exception = await CapturePreloadExceptionAsync(preload);

                Assert.That(exception, Is.TypeOf<OperationCanceledException>());
                Assert.That(exception.Message,
                    Is.EqualTo("The preload was canceled because the container has been destroyed."));
                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.False);
                Assert.That(_assetLoader.LoadCount(ResourceKey), Is.Zero);
                LogAssert.NoUnexpectedReceived();
            }
        }

        public sealed class ReleasePreloaded : ResourcePreloaderTest
        {
            [Test]
            public async Task ロード済みのキーを指定する_先読みの状態から外して一度だけ解放する()
            {
                await _resourcePreloader.Preload(ResourceKey, () => _assetLoader);

                _resourcePreloader.ReleasePreloaded(ResourceKey);

                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.False);
                Assert.That(_resourcePreloader.IsPreloaded(ResourceKey), Is.False);
                Assert.That(_assetLoader.ReleaseCount(ResourceKey), Is.EqualTo(1));
            }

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

            [Test]
            public async Task 解放したロードが同じキーの再要求後に完了する_新しい要求を保持する()
            {
                _assetLoader.CompletesImmediately = false;
                _assetLoader.IgnoresCancellation = true;
                var releasedPreload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);
                _resourcePreloader.ReleasePreloaded(ResourceKey);
                var latestPreload = _resourcePreloader.Preload(ResourceKey, () => _assetLoader);

                Assert.That(releasedPreload.IsCompleted, Is.False);
                _assetLoader.CompleteLoad(ResourceKey);

                Assert.That(await CapturePreloadExceptionAsync(releasedPreload), Is.TypeOf<OperationCanceledException>());
                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.True);
                Assert.That(_resourcePreloader.IsPreloaded(ResourceKey), Is.False);
                Assert.That(_assetLoader.ReleaseCount(ResourceKey), Is.EqualTo(1));

                _assetLoader.CompleteLoad(ResourceKey);
                await latestPreload;
                Assert.That(_resourcePreloader.IsPreloaded(ResourceKey), Is.True);
                LogAssert.NoUnexpectedReceived();
            }
        }

        public sealed class ReleaseAllPreloadedResources : ResourcePreloaderTest
        {
            [Test]
            public async Task ロード済みとロード中のリソースがある_すべての先読みを解除する()
            {
                const string pendingKey = "pending";
                _assetLoader.Register(pendingKey, _asset);
                await _resourcePreloader.Preload(ResourceKey, () => _assetLoader);
                _assetLoader.CompletesImmediately = false;
                var pendingPreload = _resourcePreloader.Preload(pendingKey, () => _assetLoader);

                _resourcePreloader.ReleaseAllPreloadedResources();

                Assert.That(await CapturePreloadExceptionAsync(pendingPreload), Is.TypeOf<OperationCanceledException>());
                Assert.That(_assetLoader.ReleasedKeys, Is.EqualTo(new[] { ResourceKey }));
                Assert.That(_assetLoader.PendingLoadCount(pendingKey), Is.Zero);
                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.False);
                Assert.That(_resourcePreloader.IsPreloadRequested(pendingKey), Is.False);
                LogAssert.NoUnexpectedReceived();
            }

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

            [Test]
            public async Task コンテナが破棄済み_例外をログに出さずすべての先読みを解除する()
            {
                const string pendingKey = "pending";
                _assetLoader.Register(pendingKey, _asset);
                await _resourcePreloader.Preload(ResourceKey, () => _assetLoader);
                _assetLoader.CompletesImmediately = false;
                var pendingPreload = _resourcePreloader.Preload(pendingKey, () => _assetLoader);

                _isDestroyed = true;
                _resourcePreloader.ReleaseAllPreloadedResources();

                var exception = await CapturePreloadExceptionAsync(pendingPreload);
                Assert.That(exception, Is.TypeOf<OperationCanceledException>());
                Assert.That(exception.Message,
                    Is.EqualTo("The preload was canceled because the container has been destroyed."));
                Assert.That(_assetLoader.ReleaseCount(ResourceKey), Is.EqualTo(1));
                Assert.That(_resourcePreloader.IsPreloadRequested(ResourceKey), Is.False);
                Assert.That(_resourcePreloader.IsPreloadRequested(pendingKey), Is.False);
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
