using System;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.EditMode.Foundation.AssetLoader
{
    public abstract class PreloadedAssetLoaderTest
    {
        private GameObject _asset;
        private PreloadedAssetLoader _assetLoader;

        [SetUp]
        public void SetUp()
        {
            _asset = new GameObject("home");
            _assetLoader = new PreloadedAssetLoader();
            _assetLoader.AddObject(_asset);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_asset);
        }

        public sealed class LoadAsync : PreloadedAssetLoaderTest
        {
            [Test]
            public void 登録済みのキーを指定する_すぐに完了して登録したアセットを返す()
            {
                var load = _assetLoader.LoadAsync<GameObject>("home").AsTask();

                Assert.That(load.IsCompletedSuccessfully, Is.True);
                Assert.That(load.Result.Asset, Is.SameAs(_asset));
            }

            [Test]
            public void 登録していないキーを指定する_InvalidOperationExceptionを返す()
            {
                var load = _assetLoader.LoadAsync<GameObject>("missing").AsTask();

                Assert.That(load.Exception?.InnerException, Is.TypeOf<InvalidOperationException>());
            }

            [Test]
            public void 登録したアセットと異なる型を指定する_InvalidOperationExceptionを返す()
            {
                var load = _assetLoader.LoadAsync<Texture2D>("home").AsTask();

                Assert.That(load.Exception?.InnerException, Is.TypeOf<InvalidOperationException>());
            }

            [Test]
            public void トークンがキャンセル済み_アセットを返さずキャンセルする()
            {
                var load = _assetLoader.LoadAsync<GameObject>("home", new CancellationToken(canceled: true)).AsTask();

                Assert.That(load.IsCanceled, Is.True);
            }
        }
    }
}
