using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;
using Object = UnityEngine.Object;
using RuntimeModal = UnityScreenNavigator.Modal;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    public abstract partial class ModalContainerTest
    {
        public sealed class Backdrop : ModalContainerTest
        {
            private static readonly bool[] AnimationSettings = { false, true };
            private static readonly int[] SingleAndMultiplePopCounts = { 1, 2 };
            private static readonly ModalBackdropStrategy[] AllStrategies =
            {
                ModalBackdropStrategy.GeneratePerModal,
                ModalBackdropStrategy.OnlyFirstBackdrop,
                ModalBackdropStrategy.ChangeOrderBeforeAnimation,
                ModalBackdropStrategy.ChangeOrderAfterAnimation
            };
            private static readonly ModalBackdropStrategy[] ChangeOrderStrategies =
            {
                ModalBackdropStrategy.ChangeOrderBeforeAnimation,
                ModalBackdropStrategy.ChangeOrderAfterAnimation
            };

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
            public async Task モーダルを重ねて戻る_背面にある間は選択中のボタンへの決定入力を遮断する(
                [ValueSource(nameof(AllStrategies))] ModalBackdropStrategy strategy)
            {
                var container = CreateContainerWithStrategy(strategy);
                await PushModalsAsync(container, "home");
                var button = container.Modals["home"].gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
                var clicks = 0;
                button.onClick.AddListener(() => clicks++);
                var eventSystem = EventSystem.current != null
                    ? EventSystem.current
                    : _scene.Canvas.gameObject.AddComponent<EventSystem>();
                var previousSelection = eventSystem.currentSelectedGameObject;
                var eventData = new BaseEventData(eventSystem);
                try
                {
                    eventSystem.SetSelectedGameObject(button.gameObject);
                    ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, eventData, ExecuteEvents.submitHandler);
                    Assert.That(clicks, Is.EqualTo(1));

                    await PushModalsAsync(container, "details");

                    ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, eventData, ExecuteEvents.submitHandler);
                    Assert.That(clicks, Is.EqualTo(1));

                    await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));

                    eventSystem.SetSelectedGameObject(button.gameObject);
                    ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, eventData, ExecuteEvents.submitHandler);
                    Assert.That(clicks, Is.EqualTo(2));
                }
                finally
                {
                    eventSystem.SetSelectedGameObject(previousSelection);
                }
            }

            [Test]
            public async Task 既定の設定で重ねる_各モーダルの直下に画面全体を覆う背景を置き退場した分だけ破棄する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "details");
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

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => backdrops[1] == null, "the top backdrop to be destroyed");

                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { backdrops[0] }));
                Assert.That(backdrops[0].gameObject.activeInHierarchy, Is.True);
                Assert.That(container.Modals["home"].transform.GetSiblingIndex(), Is.EqualTo(1));
            }

            [Test]
            public async Task OnlyFirstBackdropで重ねる_最後のモーダルが退場するまで最背面に背景を1枚だけ置く()
            {
                var container = CreateContainerWithStrategy(ModalBackdropStrategy.OnlyFirstBackdrop);
                await PushModalsAsync(container, "home");
                var backdrop = container.GetComponentInChildren<ModalBackdrop>();

                await PushModalsAsync(container, "details");

                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { backdrop }));
                Assert.That(backdrop.transform.GetSiblingIndex(), Is.Zero);
                Assert.That(container.Modals["home"].transform.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(container.Modals["details"].transform.GetSiblingIndex(), Is.EqualTo(2));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await Awaitable.NextFrameAsync();
                Assert.That(container.GetComponentInChildren<ModalBackdrop>(), Is.SameAs(backdrop));
                Assert.That(backdrop.transform.GetSiblingIndex(), Is.Zero);

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => backdrop == null, "the shared backdrop to be destroyed");
            }

            [Test]
            public async Task 描画順を変更して背景を共有する_指定したタイミングで最上位モーダルの直下に移す(
                [ValueSource(nameof(ChangeOrderStrategies))] ModalBackdropStrategy strategy)
            {
                var container = CreateContainerWithStrategy(strategy);
                await PushModalsAsync(container, "home");
                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                var detailsPrefab = RegisterModal("details");
                var animation = new ModalTransitionAnimationContainer.TransitionAnimation
                {
                    AnimationBehaviour = detailsPrefab.gameObject.AddComponent<RecordingBackdropOrderAnimation>()
                };
                detailsPrefab.AnimationContainer.EnterAnimations.Add(animation);
                detailsPrefab.AnimationContainer.ExitAnimations.Add(animation);
                var moveBeforeAnimation = strategy == ModalBackdropStrategy.ChangeOrderBeforeAnimation;

                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: true,
                    modalId: "details"));

                var details = container.Modals["details"];
                var order = details.GetComponent<RecordingBackdropOrderAnimation>();
                Assert.That(order.BackdropIndexAtSetup, Is.EqualTo(moveBeforeAnimation ? 1 : 0));
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { backdrop }));
                Assert.That(backdrop.transform.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(details.transform.GetSiblingIndex(), Is.EqualTo(2));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: true));

                Assert.That(order.BackdropIndexAtSetup, Is.EqualTo(moveBeforeAnimation ? 0 : 1));
                Assert.That(backdrop.transform.GetSiblingIndex(), Is.Zero);
                Assert.That(container.Modals["home"].transform.GetSiblingIndex(), Is.EqualTo(1));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => backdrop == null, "the shared backdrop to be destroyed");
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

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await WaitForBackdropCountAsync(container, 2);
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home", "backdrop", "details" }));
                Assert.That(exitedModal != null, Is.True);

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => exitedModal == null, "the exited modal to be destroyed");
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await WaitForBackdropCountAsync(container, 1);
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home" }));
            }

            [Test]
            public async Task OnlyFirstBackdropで退場済みモーダルのCleanupが未完了_重ねたモーダルの最背面に背景を置き最後の退場で破棄する()
            {
                var container = CreateContainerWithStrategy(ModalBackdropStrategy.OnlyFirstBackdrop);
                var (exitedModal, cleanup) = await PopModalWithPendingCleanupAsync(container);

                await PushModalsAsync(container, "home", "details");
                await WaitForBackdropCountAsync(container, 1);
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home", "details" }));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home" }));
                Assert.That(exitedModal != null, Is.True);

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => exitedModal == null, "the exited modal to be destroyed");
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await WaitForBackdropCountAsync(container, 0);
            }

            [Test]
            public async Task 描画順を変更する設定で退場済みモーダルのCleanupが未完了_最上位モーダルの直下に背景を移し最後の退場で破棄する(
                [ValueSource(nameof(ChangeOrderStrategies))] ModalBackdropStrategy strategy)
            {
                var container = CreateContainerWithStrategy(strategy);
                var (exitedModal, cleanup) = await PopModalWithPendingCleanupAsync(container);

                await PushModalsAsync(container, "home", "details");
                await WaitForBackdropCountAsync(container, 1);
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "home", "backdrop", "details" }));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home" }));
                Assert.That(exitedModal != null, Is.True);

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => exitedModal == null, "the exited modal to be destroyed");
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await WaitForBackdropCountAsync(container, 0);
            }

            [Test]
            public async Task OnlyFirstBackdropで背景より背面に別の子がある_最後のモーダルの退場で背景だけを破棄する()
            {
                var container = CreateContainerWithStrategy(ModalBackdropStrategy.OnlyFirstBackdrop);
                await PushModalsAsync(container, "home");
                var otherChild = new GameObject("Other Child", typeof(RectTransform));
                otherChild.transform.SetParent(container.transform, false);
                otherChild.transform.SetAsFirstSibling();

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));

                await WaitForBackdropCountAsync(container, 0);
                Assert.That(otherChild != null, Is.True);
            }

            [Test]
            public async Task 描画順を変更する設定で全モーダルをまとめて戻る_共有の背景を破棄して遷移を完了する(
                [ValueSource(nameof(ChangeOrderStrategies))] ModalBackdropStrategy strategy)
            {
                var container = CreateContainerWithStrategy(strategy);
                await PushModalsAsync(container, "home", "details");

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, popCount: 2));

                await WaitForBackdropCountAsync(container, 0);
                Assert.That(container.OrderedModalIds, Is.Empty);
            }

            [Test]
            public async Task 共通設定の背景でCloseModalWhenClickedが無効_クリックしてもモーダルが残る()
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

                await PushModalsAsync(container, "home");
                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                Assert.That(backdrop.GetComponent<CanvasGroup>().interactable, Is.False);
                var button = backdrop.GetComponent<Button>();
                Assert.That(button, Is.Not.Null);
                button.onClick.Invoke();

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
            }

            [Test]
            public async Task コンテナでクリック可能な背景を指定する_遷移中のクリックを無視し完了後は最上位だけ閉じる()
            {
                var prefab = CreateBackdropPrefab();
                SerializedField<ModalBackdrop>("_closeModalWhenClicked").SetValue(prefab, true);
                var container = CreateContainerWithBackdrop(prefab);
                await PushModalsAsync(container, "home");
                var homeBackdrop = container.GetComponentInChildren<ModalBackdrop>();
                Assert.That(homeBackdrop.GetComponent<CanvasGroup>().interactable, Is.True);
                RegisterModal("details");

                _scene.AssetLoader.CompletesImmediately = false;
                var push = container.Push("details", playAnimation: false, modalId: "details");
                homeBackdrop.GetComponent<Button>().onClick.Invoke();
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                _scene.AssetLoader.CompleteLoad("details");
                await TransitionWaiter.WaitAsync(push);

                var detailsBackdrop = container.GetComponentsInChildren<ModalBackdrop>()[1];
                var details = container.Modals["details"];
                var exitAnimation = AddAnimation(details, details.AnimationContainer.ExitAnimations);
                detailsBackdrop.GetComponent<Button>().onClick.Invoke();

                await TransitionWaiter.WaitUntilAsync(() => detailsBackdrop == null && details == null,
                    "the backdrop click to close the top modal");
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.GetComponentInChildren<ModalBackdrop>(), Is.SameAs(homeBackdrop));
                Assert.That(exitAnimation.LastTime, Is.EqualTo(exitAnimation.Duration));
            }

            [Test]
            public async Task 個別の入場アニメーションがない_設定のアニメーションをモーダルと背景にそれぞれ適用する()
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
                    await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: true,
                        modalId: "home"));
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

            [Test]
            public async Task モーダルと背景に入場アニメーションを指定する_両方を並行して再生する()
            {
                var prefab = CreateBackdropPrefab();
                // Keep the recorder outside the prefab so the clone uses the subscribed instance.
                var backdropAnimation = _scene.Canvas.gameObject.AddComponent<RecordingTransitionAnimation>();
                prefab.AnimationContainer.EnterAnimation.AnimationBehaviour = backdropAnimation;
                var container = CreateContainerWithBackdrop(prefab);
                RegisterModal("home");
                var animationLog = new List<string>();
                RecordPlayback(backdropAnimation, "backdrop", animationLog);

                var transition = container.Push("home", playAnimation: true, onLoad: loaded =>
                {
                    var modalAnimation = AddAnimation(loaded.modal, loaded.modal.AnimationContainer.EnterAnimations);
                    RecordPlayback(modalAnimation, "home", animationLog);
                });
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(animationLog.Take(2), Is.EquivalentTo(new[] { "home.Setup", "backdrop.Setup" }));
                Assert.That(animationLog.Skip(2), Is.EquivalentTo(new[] { "home.Completed", "backdrop.Completed" }));
            }

            [Test]
            public async Task 背景に入退場アニメーションを指定する_再生設定に従って背景を表示してから退場させる(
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

                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation));

                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                var enter = (RecordingTransitionAnimation)backdrop.AnimationContainer.EnterAnimation.AnimationBehaviour;
                var exit = (RecordingTransitionAnimation)backdrop.AnimationContainer.ExitAnimation.AnimationBehaviour;
                Assert.That(enter.SetupCalled, Is.EqualTo(playAnimation));
                Assert.That(enter.LastTime, Is.EqualTo(playAnimation ? enter.Duration : 0f));
                Assert.That(exit.SetupCalled, Is.False);

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation));

                Assert.That(exit.SetupCalled, Is.EqualTo(playAnimation));
                Assert.That(exit.LastTime, Is.EqualTo(playAnimation ? exit.Duration : 0f));
                await TransitionWaiter.WaitUntilAsync(() => backdrop == null, "the exited backdrop to be destroyed");
            }

            [Test]
            public async Task 背景の入場アニメーションが失敗する_背景に最終状態を適用して例外を返す(
                [ValueSource(typeof(FailingTransitionAnimation), nameof(FailingTransitionAnimation.FailurePoints))]
                TransitionAnimationFailurePoint failurePoint)
            {
                var container = CreateContainerWithBackdrop(CreateBackdropPrefabWithFailingEnterAnimation(failurePoint));
                RegisterModal("home");

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failurePoint} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: true, modalId: "home"));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failurePoint} failed."));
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

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedModalIds, Is.Empty);
            }

            [Test]
            public async Task 背景の退場アニメーションが失敗する_背景を非表示にして例外を返す(
                [ValueSource(typeof(FailingTransitionAnimation), nameof(FailingTransitionAnimation.FailurePoints))]
                TransitionAnimationFailurePoint failurePoint)
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                AddFailingExitAnimation(backdrop, failurePoint);
                // The exited backdrop is destroyed at the end of the frame, so record its state before that.
                var exitedBackdropStates = new List<(float alpha, bool activeSelf)>();
                container.Modals["home"].AddLifecycleEvent(onDidPopExit: () => exitedBackdropStates.Add(
                    (backdrop.GetComponent<CanvasGroup>().alpha, backdrop.gameObject.activeSelf)));

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failurePoint} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Pop(playAnimation: true));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failurePoint} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(exitedBackdropStates, Is.EqualTo(new[] { (0f, false) }));

                await PushModalsAsync(container, "details");
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "details" }));
            }

            [Test]
            public async Task モーダルと背景の入場アニメーションが失敗する_遷移を確定して両方の例外を返す()
            {
                var prefab = CreateBackdropPrefabWithFailingEnterAnimation(TransitionAnimationFailurePoint.Setup);
                var container = CreateContainerWithBackdrop(prefab);
                RegisterModal("home");

                LogAssert.Expect(LogType.Exception, new Regex("failed."));
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: true, modalId: "home", onLoad: loaded => AddFailingAnimation(
                        loaded.modal, loaded.modal.AnimationContainer.EnterAnimations,
                        TransitionAnimationFailurePoint.SetTime)));

                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EqualTo(new[] { "Setup failed.", "SetTime failed." }));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home" }));
            }

            [Test]
            public async Task モーダルと背景の入場アニメーションの再生中にコンテナを破棄する_両方の例外を1つのキャンセルにまとめて返す()
            {
                var prefab = CreateBackdropPrefabWithFailingEnterAnimation(TransitionAnimationFailurePoint.SetTime);
                var container = CreateContainerWithBackdrop(prefab);
                RegisterModal("home");
                RuntimeModal home = null;
                var transition = container.Push("home", playAnimation: true, onLoad: loaded =>
                {
                    home = loaded.modal;
                    AddFailingAnimation(home, home.AnimationContainer.EnterAnimations,
                        TransitionAnimationFailurePoint.SetTime);
                });

                await DestroyContainerDuringAnimationAsync(container, home);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception.InnerException).InnerExceptions, Has.Count.EqualTo(2));
                Assert.That(isInTransition, Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 最初のモーダルの背景の準備に失敗する_生成した背景とモーダルを破棄して再び遷移できる(
                [ValueSource(nameof(AllStrategies))] ModalBackdropStrategy strategy)
            {
                var prefab = CreateBackdropPrefabFailingInSetup();
                var container = CreateContainerWithStrategy(strategy, prefab);
                RegisterModal("home");
                RuntimeModal failedModal = null;

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: OnSetup failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: false, modalId: "home", onLoad: loaded => failedModal = loaded.modal));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.Empty);
                await TransitionWaiter.WaitUntilAsync(() => failedModal == null, "the new modal to be destroyed");
                await WaitForBackdropCountAsync(container, 0);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));

                prefab.FailsInSetup = false;
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false,
                    modalId: "home"));
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home" }));
            }

            [Test]
            public async Task GeneratePerModalで重ねるモーダルの背景の準備に失敗する_下のモーダルと背景を遷移前の状態に戻す()
            {
                var prefab = CreateBackdropPrefabFailingInSetup();
                prefab.FailsInSetup = false;
                var container = CreateContainerWithStrategy(ModalBackdropStrategy.GeneratePerModal, prefab);
                await PushModalsAsync(container, "home");
                var home = container.Modals["home"];
                RegisterModal("details");
                prefab.FailsInSetup = true;

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: OnSetup failed.");
                await WaitForExceptionAsync(container, container.Push("details", playAnimation: false));

                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                await WaitForBackdropCountAsync(container, 1);
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "home" }));
            }

            [Test]
            public async Task 重ねるモーダルのWillPushEnterが失敗する_背景の数と描画順を保って再び遷移できる(
                [ValueSource(nameof(AllStrategies))] ModalBackdropStrategy strategy)
            {
                var container = CreateContainerWithStrategy(strategy);
                await PushModalsAsync(container, "home", "middle");
                RegisterModal("top");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: top.WillPushEnter failed.");
                await WaitForExceptionAsync(container, container.Push("top", playAnimation: false,
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(
                        new RecordingModalLifecycleEvent(new List<string>(), "top") { FailingEvent = "top.WillPushEnter" })));

                Assert.That(ActiveChildNames(container), Is.EqualTo(ExpectedChildNames(strategy, "home", "middle")));

                await TransitionWaiter.WaitAsync(container.Push("top", playAnimation: false, modalId: "top"));
                Assert.That(ActiveChildNames(container), Is.EqualTo(ExpectedChildNames(strategy, "home", "middle", "top")));
            }

            [Test]
            public async Task 重ねるモーダルの入場アニメーションが失敗する_戦略に従った背景の描画順で遷移を確定する(
                [ValueSource(nameof(AllStrategies))] ModalBackdropStrategy strategy)
            {
                var container = CreateContainerWithStrategy(strategy);
                await PushModalsAsync(container, "home");
                RegisterModal("details");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Setup failed.");
                await WaitForExceptionAsync(container, container.Push("details", playAnimation: true, modalId: "details",
                    onLoad: loaded => AddFailingAnimation(loaded.modal,
                        loaded.modal.AnimationContainer.EnterAnimations, TransitionAnimationFailurePoint.Setup)));

                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(ActiveChildNames(container), Is.EqualTo(ExpectedChildNames(strategy, "home", "details")));
            }

            [Test]
            public async Task 最上位モーダルの退場の準備とアニメーションが失敗する_戻り先の背景の描画順に戻して遷移を確定する(
                [ValueSource(nameof(AllStrategies))] ModalBackdropStrategy strategy,
                [ValueSource(nameof(SingleAndMultiplePopCounts))] int popCount)
            {
                var container = CreateContainerWithStrategy(strategy);
                await PushModalsAsync(container, "home", "middle", "top");
                var remainingModalIds = container.OrderedModalIds.Take(3 - popCount).ToArray();
                var top = container.Modals["top"];
                top.AddLifecycleEvent(
                    new RecordingModalLifecycleEvent(new List<string>(), "top") { FailingEvent = "top.WillPopExit" });
                AddFailingAnimation(top, top.AnimationContainer.ExitAnimations, TransitionAnimationFailurePoint.Setup);

                LogAssert.Expect(LogType.Exception, new Regex("failed."));
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.Pop(playAnimation: true, popCount: popCount));

                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EqualTo(new[] { "top.WillPopExit failed.", "Setup failed." }));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(remainingModalIds));
                var expectedChildNames = ExpectedChildNames(strategy, remainingModalIds);
                Assert.That(ActiveChildNames(container), Is.EqualTo(expectedChildNames));
                await WaitForBackdropCountAsync(container, expectedChildNames.Count(childName => childName == "backdrop"));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, popCount: remainingModalIds.Length));
                await WaitForBackdropCountAsync(container, 0);
            }

            [Test]
            public async Task 全モーダルをまとめて戻り背景の退場アニメーションが失敗する_全背景を破棄して再び遷移できる(
                [ValueSource(nameof(AllStrategies))] ModalBackdropStrategy strategy)
            {
                var container = CreateContainerWithStrategy(strategy);
                await PushModalsAsync(container, "home");
                AddFailingExitAnimation(container.GetComponentInChildren<ModalBackdrop>(),
                    TransitionAnimationFailurePoint.Setup);
                await PushModalsAsync(container, "details");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Setup failed.");
                var (_, isInTransition) = await WaitForExceptionAsync(container,
                    container.Pop(playAnimation: true, popCount: 2));

                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.Empty);
                await WaitForBackdropCountAsync(container, 0);

                await PushModalsAsync(container, "next");
                Assert.That(ActiveChildNames(container), Is.EqualTo(new[] { "backdrop", "next" }));
            }

            [Test]
            public async Task コンテナのコンポーネントだけを破棄する_全モーダルと背景を破棄する(
                [ValueSource(nameof(AllStrategies))] ModalBackdropStrategy strategy)
            {
                var container = CreateContainerWithStrategy(strategy);
                await PushModalsAsync(container, "home", "details");
                var containerTransform = container.transform;

                Object.Destroy(container);

                await TransitionWaiter.WaitUntilAsync(() => containerTransform.childCount == 0,
                    "all the modals and backdrops to be destroyed");
            }

            [Test]
            public async Task 背景の準備中にコンテナだけを即時破棄する_Pushをキャンセルしモーダルと背景を残さない(
                [ValueSource(nameof(AllStrategies))] ModalBackdropStrategy strategy)
            {
                var prefabObject = new GameObject("Backdrop Destroying Container", typeof(RectTransform));
                prefabObject.transform.SetParent(_scene.Canvas.transform, false);
                var prefab = prefabObject.AddComponent<BackdropDestroyingContainer>();
                var container = CreateContainerWithStrategy(strategy, prefab);
                var containerTransform = container.transform;
                RegisterModal("home");

                var push = container.Push("home", playAnimation: false).AsTask();

                await TransitionWaiter.WaitUntilAsync(() => push.IsCompleted, "the push to be canceled");
                Assert.That(push.IsCanceled, Is.True);
                await TransitionWaiter.WaitUntilAsync(() => containerTransform.childCount == 0,
                    "the modal and backdrop to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            private async Task<(RuntimeModal exitedModal, TaskCompletionSource<bool> cleanup)>
                PopModalWithPendingCleanupAsync(ModalContainer container)
            {
                await PushModalsAsync(container, "exited");
                var exitedModal = container.Modals["exited"];
                var cleanup = new TaskCompletionSource<bool>();
                exitedModal.AddLifecycleEvent(onCleanup: async () => await cleanup.Task);
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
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

            private static string[] ExpectedChildNames(ModalBackdropStrategy strategy, params string[] modalIds)
            {
                return strategy switch
                {
                    ModalBackdropStrategy.GeneratePerModal =>
                        modalIds.SelectMany(modalId => new[] { "backdrop", modalId }).ToArray(),
                    ModalBackdropStrategy.OnlyFirstBackdrop => modalIds.Prepend("backdrop").ToArray(),
                    _ => modalIds.SkipLast(1).Append("backdrop").Append(modalIds.Last()).ToArray()
                };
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

            private ModalBackdrop CreateBackdropPrefabWithFailingEnterAnimation(TransitionAnimationFailurePoint failurePoint)
            {
                var prefab = CreateBackdropPrefab();
                var enterAnimation = prefab.gameObject.AddComponent<FailingTransitionAnimation>();
                enterAnimation.FailurePoint = failurePoint;
                prefab.AnimationContainer.EnterAnimation.AnimationBehaviour = enterAnimation;
                return prefab;
            }

            private BackdropFailingInSetup CreateBackdropPrefabFailingInSetup()
            {
                var prefabObject = new GameObject("Backdrop Failing In Setup", typeof(RectTransform));
                prefabObject.transform.SetParent(_scene.Canvas.transform, false);
                return prefabObject.AddComponent<BackdropFailingInSetup>();
            }

            private static void AddFailingExitAnimation(ModalBackdrop backdrop, TransitionAnimationFailurePoint failurePoint)
            {
                var exitAnimation = backdrop.gameObject.AddComponent<FailingTransitionAnimation>();
                exitAnimation.FailurePoint = failurePoint;
                backdrop.AnimationContainer.ExitAnimation.AssetType = AnimationAssetType.MonoBehaviour;
                backdrop.AnimationContainer.ExitAnimation.AnimationBehaviour = exitAnimation;
            }

            private sealed class BackdropFailingInSetup : ModalBackdrop
            {
                // Serialized so that the value is copied when the prefab is instantiated.
                [field: SerializeField] public bool FailsInSetup { get; set; } = true;

                protected override void OnSetup(RectTransform parentTransform, int modalIndex)
                {
                    if (FailsInSetup)
                        throw new InvalidOperationException("OnSetup failed.");
                }
            }

            private sealed class BackdropDestroyingContainer : ModalBackdrop
            {
                protected override void OnSetup(RectTransform parentTransform, int modalIndex)
                {
                    Object.DestroyImmediate(parentTransform.GetComponent<ModalContainer>());
                }
            }
        }
    }
}
