using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityScreenNavigator.Runtime.Core.Modal;
using UnityScreenNavigator.Runtime.Core.Shared;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    public abstract partial class ModalContainerTest
    {
        public sealed class Backdrop : ModalContainerTest
        {
            private static readonly bool[] AnimationSettings = { false, true };
            private static readonly ModalBackdropStrategy[] ChangeOrderStrategies =
            {
                ModalBackdropStrategy.ChangeOrderBeforeAnimation,
                ModalBackdropStrategy.ChangeOrderAfterAnimation
            };

            [UnityTest]
            public IEnumerator 既定の設定で重ねる_各モーダルの直下に画面全体を覆う背景を置き退場した分だけ破棄する()
            {
                var container = CreateContainer();
                yield return PushModals(container, "home", "details");
                var backdrops = container.GetComponentsInChildren<ModalBackdrop>(true);

                Assert.That(backdrops, Has.Length.EqualTo(2));
                Assert.That(backdrops[0].transform.GetSiblingIndex(), Is.Zero);
                Assert.That(container.Modals["home"].transform.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(backdrops[1].transform.GetSiblingIndex(), Is.EqualTo(2));
                Assert.That(container.Modals["details"].transform.GetSiblingIndex(), Is.EqualTo(3));
                foreach (var backdrop in backdrops)
                {
                    Assert.That(backdrop.gameObject.activeInHierarchy, Is.True);
                    Assert.That(backdrop.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                    var rect = (RectTransform)backdrop.transform;
                    Assert.That(rect.parent, Is.SameAs(container.transform));
                    Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
                    Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
                    Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero));
                    Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero));
                }

                yield return TransitionWaiter.Wait(container.Pop(playAnimation: false));
                yield return TransitionWaiter.WaitUntil(() => backdrops[1] == null, "the top backdrop to be destroyed");

                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { backdrops[0] }));
                Assert.That(backdrops[0].gameObject.activeInHierarchy, Is.True);
                Assert.That(container.Modals["home"].transform.GetSiblingIndex(), Is.EqualTo(1));
            }

            [UnityTest]
            public IEnumerator OnlyFirstBackdropで重ねる_最後のモーダルが退場するまで最背面に背景を1枚だけ置く()
            {
                var container = CreateContainerWithStrategy(ModalBackdropStrategy.OnlyFirstBackdrop);
                yield return PushModals(container, "home");
                var backdrop = container.GetComponentInChildren<ModalBackdrop>();

                yield return PushModals(container, "details");

                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { backdrop }));
                Assert.That(backdrop.transform.GetSiblingIndex(), Is.Zero);
                Assert.That(container.Modals["home"].transform.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(container.Modals["details"].transform.GetSiblingIndex(), Is.EqualTo(2));

                yield return TransitionWaiter.Wait(container.Pop(playAnimation: false));
                yield return null;
                Assert.That(container.GetComponentInChildren<ModalBackdrop>(), Is.SameAs(backdrop));
                Assert.That(backdrop.transform.GetSiblingIndex(), Is.Zero);

                yield return TransitionWaiter.Wait(container.Pop(playAnimation: false));
                yield return TransitionWaiter.WaitUntil(() => backdrop == null, "the shared backdrop to be destroyed");
            }

            [UnityTest]
            public IEnumerator 描画順を変更して背景を共有する_指定したタイミングで最上位モーダルの直下に移す(
                [ValueSource(nameof(ChangeOrderStrategies))] ModalBackdropStrategy strategy)
            {
                var container = CreateContainerWithStrategy(strategy);
                yield return PushModals(container, "home");
                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                var detailsPrefab = RegisterModal("details");
                var animation = new ModalTransitionAnimationContainer.TransitionAnimation
                {
                    AnimationBehaviour = detailsPrefab.gameObject.AddComponent<RecordingBackdropOrderAnimation>()
                };
                detailsPrefab.AnimationContainer.EnterAnimations.Add(animation);
                detailsPrefab.AnimationContainer.ExitAnimations.Add(animation);
                var moveBeforeAnimation = strategy == ModalBackdropStrategy.ChangeOrderBeforeAnimation;

                yield return TransitionWaiter.Wait(container.Push("details", playAnimation: true,
                    modalId: "details", loadAsync: false));

                var details = container.Modals["details"];
                var order = details.GetComponent<RecordingBackdropOrderAnimation>();
                Assert.That(order.BackdropIndexAtSetup, Is.EqualTo(moveBeforeAnimation ? 1 : 0));
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { backdrop }));
                Assert.That(backdrop.transform.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(details.transform.GetSiblingIndex(), Is.EqualTo(2));

                yield return TransitionWaiter.Wait(container.Pop(playAnimation: true));

                Assert.That(order.BackdropIndexAtSetup, Is.EqualTo(moveBeforeAnimation ? 0 : 1));
                Assert.That(backdrop.transform.GetSiblingIndex(), Is.Zero);
                Assert.That(container.Modals["home"].transform.GetSiblingIndex(), Is.EqualTo(1));

                yield return TransitionWaiter.Wait(container.Pop(playAnimation: false));
                yield return TransitionWaiter.WaitUntil(() => backdrop == null, "the shared backdrop to be destroyed");
            }

            [UnityTest]
            public IEnumerator 共通設定の背景でCloseModalWhenClickedが無効_クリックしてもモーダルが残る()
            {
                var prefab = CreateBackdropPrefab();
                prefab.gameObject.AddComponent<Button>();
                var settings = UnityScreenNavigatorSettings.Instance;
                var prefabField = SerializedField<UnityScreenNavigatorSettings>("_modalBackdropPrefab");
                var previousPrefab = prefabField.GetValue(settings);
                ModalContainer container;
                try
                {
                    prefabField.SetValue(settings, prefab);
                    container = CreateContainer();
                }
                finally
                {
                    prefabField.SetValue(settings, previousPrefab);
                }

                yield return PushModals(container, "home");
                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                Assert.That(backdrop.GetComponent<CanvasGroup>().interactable, Is.False);
                var button = backdrop.GetComponent<Button>();
                Assert.That(button, Is.Not.Null);
                button.onClick.Invoke();

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
            }

            [UnityTest]
            public IEnumerator コンテナでクリック可能な背景を指定する_遷移中のクリックを無視し完了後は最上位だけ閉じる()
            {
                var prefab = CreateBackdropPrefab();
                SerializedField<ModalBackdrop>("_closeModalWhenClicked").SetValue(prefab, true);
                var container = CreateContainerWithBackdrop(prefab);
                yield return PushModals(container, "home");
                var homeBackdrop = container.GetComponentInChildren<ModalBackdrop>();
                Assert.That(homeBackdrop.GetComponent<CanvasGroup>().interactable, Is.True);
                RegisterModal("details");

                var push = container.Push("details", playAnimation: false, modalId: "details", loadAsync: true);
                homeBackdrop.GetComponent<Button>().onClick.Invoke();
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                _scene.AssetLoader.CompleteAsyncLoad("details");
                yield return TransitionWaiter.Wait(push);

                var detailsBackdrop = container.GetComponentsInChildren<ModalBackdrop>()[1];
                var details = container.Modals["details"];
                var exitAnimation = AddAnimation(details, details.AnimationContainer.ExitAnimations);
                detailsBackdrop.GetComponent<Button>().onClick.Invoke();

                yield return TransitionWaiter.WaitUntil(() => detailsBackdrop == null && details == null,
                    "the backdrop click to close the top modal");
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.GetComponentInChildren<ModalBackdrop>(), Is.SameAs(homeBackdrop));
                Assert.That(exitAnimation.LastTime, Is.EqualTo(exitAnimation.Duration));
            }

            [UnityTest]
            public IEnumerator 個別の入場アニメーションがない_設定のアニメーションをモーダルと背景にそれぞれ適用する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                var settings = UnityScreenNavigatorSettings.Instance;
                var modalField = SerializedField<UnityScreenNavigatorSettings>("_modalEnterAnimation");
                var backdropField = SerializedField<UnityScreenNavigatorSettings>("_modalBackdropEnterAnimation");
                var previousModalAnimation = modalField.GetValue(settings);
                var previousBackdropAnimation = backdropField.GetValue(settings);
                var modalAnimation = SimpleTransitionAnimationObject.CreateInstance(duration: 0.05f, afterAlpha: 0.75f);
                var backdropAnimation = SimpleTransitionAnimationObject.CreateInstance(duration: 0.05f, afterAlpha: 0.5f);
                try
                {
                    modalField.SetValue(settings, modalAnimation);
                    backdropField.SetValue(settings, backdropAnimation);
                    yield return TransitionWaiter.Wait(container.Push("home", playAnimation: true,
                        modalId: "home", loadAsync: false));
                }
                finally
                {
                    modalField.SetValue(settings, previousModalAnimation);
                    backdropField.SetValue(settings, previousBackdropAnimation);
                    Object.Destroy(modalAnimation);
                    Object.Destroy(backdropAnimation);
                }

                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                Assert.That(container.Modals["home"].GetComponent<CanvasGroup>().alpha, Is.EqualTo(0.75f));
                Assert.That(backdrop.GetComponent<CanvasGroup>().alpha, Is.EqualTo(0.5f));
            }

            [UnityTest]
            public IEnumerator モーダルと背景に入場アニメーションを指定する_両方を並行して再生する()
            {
                var prefab = CreateBackdropPrefab();
                // Keep the recorder outside the prefab so the clone uses the subscribed instance.
                var backdropAnimation = _scene.Canvas.gameObject.AddComponent<RecordingTransitionAnimation>();
                prefab.AnimationContainer.EnterAnimation.AnimationBehaviour = backdropAnimation;
                var container = CreateContainerWithBackdrop(prefab);
                RegisterModal("home");
                var animationLog = new List<string>();
                RecordPlayback(backdropAnimation, "backdrop", animationLog);

                var transition = container.Push("home", playAnimation: true, loadAsync: false, onLoad: loaded =>
                {
                    var modalAnimation = AddAnimation(loaded.modal, loaded.modal.AnimationContainer.EnterAnimations);
                    RecordPlayback(modalAnimation, "home", animationLog);
                });
                yield return TransitionWaiter.Wait(transition);

                Assert.That(animationLog.Take(2), Is.EquivalentTo(new[] { "home.Setup", "backdrop.Setup" }));
                Assert.That(animationLog.Skip(2), Is.EquivalentTo(new[] { "home.Completed", "backdrop.Completed" }));
            }

            [UnityTest]
            public IEnumerator 背景に入退場アニメーションを指定する_再生設定に従って背景を表示してから退場させる(
                [ValueSource(nameof(AnimationSettings))] bool playAnimation)
            {
                var prefab = CreateBackdropPrefab();
                prefab.AnimationContainer.EnterAnimation.AnimationBehaviour =
                    prefab.gameObject.AddComponent<RecordingTransitionAnimation>();
                prefab.AnimationContainer.ExitAnimation.AnimationBehaviour =
                    prefab.gameObject.AddComponent<RecordingTransitionAnimation>();
                var container = CreateContainerWithBackdrop(prefab);
                var modal = RegisterModal("home");
                var instant = modal.gameObject.AddComponent<SimpleTransitionAnimationBehaviour>();
                instant.SetParams(duration: 0f);
                var animation = new ModalTransitionAnimationContainer.TransitionAnimation { AnimationBehaviour = instant };
                modal.AnimationContainer.EnterAnimations.Add(animation);
                modal.AnimationContainer.ExitAnimations.Add(animation);

                yield return TransitionWaiter.Wait(container.Push("home", playAnimation, loadAsync: false));

                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                var enter = (RecordingTransitionAnimation)backdrop.AnimationContainer.EnterAnimation.AnimationBehaviour;
                var exit = (RecordingTransitionAnimation)backdrop.AnimationContainer.ExitAnimation.AnimationBehaviour;
                Assert.That(enter.SetupCalled, Is.EqualTo(playAnimation));
                Assert.That(enter.LastTime, Is.EqualTo(playAnimation ? enter.Duration : 0f));
                Assert.That(exit.SetupCalled, Is.False);

                yield return TransitionWaiter.Wait(container.Pop(playAnimation));

                Assert.That(exit.SetupCalled, Is.EqualTo(playAnimation));
                Assert.That(exit.LastTime, Is.EqualTo(playAnimation ? exit.Duration : 0f));
                yield return TransitionWaiter.WaitUntil(() => backdrop == null, "the exited backdrop to be destroyed");
            }

            private ModalContainer CreateContainerWithStrategy(ModalBackdropStrategy strategy)
            {
                return CreateContainer(configureBeforeAwake: container =>
                    SerializedField<ModalContainer>("_backdropStrategy").SetValue(container, strategy));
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
        }
    }
}
