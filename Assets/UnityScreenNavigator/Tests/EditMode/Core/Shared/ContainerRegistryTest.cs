using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public abstract class ContainerRegistryTest
    {
        private readonly List<GameObject> _gameObjects = new();
        private ContainerRegistry<PageContainer> _registry;

        [SetUp]
        public void SetUp()
        {
            _registry = new ContainerRegistry<PageContainer>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in _gameObjects)
                if (gameObject != null)
                    Object.DestroyImmediate(gameObject);

            _gameObjects.Clear();
        }

        public sealed class Of : ContainerRegistryTest
        {
            [Test]
            public void 別のコンテナに移動した子をキャッシュを使わず検索する_新しいコンテナでキャッシュを上書きする()
            {
                var originalContainer = CreatePageContainer("Original");
                var newContainer = CreatePageContainer("New");
                var child = CreateRectTransform("Child", originalContainer.transform);
                Assert.That(_registry.Of(child, useCache: true), Is.SameAs(originalContainer));
                child.SetParent(newContainer.transform, false);

                Assert.That(_registry.Of(child, useCache: false), Is.SameAs(newContainer));

                child.SetParent(null, false);
                Assert.That(_registry.Of(child, useCache: true), Is.SameAs(newContainer));
            }

            [Test]
            public void コンテナの外に移動した子をキャッシュを使わず検索する_古いキャッシュを削除する()
            {
                var container = CreatePageContainer("Page");
                var child = CreateRectTransform("Child", container.transform);
                Assert.That(_registry.Of(child, useCache: true), Is.SameAs(container));
                child.SetParent(null, false);

                Assert.That(_registry.Of(child, useCache: true), Is.SameAs(container));

                Assert.That(_registry.Of(child, useCache: false), Is.Null);
                Assert.That(_registry.Of(child, useCache: true), Is.Null);
            }
        }

        public sealed class ContainerOf : ContainerRegistryTest
        {
            [Test]
            public void 通常のTransformを持つ子を指定する_親のコンテナを返す()
            {
                var parent = CreateRectTransform("Containers");
                var page = parent.gameObject.AddComponent<PageContainer>();
                var modal = parent.gameObject.AddComponent<ModalContainer>();
                var sheet = parent.gameObject.AddComponent<SheetContainer>();
                var child = CreateGameObjectWithTransform("Child");
                child.SetParent(parent, false);

                try
                {
                    Assert.That(PageContainer.Of(child), Is.SameAs(page));
                    Assert.That(ModalContainer.Of(child), Is.SameAs(modal));
                    Assert.That(SheetContainer.Of(child), Is.SameAs(sheet));
                }
                finally
                {
                    child.SetParent(null, false);
                    PageContainer.Of(child, useCache: false);
                    ModalContainer.Of(child, useCache: false);
                    SheetContainer.Of(child, useCache: false);
                }
            }
        }

        private Transform CreateGameObjectWithTransform(string name)
        {
            var gameObject = new GameObject(name);
            _gameObjects.Add(gameObject);
            return gameObject.transform;
        }

        private PageContainer CreatePageContainer(string name)
        {
            return CreateRectTransform(name).gameObject.AddComponent<PageContainer>();
        }

        private RectTransform CreateRectTransform(string name, Transform parent = null)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            _gameObjects.Add(gameObject);
            var rectTransform = (RectTransform)gameObject.transform;
            rectTransform.SetParent(parent, false);
            return rectTransform;
        }
    }
}
