using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using RuntimePage = UnityScreenNavigator.Page;

namespace UnityScreenNavigator.Tests.EditMode.Core.Page
{
    public abstract class PagePushContextTest
    {
        private readonly List<GameObject> _gameObjects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in _gameObjects)
                Object.DestroyImmediate(gameObject);

            _gameObjects.Clear();
        }

        public sealed class Create : PagePushContextTest
        {
            [Test]
            public void スタックが空_進入ページだけを設定する()
            {
                var enterPage = CreatePage("enter");
                var orderedPageIds = new List<string>();
                var pages = new Dictionary<string, RuntimePage>();

                var context = PagePushContext.Create("enter", enterPage, orderedPageIds, pages, isExitPageStacked: false);

                Assert.That(context.EnterPageId, Is.EqualTo("enter"));
                Assert.That(context.EnterPage, Is.SameAs(enterPage));
                Assert.That(context.ExitPageId, Is.Null);
                Assert.That(context.ExitPage, Is.Null);
                Assert.That(context.ShouldRemoveExitPage, Is.False);
            }

            [TestCase(new[] { "current" }, new[] { "current" }, "current", true, false)]
            [TestCase(new[] { "bottom", "top" }, new[] { "top", "bottom" }, "top", true, false)]
            [TestCase(new[] { "bottom", "top" }, new[] { "top", "bottom" }, "top", false, true)]
            public void ページの履歴がある_一番上のページを退出対象にする(
                string[] orderedPageIds, string[] registeredPageIds, string expectedExitId,
                bool isExitPageStacked, bool expectedShouldRemoveExitPage)
            {
                var enterPage = CreatePage("enter");
                var pages = registeredPageIds.ToDictionary(id => id, id => CreatePage(id));

                var context = PagePushContext.Create("enter", enterPage, new List<string>(orderedPageIds), pages,
                    isExitPageStacked);

                Assert.That(context.EnterPageId, Is.EqualTo("enter"));
                Assert.That(context.EnterPage, Is.SameAs(enterPage));
                Assert.That(context.ExitPageId, Is.EqualTo(expectedExitId));
                Assert.That(context.ExitPage, Is.SameAs(pages[expectedExitId]));
                Assert.That(context.IsExitPageStacked, Is.EqualTo(isExitPageStacked));
                Assert.That(context.ShouldRemoveExitPage, Is.EqualTo(expectedShouldRemoveExitPage));
            }
        }

        private RuntimePage CreatePage(string name)
        {
            var gameObject = new GameObject(name);
            _gameObjects.Add(gameObject);
            return gameObject.AddComponent<RuntimePage>();
        }
    }
}
