using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using RuntimePage = UnityScreenNavigator.Page;

namespace UnityScreenNavigator.Tests.EditMode.Core.Page
{
    public abstract class PagePopContextTest
    {
        private readonly List<GameObject> _gameObjects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in _gameObjects)
                Object.DestroyImmediate(gameObject);

            _gameObjects.Clear();
        }

        public sealed class Create : PagePopContextTest
        {
            [Test]
            public void 唯一のページを取り除く_進入ページはない()
            {
                var orderedPageIds = new[] { "top" };
                var pages = CreatePages("top");

                var context = PagePopContext.Create(orderedPageIds, pages, popCount: 1);

                Assert.That(context.ExitPageIds, Is.EqualTo(new[] { "top" }));
                Assert.That(context.ExitPages, Is.EqualTo(new[] { pages["top"] }));
                Assert.That(context.EnterPage, Is.Null);
            }

            [Test]
            public void 複数のページから1つ取り除く_一番上が退出してその直下が進入する()
            {
                var orderedPageIds = new[] { "bottom", "middle", "top" };
                var pages = CreatePages("top", "middle", "bottom");

                var context = PagePopContext.Create(orderedPageIds, pages, popCount: 1);

                Assert.That(context.ExitPageIds, Is.EqualTo(new[] { "top" }));
                Assert.That(context.ExitPages, Is.EqualTo(new[] { pages["top"] }));
                Assert.That(context.EnterPage, Is.SameAs(pages["middle"]));
            }

            [Test]
            public void 複数のページを取り除いて履歴が残る_上から順に退出してその直下が進入する()
            {
                var orderedPageIds = new[] { "bottom", "lower", "upper", "top" };
                var pages = CreatePages("bottom", "lower", "upper", "top");

                var context = PagePopContext.Create(orderedPageIds, pages, popCount: 2);

                Assert.That(context.ExitPageIds, Is.EqualTo(new[] { "top", "upper" }));
                Assert.That(context.ExitPages, Is.EqualTo(new[] { pages["top"], pages["upper"] }));
                Assert.That(context.ExitPageId, Is.EqualTo("top"));
                Assert.That(context.ExitPage, Is.SameAs(pages["top"]));
                Assert.That(context.EnterPage, Is.SameAs(pages["lower"]));
            }

            [Test]
            public void 複数のページをすべて取り除く_進入ページはない()
            {
                var orderedPageIds = new[] { "bottom", "top" };
                var pages = CreatePages("bottom", "top");

                var context = PagePopContext.Create(orderedPageIds, pages, popCount: 2);

                Assert.That(context.ExitPageIds, Is.EqualTo(new[] { "top", "bottom" }));
                Assert.That(context.ExitPages, Is.EqualTo(new[] { pages["top"], pages["bottom"] }));
                Assert.That(context.EnterPage, Is.Null);
            }
        }

        public sealed class CalculatePopCount : PagePopContextTest
        {
            [Test]
            public void スタックが空_指定先が見つからない例外を投げる()
            {
                var exception = Assert.Throws<ArgumentException>(
                    () => PagePopContext.CalculatePopCount(Array.Empty<string>(), "missing"));

                Assert.That(exception.ParamName, Is.EqualTo("destinationPageId"));
                Assert.That(exception.Message, Does.StartWith("The page with id 'missing' is not found."));
            }

            [TestCase("missing", "The page with id 'missing' is not found.")]
            [TestCase(null, "The page with id '' is not found.")]
            public void 指定先がスタックにない_指定先が見つからない例外を投げる(
                string destinationPageId, string expectedMessage)
            {
                var orderedPageIds = new[] { "bottom", "top" };

                var exception = Assert.Throws<ArgumentException>(
                    () => PagePopContext.CalculatePopCount(orderedPageIds, destinationPageId));

                Assert.That(exception.ParamName, Is.EqualTo("destinationPageId"));
                Assert.That(exception.Message, Does.StartWith(expectedMessage));
            }

            [Test]
            public void 指定先がスタックの先頭_すでに先頭にあることを示す例外を投げる()
            {
                var orderedPageIds = new[] { "bottom", "top" };

                var exception = Assert.Throws<ArgumentException>(
                    () => PagePopContext.CalculatePopCount(orderedPageIds, "top"));

                Assert.That(exception.ParamName, Is.EqualTo("destinationPageId"));
                Assert.That(exception.Message, Does.StartWith("The page with id 'top' is already the top page."));
            }

            [TestCase("upper", 1)]
            [TestCase("lower", 2)]
            [TestCase("bottom", 3)]
            public void 指定先がスタックの先頭より下にある_指定先より上にあるページの数を返す(
                string destinationPageId, int expectedPopCount)
            {
                var orderedPageIds = new[] { "bottom", "lower", "upper", "top" };

                var popCount = PagePopContext.CalculatePopCount(orderedPageIds, destinationPageId);

                Assert.That(popCount, Is.EqualTo(expectedPopCount));
            }
        }

        private Dictionary<string, RuntimePage> CreatePages(params string[] pageIds)
        {
            var pages = new Dictionary<string, RuntimePage>();
            foreach (var pageId in pageIds)
            {
                var gameObject = new GameObject(pageId);
                _gameObjects.Add(gameObject);
                pages.Add(pageId, gameObject.AddComponent<RuntimePage>());
            }

            return pages;
        }
    }
}
