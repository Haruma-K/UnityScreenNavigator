using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using PageComponent = UnityScreenNavigator.Page;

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
                var pages = new Dictionary<string, PageComponent>();

                var context = PagePushContext.Create("enter", enterPage, orderedPageIds, pages, isExitPageStacked: false);

                Assert.That(context.EnterPageId, Is.EqualTo("enter"));
                Assert.That(context.EnterPage, Is.SameAs(enterPage));
                Assert.That(context.ExitPageId, Is.Null);
                Assert.That(context.ExitPage, Is.Null);
                Assert.That(context.ShouldRemoveExitPage, Is.False);
            }

            [Test]
            public void ページが1つありスタックに残す設定_退出ページを保持する()
            {
                var enterPage = CreatePage("enter");
                var exitPage = CreatePage("current");
                var orderedPageIds = new List<string> { "current" };
                var pages = new Dictionary<string, PageComponent> { { "current", exitPage } };

                var context = PagePushContext.Create("enter", enterPage, orderedPageIds, pages, isExitPageStacked: true);

                Assert.That(context.ExitPageId, Is.EqualTo("current"));
                Assert.That(context.ExitPage, Is.SameAs(exitPage));
                Assert.That(context.IsExitPageStacked, Is.True);
                Assert.That(context.ShouldRemoveExitPage, Is.False);
            }

            [TestCase(true, false)]
            [TestCase(false, true)]
            public void ページが複数ある_一番上のページを退出対象にする(
                bool isExitPageStacked, bool expectedShouldRemoveExitPage)
            {
                var enterPage = CreatePage("enter");
                var topPage = CreatePage("top");
                var orderedPageIds = new List<string> { "bottom", "top" };
                var pages = new Dictionary<string, PageComponent>
                {
                    { "top", topPage },
                    { "bottom", CreatePage("bottom") }
                };

                var context = PagePushContext.Create("enter", enterPage, orderedPageIds, pages, isExitPageStacked);

                Assert.That(context.EnterPageId, Is.EqualTo("enter"));
                Assert.That(context.EnterPage, Is.SameAs(enterPage));
                Assert.That(context.ExitPageId, Is.EqualTo("top"));
                Assert.That(context.ExitPage, Is.SameAs(topPage));
                Assert.That(context.IsExitPageStacked, Is.EqualTo(isExitPageStacked));
                Assert.That(context.ShouldRemoveExitPage, Is.EqualTo(expectedShouldRemoveExitPage));
            }
        }

        private PageComponent CreatePage(string name)
        {
            var gameObject = new GameObject(name);
            _gameObjects.Add(gameObject);
            return gameObject.AddComponent<PageComponent>();
        }
    }
}
