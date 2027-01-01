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

        public sealed class Dispose : AssetHandleTest
        {
            [Test]
            public void 複数回呼ぶ_アセットを一度だけ解放する()
            {
                var releaseCount = 0;
                var assetHandle = new AssetHandle<GameObject>(_asset, () => releaseCount++);
                Assert.That(assetHandle.Asset, Is.SameAs(_asset));
                Assert.That(releaseCount, Is.Zero);

                assetHandle.Dispose();
                assetHandle.Dispose();

                Assert.That(releaseCount, Is.EqualTo(1));
            }
        }
    }
}
