using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using RuntimeModal = UnityScreenNavigator.Modal;

namespace UnityScreenNavigator.Tests.EditMode.Core.Modal
{
    public abstract class ModalPushContextTest
    {
        private readonly List<GameObject> _gameObjects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in _gameObjects)
                Object.DestroyImmediate(gameObject);

            _gameObjects.Clear();
        }

        public sealed class Create : ModalPushContextTest
        {
            [Test]
            public void スタックが空_進入位置を先頭にする()
            {
                var enterModal = CreateModal("enter");
                var orderedModalIds = new List<string>();
                var modals = new Dictionary<string, RuntimeModal>();

                var context = ModalPushContext.Create("enter", enterModal, orderedModalIds, modals);

                Assert.That(context.ModalId, Is.EqualTo("enter"));
                Assert.That(context.EnterModal, Is.SameAs(enterModal));
                Assert.That(context.ExitModal, Is.Null);
                Assert.That(context.EnterModalIndex, Is.Zero);
            }

            [TestCase(new[] { "current" }, new[] { "current" }, "current", 1)]
            [TestCase(new[] { "bottom", "top" }, new[] { "top", "bottom" }, "top", 2)]
            public void モーダルの履歴がある_一番上のモーダルを退出対象にする(
                string[] orderedModalIds, string[] registeredModalIds, string expectedExitId, int expectedEnterIndex)
            {
                var enterModal = CreateModal("enter");
                var modals = registeredModalIds.ToDictionary(id => id, id => CreateModal(id));

                var context = ModalPushContext.Create("enter", enterModal, new List<string>(orderedModalIds), modals);

                Assert.That(context.ModalId, Is.EqualTo("enter"));
                Assert.That(context.EnterModal, Is.SameAs(enterModal));
                Assert.That(context.ExitModal, Is.SameAs(modals[expectedExitId]));
                Assert.That(context.EnterModalIndex, Is.EqualTo(expectedEnterIndex));
            }
        }

        private RuntimeModal CreateModal(string name)
        {
            var gameObject = new GameObject(name);
            _gameObjects.Add(gameObject);
            return gameObject.AddComponent<RuntimeModal>();
        }
    }
}
