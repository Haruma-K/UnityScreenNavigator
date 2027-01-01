using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using RuntimeModal = UnityScreenNavigator.Modal;

namespace UnityScreenNavigator.Tests.EditMode.Core.Modal
{
    public abstract class ModalPopContextTest
    {
        private readonly List<GameObject> _gameObjects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in _gameObjects)
                Object.DestroyImmediate(gameObject);

            _gameObjects.Clear();
        }

        public sealed class Create : ModalPopContextTest
        {
            [TestCase(new[] { "top" }, new[] { "top" }, 1, new[] { "top" },
                new[] { 0 }, null)]
            [TestCase(new[] { "bottom", "middle", "top" }, new[] { "top", "middle", "bottom" }, 1, new[] { "top" },
                new[] { 2 }, "middle")]
            [TestCase(new[] { "bottom", "lower", "upper", "top" }, new[] { "bottom", "lower", "upper", "top" },
                2, new[] { "top", "upper" },
                new[] { 3, 2 }, "lower")]
            [TestCase(new[] { "bottom", "top" }, new[] { "bottom", "top" }, 2, new[] { "top", "bottom" },
                new[] { 1, 0 }, null)]
            public void モーダルを取り除く_履歴に沿って退出順と戻り先を決める(
                string[] orderedModalIds, string[] registeredModalIds, int popCount, string[] expectedExitIds,
                int[] expectedExitIndices, string expectedEnterId)
            {
                var modals = CreateModals(registeredModalIds);
                var expectedEnterModal = expectedEnterId == null ? null : modals[expectedEnterId];

                var context = ModalPopContext.Create(new List<string>(orderedModalIds), modals, popCount);

                Assert.That(context.ExitModalIds, Is.EqualTo(expectedExitIds));
                Assert.That(context.ExitModals, Is.EqualTo(expectedExitIds.Select(id => modals[id])));
                Assert.That(context.ExitModalIndices, Is.EqualTo(expectedExitIndices));
                Assert.That(context.FirstExitModal, Is.SameAs(modals[expectedExitIds[0]]));
                Assert.That(context.EnterModal, Is.SameAs(expectedEnterModal));
            }
        }

        public sealed class CalculatePopCount : ModalPopContextTest
        {
            [TestCase(new[] { "bottom", "top" }, "missing", "The modal with id 'missing' is not found.")]
            [TestCase(new[] { "bottom", "top" }, null, "The modal with id '' is not found.")]
            [TestCase(new string[] { }, "missing", "The modal with id 'missing' is not found.",
                TestName = "スタックが空_指定先が見つからない例外を投げる")]
            public void 指定先がスタックにない_指定先が見つからない例外を投げる(
                string[] orderedModalIds, string destinationModalId, string expectedMessage)
            {
                var exception = Assert.Throws<ArgumentException>(
                    () => ModalPopContext.CalculatePopCount(orderedModalIds, destinationModalId));

                Assert.That(exception.ParamName, Is.EqualTo("destinationModalId"));
                Assert.That(exception.Message, Does.StartWith(expectedMessage));
            }

            [TestCase("upper", 1)]
            [TestCase("lower", 2)]
            [TestCase("bottom", 3)]
            public void 指定先がスタックの先頭より下にある_指定先より上にあるモーダルの数を返す(
                string destinationModalId, int expectedPopCount)
            {
                var orderedModalIds = new[] { "bottom", "lower", "upper", "top" };

                var popCount = ModalPopContext.CalculatePopCount(orderedModalIds, destinationModalId);

                Assert.That(popCount, Is.EqualTo(expectedPopCount));
            }
        }

        private Dictionary<string, RuntimeModal> CreateModals(params string[] modalIds)
        {
            var modals = new Dictionary<string, RuntimeModal>();
            foreach (var modalId in modalIds)
            {
                var gameObject = new GameObject(modalId);
                _gameObjects.Add(gameObject);
                modals.Add(modalId, gameObject.AddComponent<RuntimeModal>());
            }

            return modals;
        }
    }
}
