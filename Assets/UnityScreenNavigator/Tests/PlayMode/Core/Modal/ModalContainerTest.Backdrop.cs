using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;
using Object = UnityEngine.Object;
using RuntimeModal = UnityScreenNavigator.Modal;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    public abstract partial class ModalContainerTest
    {
        public sealed class Backdrop : ModalContainerTest
        {
            [Test]
            public async Task 非アクティブな背景プレハブを指定する_最初のモーダルと背景を表示する()
            {
                var prefab = CreateBackdropPrefab();
                prefab.gameObject.SetActive(false);
                var container = CreateContainerWithBackdrop(prefab);

                await PushModalsAsync(container, "home");

                Assert.That(container.Modals["home"].gameObject.activeInHierarchy, Is.True);
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(), Has.Length.EqualTo(1));
            }

            [Test]
            public async Task GeneratePerModalで退場済みモーダルのCleanupが未完了_重ねた各モーダルの直下に背景を置き退場した分だけ破棄する()
            {
                var container = CreateContainerWithStrategy(ModalBackdropStrategy.GeneratePerModal);
                var (exitedModal, cleanup) = await PopModalWithPendingCleanupAsync(container);

                await PushModalsAsync(container, "home", "details", "top");
                await WaitForBackdropCountAsync(container, 3);
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[]
                {
                    "backdrop", "home", "backdrop", "details", "backdrop", "top"
                }));

                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
                await WaitForBackdropCountAsync(container, 2);
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home", "backdrop", "details" }));
                Assert.That(exitedModal != null, Is.True);

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => exitedModal == null, "the exited modal to be destroyed");
                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
                await WaitForBackdropCountAsync(container, 1);
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home" }));
            }

            [Test]
            public async Task 背景の入場アニメーションが失敗する_背景に最終状態を適用して例外を返す()
            {
                const string failureMessage = "SetTime failed.";
                var container = CreateContainerWithBackdrop(CreateBackdropPrefabWithFailingEnterAnimation());
                RegisterModal("home");

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failureMessage}");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.PushAsync("home",
                    playAnimation: true, modalId: "home"));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo(failureMessage));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                Assert.That(backdrop.gameObject.activeInHierarchy, Is.True);
                Assert.That(backdrop.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                var backdropRect = (RectTransform)backdrop.transform;
                Assert.That(backdropRect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(backdropRect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(backdropRect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(backdropRect.offsetMax, Is.EqualTo(Vector2.zero));
                Assert.That(backdropRect.localScale, Is.EqualTo(Vector3.one));

                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
                Assert.That(container.OrderedModalIds, Is.Empty);
            }

            private async Task<(RuntimeModal exitedModal, TaskCompletionSource<bool> cleanup)>
                PopModalWithPendingCleanupAsync(ModalContainer container)
            {
                await PushModalsAsync(container, "exited");
                var exitedModal = container.Modals["exited"];
                var cleanup = new TaskCompletionSource<bool>();
                exitedModal.AddLifecycleEvent(onCleanup: async () => await cleanup.Task);
                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
                return (exitedModal, cleanup);
            }

            // Exited backdrops are destroyed at the end of the frame, so wait for the count to settle.
            private static Task WaitForBackdropCountAsync(ModalContainer container, int count)
            {
                return TransitionWaiter.WaitUntilAsync(
                    () => container.GetComponentsInChildren<ModalBackdrop>(true).Length == count,
                    $"the number of backdrops to be {count}");
            }

            // Exited modals waiting for cleanup are inactive, so only the displayed children are listed in drawing order.
            private static string[] ActiveChildNames(ModalContainer container)
            {
                return container.transform.Cast<Transform>()
                    .Where(child => child.gameObject.activeSelf)
                    .Select(child => child.TryGetComponent<ModalBackdrop>(out _)
                        ? "backdrop"
                        : child.GetComponent<RuntimeModal>().Identifier)
                    .ToArray();
            }

            private ModalContainer CreateContainerWithStrategy(ModalBackdropStrategy strategy, ModalBackdrop prefab = null)
            {
                return CreateContainer(configureBeforeAwake: container =>
                {
                    SerializedField<ModalContainer>("_backdropStrategy").SetValue(container, strategy);
                    SerializedField<ModalContainer>("_overrideBackdropPrefab").SetValue(container, prefab);
                });
            }

            private ModalContainer CreateContainerWithBackdrop(ModalBackdrop prefab)
            {
                return CreateContainer(configureBeforeAwake: container =>
                    SerializedField<ModalContainer>("_overrideBackdropPrefab").SetValue(container, prefab));
            }

            private ModalBackdrop CreateBackdropPrefab()
            {
                return Object.Instantiate(Resources.Load<ModalBackdrop>("DefaultModalBackdrop"), _scene.Canvas.transform);
            }

            private ModalBackdrop CreateBackdropPrefabWithFailingEnterAnimation()
            {
                var prefab = CreateBackdropPrefab();
                var enterAnimation = prefab.gameObject.AddComponent<FailingTransitionAnimation>();
                prefab.AnimationContainer.EnterAnimation.AnimationBehaviour = enterAnimation;
                return prefab;
            }
        }
    }
}
