using System;
using System.Collections.Generic;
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
            [Test]
            public void 唯一のモーダルを取り除く_進入モーダルはない()
            {
                var orderedModalIds = new List<string> { "top" };
                var modals = CreateModals("top");

                var context = ModalPopContext.Create(orderedModalIds, modals, popCount: 1);

                Assert.That(context.ExitModalIds, Is.EqualTo(new[] { "top" }));
                Assert.That(context.ExitModals, Is.EqualTo(new[] { modals["top"] }));
                Assert.That(context.ExitModalIndices, Is.EqualTo(new[] { 0 }));
                Assert.That(context.EnterModal, Is.Null);
            }

            [Test]
            public void 複数のモーダルから1つ取り除く_一番上が退出してその直下が進入する()
            {
                var orderedModalIds = new List<string> { "bottom", "middle", "top" };
                var modals = CreateModals("top", "middle", "bottom");

                var context = ModalPopContext.Create(orderedModalIds, modals, popCount: 1);

                Assert.That(context.ExitModalIds, Is.EqualTo(new[] { "top" }));
                Assert.That(context.ExitModals, Is.EqualTo(new[] { modals["top"] }));
                Assert.That(context.ExitModalIndices, Is.EqualTo(new[] { 2 }));
                Assert.That(context.EnterModal, Is.SameAs(modals["middle"]));
            }

            [Test]
            public void 複数のモーダルを取り除いて履歴が残る_上から順に退出してその直下が進入する()
            {
                var orderedModalIds = new List<string> { "bottom", "lower", "upper", "top" };
                var modals = CreateModals("bottom", "lower", "upper", "top");

                var context = ModalPopContext.Create(orderedModalIds, modals, popCount: 2);

                Assert.That(context.ExitModalIds, Is.EqualTo(new[] { "top", "upper" }));
                Assert.That(context.ExitModals, Is.EqualTo(new[] { modals["top"], modals["upper"] }));
                Assert.That(context.ExitModalIndices, Is.EqualTo(new[] { 3, 2 }));
                Assert.That(context.FirstExitModal, Is.SameAs(modals["top"]));
                Assert.That(context.EnterModal, Is.SameAs(modals["lower"]));
            }

            [Test]
            public void 複数のモーダルをすべて取り除く_進入モーダルはない()
            {
                var orderedModalIds = new List<string> { "bottom", "top" };
                var modals = CreateModals("bottom", "top");

                var context = ModalPopContext.Create(orderedModalIds, modals, popCount: 2);

                Assert.That(context.ExitModalIds, Is.EqualTo(new[] { "top", "bottom" }));
                Assert.That(context.ExitModals, Is.EqualTo(new[] { modals["top"], modals["bottom"] }));
                Assert.That(context.ExitModalIndices, Is.EqualTo(new[] { 1, 0 }));
                Assert.That(context.EnterModal, Is.Null);
            }
        }

        public sealed class CalculatePopCount : ModalPopContextTest
        {
            [Test]
            public void スタックが空_指定先が見つからない例外を投げる()
            {
                var exception = Assert.Throws<ArgumentException>(
                    () => ModalPopContext.CalculatePopCount(Array.Empty<string>(), "missing"));

                Assert.That(exception.ParamName, Is.EqualTo("destinationModalId"));
                Assert.That(exception.Message, Does.StartWith("The modal with id 'missing' is not found."));
            }

            [TestCase("missing", "The modal with id 'missing' is not found.")]
            [TestCase(null, "The modal with id '' is not found.")]
            public void 指定先がスタックにない_指定先が見つからない例外を投げる(
                string destinationModalId, string expectedMessage)
            {
                var orderedModalIds = new[] { "bottom", "top" };

                var exception = Assert.Throws<ArgumentException>(
                    () => ModalPopContext.CalculatePopCount(orderedModalIds, destinationModalId));

                Assert.That(exception.ParamName, Is.EqualTo("destinationModalId"));
                Assert.That(exception.Message, Does.StartWith(expectedMessage));
            }

            [Test]
            public void 指定先がスタックの先頭_すでに先頭にあることを示す例外を投げる()
            {
                var orderedModalIds = new[] { "bottom", "top" };

                var exception = Assert.Throws<ArgumentException>(
                    () => ModalPopContext.CalculatePopCount(orderedModalIds, "top"));

                Assert.That(exception.ParamName, Is.EqualTo("destinationModalId"));
                Assert.That(exception.Message, Does.StartWith("The modal with id 'top' is already the top modal."));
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
