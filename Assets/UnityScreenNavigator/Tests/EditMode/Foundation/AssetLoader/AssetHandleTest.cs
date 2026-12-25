using System;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.EditMode.Foundation.AssetLoader
{
    public abstract class AssetHandleTest
    {
        private GameObject _asset;

        [SetUp]
        public void SetUp()
        {
            _asset = new GameObject("asset");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_asset);
        }

        public sealed class Constructor : AssetHandleTest
        {
            [Test]
            public void アセットを指定する_同じアセットを取得できる()
            {
                var assetHandle = new AssetHandle<GameObject>(_asset);

                Assert.That(assetHandle.Asset, Is.SameAs(_asset));
            }

            [Test]
            public void アセットがnull_ArgumentNullExceptionを投げる()
            {
                Assert.That(() => new AssetHandle<GameObject>(null), Throws.ArgumentNullException);
            }

            [Test]
            public void アセットが破棄済み_ArgumentNullExceptionを投げる()
            {
                Object.DestroyImmediate(_asset);

                Assert.That(() => new AssetHandle<GameObject>(_asset), Throws.ArgumentNullException);
            }
        }

        public sealed class Dispose : AssetHandleTest
        {
            [Test]
            public void 複数回呼ぶ_アセットを一度だけ解放する()
            {
                var releaseCount = 0;
                var assetHandle = new AssetHandle<GameObject>(_asset, () => releaseCount++);
                Assert.That(releaseCount, Is.Zero);

                assetHandle.Dispose();
                assetHandle.Dispose();

                Assert.That(releaseCount, Is.EqualTo(1));
            }

            [Test]
            public void 解放処理が例外を投げる_例外を返し再び呼んでも解放処理を繰り返さない()
            {
                var releaseCount = 0;
                var assetHandle = new AssetHandle<GameObject>(_asset, () =>
                {
                    releaseCount++;
                    throw new InvalidOperationException("Release failed.");
                });

                Assert.That(() => assetHandle.Dispose(), Throws.InvalidOperationException);
                assetHandle.Dispose();

                Assert.That(releaseCount, Is.EqualTo(1));
            }
        }
    }
}
