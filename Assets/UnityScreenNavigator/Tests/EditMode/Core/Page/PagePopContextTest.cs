using System;
using System.Collections.Generic;
using System.Linq;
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
            [TestCase(new[] { "top" }, new[] { "top" }, 1, new[] { "top" },
                null)]
            [TestCase(new[] { "bottom", "middle", "top" }, new[] { "top", "middle", "bottom" }, 1, new[] { "top" },
                "middle")]
            [TestCase(new[] { "bottom", "lower", "upper", "top" }, new[] { "bottom", "lower", "upper", "top" },
                2, new[] { "top", "upper" },
                "lower")]
            [TestCase(new[] { "bottom", "top" }, new[] { "bottom", "top" }, 2, new[] { "top", "bottom" },
                null)]
            public void ページを取り除く_履歴に沿って退出順と戻り先を決める(
                string[] orderedPageIds, string[] registeredPageIds, int popCount, string[] expectedExitIds,
                string expectedEnterId)
            {
                var pages = CreatePages(registeredPageIds);
                var expectedEnterPage = expectedEnterId == null ? null : pages[expectedEnterId];

                var context = PagePopContext.Create(orderedPageIds, pages, popCount);

                Assert.That(context.ExitPageIds, Is.EqualTo(expectedExitIds));
                Assert.That(context.ExitPages, Is.EqualTo(expectedExitIds.Select(id => pages[id])));
                Assert.That(context.ExitPageId, Is.EqualTo(expectedExitIds[0]));
                Assert.That(context.ExitPage, Is.SameAs(pages[expectedExitIds[0]]));
                Assert.That(context.EnterPage, Is.SameAs(expectedEnterPage));
            }
        }

        public sealed class CalculatePopCount : PagePopContextTest
        {
            [TestCase(new[] { "bottom", "top" }, "missing", "The page with id 'missing' is not found.")]
            [TestCase(new[] { "bottom", "top" }, null, "The page with id '' is not found.")]
            [TestCase(new string[] { }, "missing", "The page with id 'missing' is not found.",
                TestName = "スタックが空_指定先が見つからない例外を投げる")]
            public void 指定先がスタックにない_指定先が見つからない例外を投げる(
                string[] orderedPageIds, string destinationPageId, string expectedMessage)
            {
                var exception = Assert.Throws<ArgumentException>(
                    () => PagePopContext.CalculatePopCount(orderedPageIds, destinationPageId));

                Assert.That(exception.ParamName, Is.EqualTo("destinationPageId"));
                Assert.That(exception.Message, Does.StartWith(expectedMessage));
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
