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

        public sealed class Instances : ContainerRegistryTest
        {
            [Test]
            public void 登録を追跡する読み取り専用の一覧を返す()
            {
                var container = CreatePageContainer("Page");
                var instances = _registry.Instances;

                _registry.AddInstance(container);

                Assert.That(_registry.Instances, Is.SameAs(instances));
                Assert.That(instances, Is.EqualTo(new[] { container }));
                Assert.Throws<NotSupportedException>(() => ((IList<PageContainer>)instances).Clear());

                _registry.RemoveInstance(container);

                Assert.That(instances, Is.Empty);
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
            public void 登録したコンテナ自身を指定する_名前で取得できなくなる()
            {
                const string containerName = "Main";
                var container = CreatePageContainer("Page");
                _registry.AddName(containerName, container);

                _registry.RemoveName(containerName, container);

                Assert.That(_registry.Find(containerName), Is.Null);
            }

            [Test]
            public void 登録したコンテナとは別のコンテナを指定する_名前の登録が残る()
            {
                const string containerName = "Main";
                var registeredContainer = CreatePageContainer("Registered");
                var otherContainer = CreatePageContainer("Other");
                _registry.AddName(containerName, registeredContainer);

                _registry.RemoveName(containerName, otherContainer);

                Assert.That(_registry.Find(containerName), Is.SameAs(registeredContainer));
            }

            [TestCase(null)]
            [TestCase("")]
            public void 名前がnullまたは空文字_名前の登録が残る(string containerName)
            {
                const string registeredName = "Main";
                var container = CreatePageContainer("Page");
                _registry.AddName(registeredName, container);
                _registry.AddName(string.Empty, container);

                Assert.DoesNotThrow(() => _registry.RemoveName(containerName, container));

                Assert.That(_registry.Find(registeredName), Is.SameAs(container));
                Assert.That(_registry.Find(string.Empty), Is.SameAs(container));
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

            [Test]
            public void コンテナの外にある通常のTransformを指定する_nullを返す()
            {
                var transform = CreateGameObjectWithTransform("Unattached");

                Assert.That(PageContainer.Of(transform), Is.Null);
                Assert.That(ModalContainer.Of(transform), Is.Null);
                Assert.That(SheetContainer.Of(transform), Is.Null);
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
