using System;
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

        public sealed class Constructor : ContainerRegistryTest
        {
            [Test]
            public void コンテナの型が異なる_一覧と名前とTransformの登録を共有しない()
            {
                var rectTransform = CreateRectTransform("Containers");
                var page = rectTransform.gameObject.AddComponent<PageContainer>();
                var modal = rectTransform.gameObject.AddComponent<ModalContainer>();
                var modalRegistry = new ContainerRegistry<ModalContainer>();
                const string containerName = "Main";

                _registry.AddInstance(page);
                modalRegistry.AddInstance(modal);
                _registry.AddName(containerName, page);
                modalRegistry.AddName(containerName, modal);
                Assert.That(_registry.Of(rectTransform, useCache: true), Is.SameAs(page));
                Assert.That(modalRegistry.Of(rectTransform, useCache: true), Is.SameAs(modal));

                Assert.That(_registry.Instances, Is.EqualTo(new[] { page }));
                Assert.That(modalRegistry.Instances, Is.EqualTo(new[] { modal }));
                Assert.That(_registry.Find(containerName), Is.SameAs(page));
                Assert.That(modalRegistry.Find(containerName), Is.SameAs(modal));
                Assert.That(_registry.Of(rectTransform, useCache: true), Is.SameAs(page));
            }
        }

        public sealed class AddInstance : ContainerRegistryTest
        {
            [Test]
            public void コンテナを複数登録する_登録順に一覧に入る()
            {
                var first = CreatePageContainer("First");
                var second = CreatePageContainer("Second");

                _registry.AddInstance(first);
                _registry.AddInstance(second);

                Assert.That(_registry.Instances, Is.EqualTo(new[] { first, second }));
            }
        }

        public sealed class RemoveInstance : ContainerRegistryTest
        {
            [Test]
            public void 登録済みのコンテナを指定する_対象だけが一覧から外れる()
            {
                var removed = CreatePageContainer("Removed");
                var remaining = CreatePageContainer("Remaining");
                _registry.AddInstance(removed);
                _registry.AddInstance(remaining);

                _registry.RemoveInstance(removed);

                Assert.That(_registry.Instances, Is.EqualTo(new[] { remaining }));
            }
        }

        public sealed class AddName : ContainerRegistryTest
        {
            [Test]
            public void 登録済みの名前を指定する_ArgumentExceptionを投げる()
            {
                const string containerName = "Main";
                _registry.AddName(containerName, CreatePageContainer("Original"));
                var duplicate = CreatePageContainer("Duplicate");

                Assert.Throws<ArgumentException>(() => _registry.AddName(containerName, duplicate));
            }
        }

        public sealed class RemoveName : ContainerRegistryTest
        {
            [Test]
            public void 登録済みの名前を指定する_名前で取得できなくなる()
            {
                const string containerName = "Main";
                _registry.AddName(containerName, CreatePageContainer("Page"));

                _registry.RemoveName(containerName);

                Assert.That(_registry.Find(containerName), Is.Null);
            }
        }

        public sealed class RemoveFromTransformCache : ContainerRegistryTest
        {
            [Test]
            public void 複数のTransformが同じコンテナを参照する_対象を参照するキャッシュ項目だけをすべて削除する()
            {
                var removed = CreatePageContainer("Removed");
                var remaining = CreatePageContainer("Remaining");
                var removedTransform = (RectTransform)removed.transform;
                var removedChild = CreateRectTransform("Removed Child", removedTransform);
                var remainingChild = CreateRectTransform("Remaining Child", remaining.transform);
                Assert.That(_registry.Of(removedTransform, useCache: true), Is.SameAs(removed));
                Assert.That(_registry.Of(removedChild, useCache: true), Is.SameAs(removed));
                Assert.That(_registry.Of(remainingChild, useCache: true), Is.SameAs(remaining));
                removedChild.SetParent(null, false);
                remainingChild.SetParent(null, false);

                _registry.RemoveFromTransformCache(removed);

                Assert.That(_registry.Of(removedChild, useCache: true), Is.Null);
                Assert.That(_registry.Of(remainingChild, useCache: true), Is.SameAs(remaining));

                Object.DestroyImmediate(removed);
                Assert.That(_registry.Of(removedTransform, useCache: true), Is.Null);
            }
        }

        public sealed class Find : ContainerRegistryTest
        {
            [Test]
            public void 登録済みの名前を指定する_対応するコンテナを返す()
            {
                const string containerName = "Main";
                var container = CreatePageContainer("Page");
                _registry.AddName(containerName, container);

                Assert.That(_registry.Find(containerName), Is.SameAs(container));
            }

            [Test]
            public void 未登録の名前を指定する_nullを返す()
            {
                Assert.That(_registry.Find("Unknown"), Is.Null);
            }

            [Test]
            public void nullを名前に指定する_ArgumentNullExceptionを投げる()
            {
                Assert.Throws<ArgumentNullException>(() => _registry.Find(null));
            }
        }

        public sealed class Of : ContainerRegistryTest
        {
            [Test]
            public void キャッシュがなく自身にコンテナがある_自身のコンテナを返す()
            {
                var container = CreatePageContainer("Page");

                Assert.That(_registry.Of((RectTransform)container.transform, useCache: true), Is.SameAs(container));
            }

            [Test]
            public void キャッシュがなく親にコンテナがある_親のコンテナを返す()
            {
                var container = CreatePageContainer("Page");
                var child = CreateRectTransform("Child", container.transform);

                Assert.That(_registry.Of(child, useCache: true), Is.SameAs(container));
            }

            [Test]
            public void キャッシュを有効にしてコンテナの外へ移動した子を検索する_キャッシュ済みのコンテナを返す()
            {
                var container = CreatePageContainer("Page");
                var child = CreateRectTransform("Child", container.transform);
                Assert.That(_registry.Of(child, useCache: true), Is.SameAs(container));
                child.SetParent(null, false);

                Assert.That(_registry.Of(child, useCache: true), Is.SameAs(container));
            }

            [Test]
            public void キャッシュも所属するコンテナもない_nullを返す()
            {
                var rectTransform = CreateRectTransform("Unattached");

                Assert.That(_registry.Of(rectTransform, useCache: true), Is.Null);
            }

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

                Assert.That(_registry.Of(child, useCache: false), Is.Null);
                Assert.That(_registry.Of(child, useCache: true), Is.Null);
            }

            [Test]
            public void キャッシュ済みのコンテナが破棄される_破棄済みの参照を返す()
            {
                var container = CreatePageContainer("Page");
                var rectTransform = (RectTransform)container.transform;
                Assert.That(_registry.Of(rectTransform, useCache: true), Is.SameAs(container));
                Object.DestroyImmediate(container);

                var cachedContainer = _registry.Of(rectTransform, useCache: true);

                Assert.That(cachedContainer, Is.SameAs(container));
                Assert.That(cachedContainer == null, Is.True);
            }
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
