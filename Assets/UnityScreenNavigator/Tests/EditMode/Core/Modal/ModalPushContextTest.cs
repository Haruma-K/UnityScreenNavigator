using System.Collections.Generic;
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

            [Test]
            public void モーダルが1つある_そのモーダルを退出対象にする()
            {
                var enterModal = CreateModal("enter");
                var exitModal = CreateModal("current");
                var orderedModalIds = new List<string> { "current" };
                var modals = new Dictionary<string, RuntimeModal> { { "current", exitModal } };

                var context = ModalPushContext.Create("enter", enterModal, orderedModalIds, modals);

                Assert.That(context.ExitModal, Is.SameAs(exitModal));
                Assert.That(context.EnterModalIndex, Is.EqualTo(1));
            }

            [Test]
            public void モーダルが複数ある_一番上のモーダルを退出対象にする()
            {
                var enterModal = CreateModal("enter");
                var topModal = CreateModal("top");
                var orderedModalIds = new List<string> { "bottom", "top" };
                var modals = new Dictionary<string, RuntimeModal>
                {
                    { "top", topModal },
                    { "bottom", CreateModal("bottom") }
                };

                var context = ModalPushContext.Create("enter", enterModal, orderedModalIds, modals);

                Assert.That(context.ModalId, Is.EqualTo("enter"));
                Assert.That(context.EnterModal, Is.SameAs(enterModal));
                Assert.That(context.ExitModal, Is.SameAs(topModal));
                Assert.That(context.EnterModalIndex, Is.EqualTo(2));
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
