using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;
using UnityScreenNavigator.Tests.PlayMode.Core.Sheet;
using UnityScreenNavigator.Tests.Shared;
using Object = UnityEngine.Object;
using RuntimeModal = UnityScreenNavigator.Modal;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    public abstract partial class ModalContainerTest
    {
        private ScreenContainerTestScene _scene;

        [SetUp]
        public void SetUp()
        {
            _scene = new ScreenContainerTestScene();
        }

        [TearDown]
        public async Task TearDown()
        {
            await _scene.DestroyAsync();
        }

        public sealed class Push : ModalContainerTest
        {
            private static readonly bool[] ControlAllContainers = { false, true };

            private static readonly string[] EventsBeforeCommit =
            {
                "OnLoad", "details.Initialize", "BeforePush", "details.WillPushEnter", "home.WillPushExit"
            };

            private static readonly string[] EventsAfterCommit =
            {
                "home.DidPushExit", "details.DidPushEnter", "AfterPush"
            };

            [Test]
            public async Task 空のコンテナにIDを指定してアニメーションなしで遷移する_指定IDのモーダルを初期化して表示する()
            {
                var container = CreateContainer();
                var prefab = RegisterModal("home");
                AddAnimation(prefab, prefab.AnimationContainer.EnterAnimations);
                var eventLog = new List<string>();
                var loadedModals = new List<(string modalId, RuntimeModal modal)>();

                var transition = container.Push("home", playAnimation: false, modalId: "initial", onLoad: loadedModal =>
                {
                    loadedModals.Add(loadedModal);
                    eventLog.Add("OnLoad");
                    loadedModal.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home"));
                });
                Assert.That(loadedModals, Has.Count.EqualTo(1));
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "initial" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "initial" }));
                var modal = container.Modals["initial"];
                Assert.That(modal, Is.Not.SameAs(prefab));
                Assert.That(modal.Identifier, Is.EqualTo("home"));
                Assert.That(modal.transform.parent, Is.SameAs(container.transform));
                Assert.That(modal.gameObject.activeInHierarchy, Is.True);
                Assert.That(modal.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                var rect = (RectTransform)modal.transform;
                Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(modal.GetComponent<RecordingTransitionAnimation>().SetupCalled, Is.False);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                Assert.That(loadedModals, Is.EqualTo(new[] { ("initial", modal) }));
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "OnLoad", "home.Initialize", "home.WillPushEnter", "home.WillPushEnterCompleted", "home.DidPushEnter"
                }));
            }

            [Test]
            public async Task IDを省略して遷移する_下のモーダルを表示したまま新しいモーダルを重ねる()
            {
                var container = CreateContainer();
                var homePrefab = RegisterModal("home");
                AddAnimation(homePrefab, homePrefab.AnimationContainer.ExitAnimations);
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false));
                var homeId = container.OrderedModalIds[0];
                var home = container.Modals[homeId];

                var detailsPrefab = RegisterModal("details");
                AddAnimation(detailsPrefab, detailsPrefab.AnimationContainer.EnterAnimations);
                detailsPrefab.AnimationContainer.EnterAnimations[0].PartnerModalIdentifierRegex = "^home$";
                var loadedModals = new List<(string modalId, RuntimeModal modal)>();

                _scene.AssetLoader.CompletesImmediately = false;
                var push = container.Push("details", playAnimation: true, onLoad: loadedModals.Add);
                bool? pushCompletedAtAfterPush = null;
                container.AddCallbackReceiver(onAfterPush: _ => pushCompletedAtAfterPush = push.IsCompleted);
                (string[] history, bool isInTransition) stateOnCompletion = default;
                var transition = CaptureStateOnCompletionAsync().AsTask();

                async Awaitable CaptureStateOnCompletionAsync()
                {
                    await push;
                    stateOnCompletion = (container.OrderedModalIds.ToArray(), container.IsInTransition);
                }

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(loadedModals, Is.Empty);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { homeId }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);

                _scene.AssetLoader.CompleteLoad("details");
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(_scene.AssetLoader.LoadCount("details"), Is.EqualTo(1));
                Assert.That(loadedModals, Has.Count.EqualTo(1));
                var (detailsId, details) = loadedModals[0];
                Assert.That(detailsId, Is.Not.Null.And.Not.Empty);
                Assert.That(detailsId, Is.Not.EqualTo(homeId));
                Assert.That(pushCompletedAtAfterPush, Is.False);
                Assert.That(stateOnCompletion.history, Is.EqualTo(new[] { homeId, detailsId }));
                Assert.That(stateOnCompletion.isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { homeId, detailsId }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { homeId, detailsId }));
                Assert.That(container.Modals[homeId], Is.SameAs(home));
                Assert.That(container.Modals[detailsId], Is.SameAs(details));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(details.gameObject.activeInHierarchy, Is.True);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(container.IsInTransition, Is.False);
                var enterAnimation = details.GetComponent<RecordingTransitionAnimation>();
                var exitAnimation = home.GetComponent<RecordingTransitionAnimation>();
                Assert.That(enterAnimation.LastTime, Is.EqualTo(enterAnimation.Duration));
                Assert.That(exitAnimation.SetupCalled, Is.False);
                Assert.That(enterAnimation.PartnerRectTransform, Is.SameAs(home.transform));
                Assert.That(details.TransitionAnimationProgress, Is.EqualTo(1f));
            }

            [Test]
            public async Task ロードに失敗する_例外を返し再び遷移できる()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                var loadedModals = new List<(string modalId, RuntimeModal modal)>();
                var loadException = new TimeoutException("Load failed.");

                LogAssert.Expect(LogType.Exception, "TimeoutException: Load failed.");
                _scene.AssetLoader.CompletesImmediately = false;
                var transition = container.Push("details", playAnimation: false, onLoad: loadedModals.Add);
                _scene.AssetLoader.FailLoad("details", loadException);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.SameAs(loadException));
                Assert.That(isInTransition, Is.False);
                Assert.That(loadedModals, Is.Empty);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(container.Modals["home"].gameObject.activeInHierarchy, Is.True);

                _scene.AssetLoader.CompletesImmediately = true;
                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false,
                    modalId: "details"));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task モーダルでない型を指定する_生成したオブジェクトを残さずアセットを解放する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");

                await TransitionWaiter.WaitForFailureAsync<InvalidCastException>(
                    () => container.Push(typeof(CanvasGroup), "home", playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => Object
                    .FindObjectsByType<CanvasGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .All(canvasGroup => canvasGroup.name != "home(Clone)"), "the instantiated object to be destroyed");

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Modals, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 履歴にあるモーダルのIDを指定する_既存のモーダルを保持したまま拒否する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var home = container.Modals["home"];

                await TransitionWaiter.WaitForFailureAsync<ArgumentException>(
                    () => container.Push("home", playAnimation: false, modalId: "home"));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Modals["home"], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => home == null, "the existing modal to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task アニメーションの開始前に失敗する_新しいモーダルを破棄して遷移前の状態に戻す(
                [ValueSource(nameof(EventsBeforeCommit))] string failingEvent)
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var home = container.Modals["home"];
                var homeCanvasGroup = home.GetComponent<CanvasGroup>();
                var homeBackdrop = container.GetComponentInChildren<ModalBackdrop>();
                homeCanvasGroup.alpha = 0.5f;
                var eventLog = new List<string>();
                var homeListener = new RecordingModalLifecycleEvent(eventLog, "home") { FailingEvent = failingEvent };
                home.AddLifecycleEvent(homeListener);
                var receiver = AddRecordingReceiver(container, eventLog, failingEvent);
                RegisterModal("details");
                GameObject detailsObject = null;

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("details",
                    playAnimation: true, modalId: "details", onLoad: loaded =>
                    {
                        detailsObject = loaded.modal.gameObject;
                        loaded.modal.AddLifecycleEvent(
                            new RecordingModalLifecycleEvent(eventLog, "details") { FailingEvent = failingEvent });
                        if (failingEvent == "OnLoad")
                            throw new InvalidOperationException("OnLoad failed.");
                    }));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(homeCanvasGroup.alpha, Is.EqualTo(0.5f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                await TransitionWaiter.WaitUntilAsync(() => detailsObject == null, "the new modal to be destroyed");
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { homeBackdrop }));
                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);

                homeListener.FailingEvent = null;
                receiver.FailingEvent = null;
                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false,
                    modalId: "details"));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task 退場モーダルの複数の処理と入場モーダルの処理が失敗する_すべての例外を入れ子にせずまとめて返す()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                var eventLog = new List<string>();
                foreach (var listenerName in new[] { "first", "second" })
                    container.Modals["home"].AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, listenerName)
                    {
                        FailingEvent = $"{listenerName}.WillPushExit"
                    });

                LogAssert.Expect(LogType.Exception, new Regex("failed."));
                var (exception, _) = await WaitForExceptionAsync(container, container.Push("details",
                    playAnimation: false, onLoad: loaded => loaded.modal.AddLifecycleEvent(
                        new RecordingModalLifecycleEvent(eventLog, "details") { FailingEvent = "details.WillPushEnter" })));

                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EquivalentTo(new[]
                    {
                        "first.WillPushExit failed.", "second.WillPushExit failed.", "details.WillPushEnter failed."
                    }));
            }

            [Test]
            public async Task 初期化を始めたモーダルの遷移が失敗する_非表示にして例外を返しCleanupの完了後に破棄する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                RuntimeModal home = null;
                GameObject homeObject;
                try
                {
                    LogAssert.Expect(LogType.Exception, "InvalidOperationException: home.WillPushEnter failed.");
                    var (exception, isInTransition) = await WaitForExceptionAsync(container,
                        container.Push("home", playAnimation: false, onLoad: loaded =>
                        {
                            home = loaded.modal;
                            home.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home")
                            {
                                FailingEvent = "home.WillPushEnter",
                                CleanupCompletion = cleanup.Task
                            });
                        }));

                    homeObject = home.gameObject;
                    Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                    Assert.That(eventLog, Is.EqualTo(new[] { "home.Initialize", "home.WillPushEnter", "home.Cleanup" }));
                    Assert.That(homeObject.activeSelf, Is.False);
                    Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);
                    Assert.That(container.Modals, Is.Empty);
                    Assert.That(isInTransition, Is.False);
                    Assert.That(home.IsTransitioning, Is.False);
                    Assert.That(home.TransitionAnimationType, Is.Null);
                }
                finally
                {
                    cleanup.SetResult(true);
                }

                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the new modal to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 失敗したモーダルのCleanupも失敗する_Cleanupの例外はログに出し元の例外を返して破棄する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                var eventLog = new List<string>();
                GameObject homeObject = null;

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: cleanup.Cleanup failed.");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: enter.WillPushEnter failed.");
                var (exception, _) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: false, onLoad: loaded =>
                    {
                        homeObject = loaded.modal.gameObject;
                        loaded.modal.AddLifecycleEvent(
                            new RecordingModalLifecycleEvent(eventLog, "enter") { FailingEvent = "enter.WillPushEnter" });
                        loaded.modal.AddLifecycleEvent(
                            new RecordingModalLifecycleEvent(eventLog, "cleanup") { FailingEvent = "cleanup.Cleanup" });
                    }));

                Assert.That(exception.Message, Is.EqualTo("enter.WillPushEnter failed."));
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the new modal to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task WillPushEnterの待機中に新しいモーダルが破棄される_遷移前の状態に戻して例外を返す()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var home = container.Modals["home"];
                RegisterModal("details");
                RuntimeModal details = null;
                var willPushEnter = new TaskCompletionSource<bool>();
                var transition = container.Push("details", playAnimation: false, onLoad: loaded =>
                {
                    details = loaded.modal;
                    details.AddLifecycleEvent(new RecordingModalLifecycleEvent(new List<string>(), "details")
                    {
                        WillPushEnterCompletion = willPushEnter.Task
                    });
                });

                Object.DestroyImmediate(details.gameObject);
                LogAssert.Expect(LogType.Exception, new Regex(nameof(InvalidOperationException)));
                willPushEnter.SetResult(true);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "details" }));
            }

            [Test]
            public async Task 初期化前のonLoadが失敗する_Cleanupを呼ばずに破棄する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                var eventLog = new List<string>();

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: OnLoad failed.");
                await WaitForExceptionAsync(container, container.Push("home", playAnimation: false,
                    onLoad: loaded =>
                    {
                        loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home"));
                        throw new InvalidOperationException("OnLoad failed.");
                    }));

                Assert.That(eventLog, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 先読み済みのモーダルの遷移が失敗する_先読みしたアセットを保持する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(() => container.Push("home",
                    playAnimation: false, onLoad: _ => throw new InvalidOperationException()));

                // Push loads its own handle even if the resource is preloaded, so only that handle is released.
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(2));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                Assert.That(container.IsPreloaded("home"), Is.True);

                container.ReleasePreloaded("home");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(2));
            }

            [Test]
            public async Task アニメーションの終了後に失敗する_新しいモーダルへの遷移を確定して例外を返す(
                [ValueSource(nameof(EventsAfterCommit))] string failingEvent)
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var home = container.Modals["home"];
                var eventLog = new List<string>();
                home.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home") { FailingEvent = failingEvent });
                AddRecordingReceiver(container, eventLog, failingEvent);
                container.AddCallbackReceiver(onAfterPush: _ => eventLog.Add("NextReceiver.AfterPush"));
                RegisterModal("details");

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("details",
                    playAnimation: false, modalId: "details",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(
                        new RecordingModalLifecycleEvent(eventLog, "details") { FailingEvent = failingEvent })));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home", "details" }));
                var details = container.Modals["details"];
                Assert.That(details.gameObject.activeInHierarchy, Is.True);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(details.IsTransitioning, Is.False);
                Assert.That(details.TransitionAnimationType, Is.Null);
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(eventLog.SkipWhile(loggedEvent => loggedEvent != "home.DidPushExit"), Is.EqualTo(new[]
                {
                    "home.DidPushExit", "details.DidPushEnter", "AfterPush", "NextReceiver.AfterPush"
                }));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task Cleanupを待つモーダルと同じIDを指定する_新しいモーダルを保持して古いモーダルだけを破棄する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var oldModalObject = container.Modals["home"].gameObject;
                var cleanup = new TaskCompletionSource<bool>();
                container.Modals["home"].AddLifecycleEvent(
                    new RecordingModalLifecycleEvent(new List<string>(), "home") { CleanupCompletion = cleanup.Task });
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));

                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false,
                    modalId: "home"));
                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => oldModalObject == null, "the old modal to be destroyed");

                Assert.That(container.Modals["home"].gameObject.activeInHierarchy, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 遷移中_設定で指定した範囲の操作を完了まで禁止する(
                [ValueSource(nameof(ControlAllContainers))] bool controlAllContainers)
            {
                var container = CreateContainer();
                var other = CreateContainer();
                RegisterModal("home");
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = controlAllContainers;

                    _scene.AssetLoader.CompletesImmediately = false;
                    var transition = container.Push("home", playAnimation: false);
                    Assert.That(container.GetComponent<CanvasGroup>().interactable, Is.False);
                    Assert.That(other.GetComponent<CanvasGroup>().interactable, Is.EqualTo(!controlAllContainers));

                    _scene.AssetLoader.CompleteLoad("home");
                    await TransitionWaiter.WaitAsync(transition);
                    Assert.That(container.GetComponent<CanvasGroup>().interactable, Is.True);
                    Assert.That(other.GetComponent<CanvasGroup>().interactable, Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [TestCase(false)]
            [TestCase(true)]
            public async Task 遷移中に操作可否を変更する_指定値を保持しつつ完了まで操作を禁止する(bool interactable)
            {
                var container = CreateContainer();
                var canvasGroup = container.GetComponent<CanvasGroup>();
                container.Interactable = !interactable;
                RegisterModal("home");
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = false;
                    _scene.AssetLoader.CompletesImmediately = false;
                    var transition = container.Push("home", playAnimation: false);

                    Assert.That(container.IsInTransition, Is.True);
                    Assert.That(container.Interactable, Is.EqualTo(!interactable));
                    Assert.That(canvasGroup.interactable, Is.False);
                    container.Interactable = interactable;
                    Assert.That(container.Interactable, Is.EqualTo(interactable));
                    Assert.That(canvasGroup.interactable, Is.False);

                    _scene.AssetLoader.CompleteLoad("home");
                    await TransitionWaiter.WaitAsync(transition);
                    Assert.That(container.Interactable, Is.EqualTo(interactable));
                    Assert.That(canvasGroup.interactable, Is.EqualTo(interactable));
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task 遷移中にPushとPopを要求する_どちらも拒否し元の遷移完了後に再び遷移できる()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                RegisterModal("extra");
                _scene.AssetLoader.CompletesImmediately = false;
                var transition = container.Push("details", playAnimation: false, modalId: "details");

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Push("extra", playAnimation: false));
                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Pop(playAnimation: false));

                Assert.That(_scene.AssetLoader.LoadCount("extra"), Is.Zero);
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home" }));

                _scene.AssetLoader.CompleteLoad("details");
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(container.IsInTransition, Is.False);

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
            }

            [Test]
            public async Task リソースキーがnull_遷移を始めず拒否する()
            {
                var container = CreateContainer();

                await TransitionWaiter.WaitForFailureAsync<ArgumentNullException>(
                    () => container.Push(resourceKey: null, playAnimation: false));

                Assert.That(container.IsInTransition, Is.False);
            }

            [Test]
            public async Task ジェネリック版で型を指定したプレハブにModalがない_指定した型のモーダルを表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                TestModal loadedModal = null;

                await TransitionWaiter.WaitAsync(container.Push<TestModal>("home", playAnimation: false,
                    modalId: "home", onLoad: loaded => loadedModal = loaded.modal));

                Assert.That(loadedModal, Is.Not.Null);
                Assert.That(container.Modals["home"], Is.SameAs(loadedModal));
                Assert.That(loadedModal.gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task Type版で型を指定したプレハブにModalがない_指定した型のモーダルを表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");

                await TransitionWaiter.WaitAsync(container.Push(typeof(TestModal), "home", playAnimation: false,
                    modalId: "home"));

                Assert.That(container.Modals["home"], Is.TypeOf<TestModal>());
                Assert.That(container.Modals["home"].gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task 入場アニメーションが失敗する_入場したモーダルに最終状態を適用して例外を返す(
                [ValueSource(typeof(FailingTransitionAnimation), nameof(FailingTransitionAnimation.FailurePoints))]
                TransitionAnimationFailurePoint failurePoint)
            {
                var container = CreateContainer();
                RegisterModal("home");

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failurePoint} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: true, modalId: "home", onLoad: loaded => AddFailingAnimation(
                        loaded.modal, loaded.modal.AnimationContainer.EnterAnimations, failurePoint)));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failurePoint} failed."));
                Assert.That(isInTransition, Is.False);
                var home = container.Modals["home"];
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                var homeRect = (RectTransform)home.transform;
                Assert.That(homeRect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(homeRect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(homeRect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(homeRect.offsetMax, Is.EqualTo(Vector2.zero));
                Assert.That(homeRect.localScale, Is.EqualTo(Vector3.one));
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);

                await PushModalsAsync(container, "details");
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task アニメーションの失敗後に進捗の通知先も例外を投げる_遷移を確定してアニメーションの例外を返す()
            {
                var container = CreateContainer();
                RegisterModal("home");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Progress listener failed.");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Setup failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: true, modalId: "home", onLoad: loaded =>
                    {
                        AddFailingAnimation(loaded.modal, loaded.modal.AnimationContainer.EnterAnimations,
                            TransitionAnimationFailurePoint.Setup);
                        loaded.modal.TransitionAnimationProgressChanged += progress =>
                        {
                            if (progress == 1f)
                                throw new InvalidOperationException("Progress listener failed.");
                        };
                    }));

                Assert.That(exception.Message, Is.EqualTo("Setup failed."));
                Assert.That(container.Modals["home"].GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(isInTransition, Is.False);
            }

            [Test]
            public async Task 入場アニメーションがコンテナの破棄後に失敗する_アセットを一度だけ解放しアニメーションの例外を含むキャンセルを返す()
            {
                var container = CreateContainer();
                RegisterModal("home");
                var eventLog = new List<string>();

                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: true, modalId: "home", onLoad: loaded =>
                    {
                        loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home"));
                        AddAnimation(loaded.modal, loaded.modal.AnimationContainer.EnterAnimations);
                        loaded.modal.GetComponent<RecordingTransitionAnimation>().SetupPerformed += () =>
                        {
                            Object.DestroyImmediate(container.gameObject);
                            throw new InvalidOperationException("Animation failed after destroy.");
                        };
                    }));

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                // The animation of the backdrop also fails because the backdrop is destroyed with the container.
                Assert.That(exception.InnerException, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception.InnerException).InnerExceptions.Select(inner => inner.Message),
                    Does.Contain("Animation failed after destroy."));
                Assert.That(isInTransition, Is.False);
                Assert.That(eventLog, Does.Not.Contain("home.DidPushEnter"));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task ロード中にコンテナを破棄する_ロードをキャンセルしてモーダルを生成しない()
            {
                var container = CreateContainer();
                RegisterModal("home");
                var loadedModals = new List<(string modalId, RuntimeModal modal)>();
                _scene.AssetLoader.CompletesImmediately = false;
                var transition = container.Push("home", playAnimation: false, onLoad: loadedModals.Add);

                await DestroyContainerAsync(container);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(isInTransition, Is.False);
                Assert.That(loadedModals, Is.Empty);
                Assert.That(_scene.AssetLoader.PendingLoadCount("home"), Is.Zero);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task キャンセルに応じないロード中にコンテナを破棄する_完了を待たず終了し遅れて届いたアセットを解放する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                var loadedModals = new List<(string modalId, RuntimeModal modal)>();
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                var transition = container.Push("home", playAnimation: false, onLoad: loadedModals.Add);

                await DestroyContainerAsync(container);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);
                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(isInTransition, Is.False);

                _scene.AssetLoader.CompleteLoad("home");
                Assert.That(loadedModals, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task ロード中にコンテナを破棄する_キャンセルを受けた呼び出し元は破棄されたコンテナを取得できない()
            {
                var containerName = Guid.NewGuid().ToString();
                var container = CreateContainer(containerName);
                RegisterModal("home");
                _scene.AssetLoader.CompletesImmediately = false;
                var foundContainer = container;
                var instancesContainDestroyedContainer = true;
                var transition = FindContainerAfterCancellationAsync();

                await DestroyContainerAsync(container);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(ReferenceEquals(foundContainer, null), Is.True);
                Assert.That(instancesContainDestroyedContainer, Is.False);

                async Awaitable FindContainerAfterCancellationAsync()
                {
                    try
                    {
                        await container.Push("home", playAnimation: false);
                    }
                    catch (OperationCanceledException)
                    {
                        foundContainer = ModalContainer.Find(containerName);
                        instancesContainDestroyedContainer =
                            ModalContainer.Instances.Any(instance => ReferenceEquals(instance, container));
                    }
                }
            }

            [Test]
            public async Task WillPushEnterの待機中にコンテナを破棄する_待機の完了を待たず全アセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                var eventLog = new List<string>();
                var willPushEnter = new TaskCompletionSource<bool>();
                var transition = container.Push("details", playAnimation: false,
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "details")
                    {
                        WillPushEnterCompletion = willPushEnter.Task
                    }));

                await DestroyContainerAsync(container);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));

                willPushEnter.SetResult(true);
                var (exception, _) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(eventLog, Does.Not.Contain("details.DidPushEnter"));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 背景の再生中に入場済みのモーダルを破棄する_履歴と背景を残さない(
                [Values] ModalBackdropStrategy strategy)
            {
                var backdropPrefab = Object.Instantiate(Resources.Load<ModalBackdrop>("DefaultModalBackdrop"),
                    _scene.Canvas.transform);
                var backdropEnter = backdropPrefab.AnimationContainer.EnterAnimation;
                backdropEnter.AssetType = AnimationAssetType.MonoBehaviour;
                backdropEnter.AnimationBehaviour = backdropPrefab.gameObject.AddComponent<ControlledSheetAnimation>();
                var container = CreateContainer(configureBeforeAwake: modalContainer =>
                {
                    SerializedField<ModalContainer>("_backdropStrategy").SetValue(modalContainer, strategy);
                    SerializedField<ModalContainer>("_overrideBackdropPrefab").SetValue(modalContainer, backdropPrefab);
                });
                var dialogPrefab = RegisterModal("dialog");
                AddAnimation(dialogPrefab, dialogPrefab.AnimationContainer.EnterAnimations);
                GameObject notifiedModalObject = null;
                var push = container.Push("dialog", playAnimation: true, modalId: "dialog",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(
                        onDidPushEnter: () => notifiedModalObject = loaded.modal.gameObject));
                var backdropAnimation = container.GetComponentInChildren<ControlledSheetAnimation>();
                var modalAnimation = container.GetComponentInChildren<RecordingTransitionAnimation>();
                try
                {
                    await TransitionWaiter.WaitUntilAsync(() => modalAnimation.LastTime == modalAnimation.Duration,
                        "the modal to finish its enter animation");
                    Object.Destroy(modalAnimation.gameObject);
                    await TransitionWaiter.WaitUntilAsync(() => modalAnimation == null, "the modal to be destroyed");
                }
                finally
                {
                    backdropAnimation.CompleteOnNextUpdate();
                }
                await TransitionWaiter.WaitAsync(push);
                await Awaitable.NextFrameAsync();

                Assert.That(notifiedModalObject, Is.Null);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.Empty);
                Assert.That(container.Modals, Is.Empty);
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("dialog"), Is.EqualTo(1));
            }

            [Test]
            public async Task Push中に複数の履歴モーダルが破棄される_Popで生存しているモーダルに戻る()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "root", "first", "second");
                RegisterModal("top");

                await TransitionWaiter.WaitAsync(container.Push("top", playAnimation: false, modalId: "top",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(onWillPushEnter: () =>
                    {
                        Object.DestroyImmediate(container.Modals["first"].gameObject);
                        Object.DestroyImmediate(container.Modals["second"].gameObject);
                        return AwaitableUtility.Completed();
                    })));
                await Awaitable.NextFrameAsync();

                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "root", "top" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "root", "top" }));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "first", "second" }));
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Has.Length.EqualTo(2));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "root" }));
            }

            [Test]
            public async Task 退場モーダルの破棄後にWillPushEnterが失敗する_履歴と背景を残さない()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                const string failureMessage = "details.WillPushEnter failed.";

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failureMessage}");
                var (exception, _) = await WaitForExceptionAsync(container, container.Push("details",
                    playAnimation: false, onLoad: loaded => loaded.modal.AddLifecycleEvent(onWillPushEnter: () =>
                    {
                        Object.DestroyImmediate(container.Modals["home"].gameObject);
                        throw new InvalidOperationException(failureMessage);
                    })));
                await Awaitable.NextFrameAsync();

                Assert.That(exception.Message, Is.EqualTo(failureMessage));
                Assert.That(container.OrderedModalIds, Is.Empty);
                Assert.That(container.Modals, Is.Empty);
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.Empty);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task WillPushEnterの待機中に退場モーダルを破棄する_相手の指定がないアニメーションで入場する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var homeObject = container.Modals["home"].gameObject;
                var detailsPrefab = RegisterModal("details");
                var enterAnimations = detailsPrefab.AnimationContainer.EnterAnimations;
                AddAnimation(detailsPrefab, enterAnimations);
                enterAnimations[0].PartnerModalIdentifierRegex = "^home$";
                AddAnimation(detailsPrefab, enterAnimations);
                var eventLog = new List<string>();
                var willPushEnter = new TaskCompletionSource<bool>();

                var transition = container.Push("details", playAnimation: true, modalId: "details",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(
                        new RecordingModalLifecycleEvent(eventLog, "details")
                        {
                            WillPushEnterCompletion = willPushEnter.Task
                        }));
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("details.WillPushEnter"),
                    "WillPushEnter to start");
                Object.Destroy(homeObject);
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the exit modal to be destroyed");
                willPushEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                var details = container.Modals["details"];
                var animation = (RecordingTransitionAnimation)details.AnimationContainer.EnterAnimations[1]
                    .AnimationBehaviour;
                Assert.That(animation.LastTime, Is.EqualTo(animation.Duration));
                Assert.That(eventLog, Does.Contain("details.DidPushEnter"));
            }

            [Test]
            public async Task WillPushEnterの待機中にコンテナのコンポーネントだけを破棄する_モーダルと背景を残さずキャンセルを返す()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                var containerTransform = container.transform;
                var willPushEnter = new TaskCompletionSource<bool>();
                var transition = container.Push("details", playAnimation: false,
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(
                        new RecordingModalLifecycleEvent(new List<string>(), "details")
                        {
                            WillPushEnterCompletion = willPushEnter.Task
                        }));
                Object.Destroy(container);
                await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");

                willPushEnter.SetResult(true);
                var (exception, _) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                await TransitionWaiter.WaitUntilAsync(() => containerTransform.childCount == 0,
                    "all the modals and backdrops to be destroyed");
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task コンテナの破棄による後始末の中でWillPushEnterが完了する_遷移を確定せずキャンセルを返す()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                var eventLog = new List<string>();
                var willPushEnter = new TaskCompletionSource<bool>();
                var transition = container.Push("details", playAnimation: false,
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "details")
                    {
                        WillPushEnterCompletion = willPushEnter.Task
                    }));
                // The transition resumes synchronously in OnDestroy, where the container is not yet equal to null.
                container.Modals["home"].AddLifecycleEvent(onCleanup: () =>
                {
                    willPushEnter.SetResult(true);
                    return AwaitableUtility.Completed();
                });
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    await DestroyContainerAsync(container);
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                var (exception, _) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(eventLog, Does.Not.Contain("details.DidPushEnter"));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }
        }

        public sealed class Pop : ModalContainerTest
        {
            [Test]
            public async Task Push中に下のモーダルを破棄する_最後のPopで背景もなくなる(
                [Values] ModalBackdropStrategy strategy)
            {
                var container = CreateContainer(configureBeforeAwake: modalContainer =>
                    SerializedField<ModalContainer>("_backdropStrategy").SetValue(modalContainer, strategy));
                await PushModalsAsync(container, "bottom");
                RegisterModal("top");
                var bottom = container.Modals["bottom"];
                var willPushEnter = new AwaitableCompletionSource();
                var push = container.Push("top", playAnimation: false, modalId: "top",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(onWillPushEnter: () => willPushEnter.Awaitable));
                Object.Destroy(bottom.gameObject);
                await TransitionWaiter.WaitUntilAsync(() => bottom == null, "the lower modal to be destroyed");
                willPushEnter.SetResult();
                await TransitionWaiter.WaitAsync(push);

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await Awaitable.NextFrameAsync();

                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.Empty);
                Assert.That(container.OrderedModalIds, Is.Empty);
                Assert.That(container.Modals, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("bottom"), Is.EqualTo(1));
            }

            private static readonly int[] InvalidPopCounts = { 0, 2 };

            private static readonly string[] PopEvents =
            {
                "BeforePop", "top.WillPopExit", "home.WillPopEnter", "top.DidPopExit", "home.DidPopEnter", "AfterPop"
            };

            private static readonly int[] SingleAndMultiplePopCounts = { 1, 2 };

            [Test]
            public async Task アニメーション付きのPush直後にPopする_退場アニメーションの時刻に応じた進捗を通知する()
            {
                // With GeneratePerModal, the longer backdrop animation lets stale Push progress (1.0) arrive before Pop, hiding the regression.
                var container = CreateContainer(configureBeforeAwake: modalContainer =>
                    SerializedField<ModalContainer>("_backdropStrategy")
                        .SetValue(modalContainer, ModalBackdropStrategy.OnlyFirstBackdrop));
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                var popProgress = new List<float>();
                var exitAnimationProgress = new List<float>();

                await TransitionWaiter.WaitAsync(PushThenPopAsync());

                Assert.That(popProgress, Has.Count.GreaterThan(2));
                Assert.That(popProgress.First(), Is.Zero);
                Assert.That(popProgress.Last(), Is.EqualTo(1f));
                Assert.That(popProgress, Is.EqualTo(exitAnimationProgress));
                Assert.That(popProgress, Is.Ordered);

                async Awaitable PushThenPopAsync()
                {
                    await container.Push("details", playAnimation: true, onLoad: loaded =>
                    {
                        var modal = loaded.modal;
                        AddAnimation(modal, modal.AnimationContainer.EnterAnimations);
                        var exitAnimation = AddAnimation(modal, modal.AnimationContainer.ExitAnimations);
                        modal.TransitionAnimationProgressChanged += progress =>
                        {
                            if (modal.TransitionAnimationType != ModalTransitionAnimationType.Exit)
                                return;

                            popProgress.Add(progress);
                            exitAnimationProgress.Add(exitAnimation.LastTime / exitAnimation.Duration);
                        };
                    });
                    await container.Pop(playAnimation: true);
                }
            }

            [Test]
            public async Task アニメーションありで複数枚戻る_上のモーダルから順に後始末して解放する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "middle", "top");
                var home = container.Modals["home"];
                var middle = container.Modals["middle"];
                var top = container.Modals["top"];
                var backdrops = container.GetComponentsInChildren<ModalBackdrop>(true);
                var homeAnimation = AddAnimation(home, home.AnimationContainer.EnterAnimations);
                var middleAnimation = AddAnimation(middle, middle.AnimationContainer.ExitAnimations);
                var topAnimation = AddAnimation(top, top.AnimationContainer.ExitAnimations);
                var animationLog = new List<string>();
                RecordPlayback(topAnimation, "top", animationLog);
                RecordPlayback(middleAnimation, "middle", animationLog);
                var eventLog = new List<string>();
                var topCleanup = new TaskCompletionSource<bool>();
                var middleCleanup = new TaskCompletionSource<bool>();
                top.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "top")
                {
                    CleanupCompletion = topCleanup.Task
                });
                middle.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "middle")
                {
                    CleanupCompletion = middleCleanup.Task
                });

                var transition = container.Pop(playAnimation: true, popCount: 2);
                Assert.That(container.IsInTransition, Is.True);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(animationLog.Take(2), Is.EquivalentTo(new[] { "top.Setup", "middle.Setup" }));
                Assert.That(animationLog.Skip(2), Is.EquivalentTo(new[] { "top.Completed", "middle.Completed" }));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(container.Modals["home"], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(homeAnimation.SetupCalled, Is.False);
                Assert.That(topAnimation.PartnerRectTransform, Is.SameAs(middle.transform));
                Assert.That(middleAnimation.PartnerRectTransform, Is.SameAs(home.transform));

                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("top.Cleanup"),
                    "the top modal to start cleanup");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Does.Not.Contain("middle.Cleanup"));
                Assert.That(backdrops[2] == null, Is.True);
                Assert.That(backdrops[1] == null, Is.True);
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { backdrops[0] }));
                Assert.That(backdrops[0].transform.GetSiblingIndex(), Is.Zero);
                Assert.That(home.transform.GetSiblingIndex(), Is.EqualTo(1));

                topCleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("middle.Cleanup"),
                    "the middle modal to start cleanup");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "top.WillPopExit", "middle.WillPopExit", "top.DidPopExit", "middle.DidPopExit",
                    "top.Cleanup", "middle.Cleanup"
                }));
                Assert.That(top == null, Is.True);
                Assert.That(middle != null, Is.True);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "top" }));

                middleCleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => middle == null, "the middle modal to be destroyed");
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "top", "middle" }));
            }

            [Test]
            public async Task 履歴内の戻り先IDを指定する_指定モーダルまで戻る()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "destination", "middle", "top");
                var destination = container.Modals["destination"];
                var middleObject = container.Modals["middle"].gameObject;
                var topObject = container.Modals["top"].gameObject;

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, destinationModalId: "destination"));
                await TransitionWaiter.WaitUntilAsync(() => middleObject == null && topObject == null,
                    "the modals above the destination to be destroyed");

                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "destination" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home", "destination" }));
                Assert.That(container.Modals["destination"], Is.SameAs(destination));
                Assert.That(destination.gameObject.activeInHierarchy, Is.True);
                Assert.That(container.Modals["home"].gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task 最後のモーダルのCleanupが未完了_先に履歴が空になりCleanup完了後にモーダルを破棄する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var home = container.Modals["home"];
                var exitAnimation = AddAnimation(home, home.AnimationContainer.ExitAnimations);
                var exitModalObject = home.gameObject;
                var backdrop = container.GetComponentInChildren<ModalBackdrop>();
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home")
                {
                    CleanupCompletion = cleanup.Task
                });

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("home.Cleanup"), "Cleanup to start");
                await Awaitable.NextFrameAsync();

                Assert.That(container.OrderedModalIds, Is.Empty);
                Assert.That(container.Modals, Is.Empty);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(exitModalObject != null, Is.True);
                Assert.That(exitModalObject.activeSelf, Is.False);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(exitAnimation.SetupCalled, Is.False);
                Assert.That(backdrop == null, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => exitModalObject == null, "the last modal to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 履歴が1枚で0枚または2枚戻ろうとする_履歴を変えず次の遷移を受け付ける(
                [ValueSource(nameof(InvalidPopCounts))] int popCount)
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");

                await TransitionWaiter.WaitForFailureAsync<ArgumentOutOfRangeException>(
                    () => container.Pop(playAnimation: false, popCount: popCount));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home" }));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedModalIds, Is.Empty);
            }

            [TestCase("missing", "The modal with id 'missing' is not found.")]
            [TestCase("top", "The modal with id 'top' is already the top modal.")]
            public async Task 無効な戻り先IDを指定する_遷移を始めずAwaitable経由で例外を返す(
                string destinationModalId, string expectedMessage)
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "top");
                var top = container.Modals["top"];

                LogAssert.Expect(LogType.Exception, new Regex("^ArgumentException: " + Regex.Escape(expectedMessage)));
                var transition = container.Pop(playAnimation: false, destinationModalId: destinationModalId);
                Assert.That(container.IsInTransition, Is.False);

                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.TypeOf<ArgumentException>());
                Assert.That(((ArgumentException)exception).ParamName, Is.EqualTo("destinationModalId"));
                Assert.That(exception.Message, Does.StartWith(expectedMessage));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "top" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home", "top" }));
                Assert.That(top.gameObject.activeInHierarchy, Is.True);

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, destinationModalId: "home"));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
            }

            [Test]
            public async Task いずれかの段階で失敗する_残りの段階を実行して戻り先への遷移を確定し例外を返す(
                [ValueSource(nameof(PopEvents))] string failingEvent,
                [ValueSource(nameof(SingleAndMultiplePopCounts))] int popCount)
            {
                var container = CreateContainer();
                var exitModalIds = popCount == 1 ? new[] { "top" } : new[] { "middle", "top" };
                await PushModalsAsync(container, "home");
                await PushModalsAsync(container, exitModalIds);
                var home = container.Modals["home"];
                var homeBackdrop = container.GetComponentInChildren<ModalBackdrop>();
                var exitModalObjects = exitModalIds.Select(modalId => container.Modals[modalId].gameObject).ToArray();
                var eventLog = new List<string>();
                foreach (var (modalId, modal) in container.Modals)
                    modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, modalId) { FailingEvent = failingEvent });
                AddRecordingReceiver(container, eventLog, failingEvent);
                container.AddCallbackReceiver(onAfterPop: _ => eventLog.Add("NextReceiver.AfterPop"));

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.Pop(playAnimation: false, popCount: popCount));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                await TransitionWaiter.WaitUntilAsync(() => exitModalObjects.All(exitModalObject => exitModalObject == null),
                    "all the popped modals to be destroyed");
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { homeBackdrop }));
                var expectedEvents = new[]
                    {
                        "BeforePop", "home.WillPopEnter", "home.DidPopEnter", "AfterPop", "NextReceiver.AfterPop"
                    }
                    .Concat(exitModalIds.SelectMany(modalId =>
                        new[] { $"{modalId}.WillPopExit", $"{modalId}.DidPopExit", $"{modalId}.Cleanup" }));
                Assert.That(eventLog, Is.EquivalentTo(expectedEvents));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(exitModalIds));

                await PushModalsAsync(container, "next");
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "next" }));
            }

            [Test]
            public async Task 退場アニメーションが失敗する_退場したモーダルに最終状態を適用して例外を返す(
                [ValueSource(typeof(FailingTransitionAnimation), nameof(FailingTransitionAnimation.FailurePoints))]
                TransitionAnimationFailurePoint failurePoint)
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "details");
                var details = container.Modals["details"];
                AddFailingAnimation(details, details.AnimationContainer.ExitAnimations, failurePoint);
                // Hold the cleanup so that the exited modal can be observed before it is destroyed.
                var cleanup = new TaskCompletionSource<bool>();
                details.AddLifecycleEvent(onCleanup: async () => await cleanup.Task);

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failurePoint} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Pop(playAnimation: true));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failurePoint} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(details.gameObject.activeSelf, Is.False);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(details.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(details.IsTransitioning, Is.False);
                Assert.That(details.TransitionAnimationType, Is.Null);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => details == null, "the exited modal to be destroyed");
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedModalIds, Is.Empty);
            }

            [Test]
            public async Task 複数枚戻り全モーダルの退場アニメーションが失敗する_戻り先への遷移を確定してすべての例外を返す()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "middle", "top");
                var middle = container.Modals["middle"];
                AddFailingAnimation(middle, middle.AnimationContainer.ExitAnimations,
                    TransitionAnimationFailurePoint.SetTime);
                var top = container.Modals["top"];
                AddFailingAnimation(top, top.AnimationContainer.ExitAnimations, TransitionAnimationFailurePoint.Setup);

                LogAssert.Expect(LogType.Exception, new Regex("failed."));
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.Pop(playAnimation: true, popCount: 2));

                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EqualTo(new[] { "Setup failed.", "SetTime failed." }));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                await TransitionWaiter.WaitUntilAsync(() => middle == null && top == null,
                    "both popped modals to be destroyed");
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "top", "middle" }));
            }

            [Test]
            public async Task 複数枚戻り1枚目のCleanupが失敗する_例外をログに出して残りのモーダルも後始末する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "middle", "top");
                var middleObject = container.Modals["middle"].gameObject;
                var topObject = container.Modals["top"].gameObject;
                var eventLog = new List<string>();
                container.Modals["top"].AddLifecycleEvent(
                    new RecordingModalLifecycleEvent(eventLog, "top") { FailingEvent = "top.Cleanup" });
                container.Modals["middle"].AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "middle"));

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: top.Cleanup failed.");
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, popCount: 2));
                await TransitionWaiter.WaitUntilAsync(() => middleObject == null && topObject == null,
                    "both popped modals to be destroyed");

                Assert.That(eventLog, Does.Contain("middle.Cleanup"));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "middle", "top" }));
            }

            [Test]
            public async Task コンテナ破棄時のCleanupからPopする_退場処理を始めずキャンセルする()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var beforePopCalled = false;
                container.AddCallbackReceiver(onBeforePop: _ => beforePopCalled = true);
                Task pop = null;
                container.Modals["home"].AddLifecycleEvent(onCleanup: () =>
                {
                    pop = container.Pop(playAnimation: false).AsTask();
                    return AwaitableUtility.Completed();
                });
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    await DestroyContainerAsync(container);
                    await TransitionWaiter.WaitUntilAsync(() => pop?.IsCompleted == true, "the pop to finish");
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                Assert.That(pop.IsCanceled, Is.True);
                Assert.That(beforePopCalled, Is.False);
            }

            [Test]
            public async Task WillPopExitの待機中にコンテナを破棄する_全アセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "details");
                var eventLog = new List<string>();
                var willPopExit = new TaskCompletionSource<bool>();
                container.Modals["details"].AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "details")
                {
                    WillPopExitCompletion = willPopExit.Task
                });
                var transition = container.Pop(playAnimation: false);
                await DestroyContainerAsync(container);

                willPopExit.SetResult(true);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(isInTransition, Is.False);
                Assert.That(eventLog, Does.Not.Contain("details.DidPopExit"));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 退場アニメーションの再生中にコンテナを破棄する_アニメーションの例外を含むキャンセルを返す()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var home = container.Modals["home"];
                AddFailingAnimation(home, home.AnimationContainer.ExitAnimations,
                    TransitionAnimationFailurePoint.SetTime);
                var transition = container.Pop(playAnimation: true);

                await DestroyContainerDuringAnimationAsync(container, home);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                // The animation of the backdrop may also fail because the backdrop is destroyed with the container.
                var animationExceptions = exception.InnerException is AggregateException aggregateException
                    ? aggregateException.InnerExceptions.ToArray()
                    : new[] { exception.InnerException };
                Assert.That(animationExceptions, Has.Some.InstanceOf<MissingReferenceException>());
                Assert.That(isInTransition, Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }
        }

        public sealed class LifecycleEvents : ModalContainerTest
        {
            [Test]
            public async Task Initializeが未完了_完了を待ってから入場を始める()
            {
                var container = CreateContainer();
                RegisterModal("home");
                var eventLog = new List<string>();
                var initialize = new TaskCompletionSource<bool>();
                var listener = new RecordingModalLifecycleEvent(eventLog, "home")
                {
                    InitializeCompletion = initialize.Task
                };
                container.AddCallbackReceiver(onBeforePush: _ => eventLog.Add("BeforePush"));

                var transition = container.Push("home", playAnimation: false,
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(listener)).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("home.Initialize"), "Initialize to start");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[] { "home.Initialize" }));
                Assert.That(container.Modals, Is.Empty);
                Assert.That(transition.IsCompleted, Is.False);

                initialize.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(eventLog, Does.Contain("BeforePush"));
            }

            [Test]
            public async Task WillPushExitが未完了_WillPushEnterを並行して始めて退場準備の完了を待つ()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var home = container.Modals["home"];
                var homeBackdrop = container.GetComponentInChildren<ModalBackdrop>();
                var homePosition = new Vector2(12f, -8f);
                var homeCanvasGroup = home.GetComponent<CanvasGroup>();
                var homeRect = (RectTransform)home.transform;
                homeCanvasGroup.alpha = 0.5f;
                homeRect.anchoredPosition = homePosition;

                RegisterModal("details");
                var eventLog = new List<string>();
                var willPushExit = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home")
                {
                    WillPushExitCompletion = willPushExit.Task
                });

                RuntimeModal details = null;
                var detailsProgress = new List<float>();
                var transition = container.Push("details", playAnimation: false,
                    onLoad: loaded =>
                    {
                        details = loaded.modal;
                        details.TransitionAnimationProgressChanged += detailsProgress.Add;
                        details.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "details"));
                    }).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("details.WillPushEnterCompleted"),
                    "WillPushEnter to finish while WillPushExit is pending");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "details.Initialize", "home.WillPushExit", "details.WillPushEnter", "details.WillPushEnterCompleted"
                }));
                Assert.That(transition.IsCompleted, Is.False);
                Assert.That(container.GetComponentsInChildren<ModalBackdrop>(true), Is.EqualTo(new[] { homeBackdrop }));
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(homeCanvasGroup.alpha, Is.EqualTo(0.5f));
                Assert.That(homeRect.anchoredPosition, Is.EqualTo(homePosition));

                Assert.That(home.IsTransitioning, Is.True);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.Zero);
                Assert.That(details.IsTransitioning, Is.True);
                Assert.That(details.TransitionAnimationType, Is.EqualTo(ModalTransitionAnimationType.Enter));
                Assert.That(details.TransitionAnimationProgress, Is.Zero);
                Assert.That(detailsProgress.First(), Is.Zero);

                willPushExit.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(eventLog, Does.Contain("home.DidPushExit"));
                Assert.That(homeCanvasGroup.alpha, Is.EqualTo(0.5f));
                Assert.That(homeRect.anchoredPosition, Is.EqualTo(homePosition));

                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(details.IsTransitioning, Is.False);
                Assert.That(details.TransitionAnimationType, Is.Null);
                Assert.That(details.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(detailsProgress.Last(), Is.EqualTo(1f));
            }

            [Test]
            public async Task WillPushEnterだけが未完了_入場準備の完了を待ってモーダルを重ねる()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                var eventLog = new List<string>();
                var willPushEnter = new TaskCompletionSource<bool>();
                container.Modals["home"].AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home"));
                var listener = new RecordingModalLifecycleEvent(eventLog, "details")
                {
                    WillPushEnterCompletion = willPushEnter.Task
                };

                var transition = container.Push("details", playAnimation: false, modalId: "details",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(listener)).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("details.WillPushEnter"),
                    "WillPushEnter to start");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "details.Initialize", "home.WillPushExit", "details.WillPushEnter"
                }));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsCompleted, Is.False);

                willPushEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(eventLog, Does.Contain("home.DidPushExit"));
                Assert.That(eventLog, Does.Contain("details.DidPushEnter"));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(container.IsInTransition, Is.False);
            }

            [Test]
            public async Task WillPopExitが未完了_WillPopEnterを並行して始めて退場準備の完了を待つ()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "details");
                var home = container.Modals["home"];
                var homePosition = new Vector2(12f, -8f);
                var homeCanvasGroup = home.GetComponent<CanvasGroup>();
                var homeRect = (RectTransform)home.transform;
                homeCanvasGroup.alpha = 0.5f;
                homeRect.anchoredPosition = homePosition;

                var details = container.Modals["details"];
                var detailsProgress = new List<float>();
                details.TransitionAnimationProgressChanged += detailsProgress.Add;
                var eventLog = new List<string>();
                var willPopExit = new TaskCompletionSource<bool>();
                details.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "details")
                {
                    WillPopExitCompletion = willPopExit.Task
                });
                home.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home"));

                var transition = container.Pop(playAnimation: false).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("home.WillPopEnter"),
                    "WillPopEnter to start while WillPopExit is pending");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[] { "details.WillPopExit", "home.WillPopEnter" }));
                Assert.That(transition.IsCompleted, Is.False);
                Assert.That(homeCanvasGroup.alpha, Is.EqualTo(0.5f));
                Assert.That(homeRect.anchoredPosition, Is.EqualTo(homePosition));

                Assert.That(home.IsTransitioning, Is.True);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.Zero);
                Assert.That(details.IsTransitioning, Is.True);
                Assert.That(details.TransitionAnimationType, Is.EqualTo(ModalTransitionAnimationType.Exit));
                Assert.That(details.TransitionAnimationProgress, Is.Zero);
                Assert.That(detailsProgress.First(), Is.Zero);

                willPopExit.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(eventLog, Does.Contain("details.DidPopExit"));
                Assert.That(eventLog, Does.Contain("home.DidPopEnter"));
                Assert.That(homeCanvasGroup.alpha, Is.EqualTo(0.5f));
                Assert.That(homeRect.anchoredPosition, Is.EqualTo(homePosition));

                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(details.IsTransitioning, Is.False);
                Assert.That(details.TransitionAnimationType, Is.Null);
                Assert.That(details.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(detailsProgress.Last(), Is.EqualTo(1f));
            }

            [Test]
            public async Task WillPopEnterだけが未完了_入場準備の完了を待って下のモーダルに戻る()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "details");
                var eventLog = new List<string>();
                var willPopEnter = new TaskCompletionSource<bool>();
                container.Modals["details"].AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "details"));
                container.Modals["home"].AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home")
                {
                    WillPopEnterCompletion = willPopEnter.Task
                });

                var transition = container.Pop(playAnimation: false).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("home.WillPopEnter"),
                    "WillPopEnter to start");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[] { "details.WillPopExit", "home.WillPopEnter" }));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(container.Modals.Keys, Is.EquivalentTo(new[] { "home", "details" }));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsCompleted, Is.False);

                willPopEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(eventLog, Does.Contain("details.DidPopExit"));
                Assert.That(eventLog, Does.Contain("home.DidPopEnter"));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.IsInTransition, Is.False);
            }

            [Test]
            public async Task 同じpriorityのWillPushEnterが登録と逆順に完了する_全員の完了後に次のpriorityと遷移を進める()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var eventLog = new List<string>();
                var firstCompletion = new TaskCompletionSource<bool>();
                var secondCompletion = new TaskCompletionSource<bool>();

                var transition = container.Push<TestModal>("home", playAnimation: false, onLoad: loaded =>
                {
                    loaded.modal.EventLog = eventLog;
                    loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "later"), priority: 1);
                    loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "first")
                    {
                        WillPushEnterCompletion = firstCompletion.Task
                    }, priority: -1);
                    loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "second")
                    {
                        WillPushEnterCompletion = secondCompletion.Task
                    }, priority: -1);
                });

                await TransitionWaiter.WaitUntilAsync(
                    () => eventLog.Contains("first.WillPushEnter") && eventLog.Contains("second.WillPushEnter"),
                    "both listeners with the lower priority to start");
                await Awaitable.NextFrameAsync();

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.Modals, Is.Empty);
                Assert.That(eventLog, Does.Not.Contain("later.WillPushEnter"));
                Assert.That(eventLog, Does.Not.Contain("first.DidPushEnter"));

                secondCompletion.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("second.WillPushEnterCompleted"),
                    "the second lifecycle listener to finish");
                await Awaitable.NextFrameAsync();

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(eventLog, Does.Not.Contain("modal.WillPushEnter"));

                firstCompletion.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(eventLog, Does.Contain("modal.Initialize"));
                Assert.That(eventLog, Does.Contain("first.WillPushEnterCompleted"));
                Assert.That(eventLog.IndexOf("modal.WillPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("first.WillPushEnterCompleted")));
                Assert.That(eventLog.IndexOf("later.WillPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("modal.WillPushEnter")));
                Assert.That(eventLog.IndexOf("later.WillPushEnterCompleted"),
                    Is.GreaterThan(eventLog.IndexOf("later.WillPushEnter")));
                Assert.That(eventLog.IndexOf("later.DidPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("later.WillPushEnterCompleted")));
                Assert.That(eventLog.IndexOf("modal.DidPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("later.WillPushEnterCompleted")));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Modals[container.OrderedModalIds[0]].gameObject.activeInHierarchy, Is.True);
            }
        }

        public sealed class CallbackReceiver : ModalContainerTest
        {
            [Test]
            public async Task モーダル指定で登録したレシーバーの対象モーダルを破棄する_レシーバーが外れる()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var home = container.Modals["home"];
                var homeObject = home.gameObject;
                var callbackReceiversField = typeof(ModalContainer)
                    .GetField("_callbackReceivers", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new MissingFieldException(typeof(ModalContainer).FullName, "_callbackReceivers");
                var callbackReceivers = (List<IModalContainerCallbackReceiver>)callbackReceiversField.GetValue(container);
                container.AddCallbackReceiver(home);
                Assert.That(callbackReceivers, Has.Count.EqualTo(1));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the modal to be destroyed");

                Assert.That(callbackReceivers, Is.Empty);
            }

            [Test]
            public async Task 登録済みレシーバーがある_ライフサイクルの前後で入退場モーダルを通知する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                RegisterModal("details");
                var eventLog = new List<string>();
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingModalCallbackReceiver>();
                receiver.EventLog = eventLog;
                receiver.ObservedContainer = container;
                container.AddCallbackReceiver(receiver);
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false,
                    modalId: "home",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home"))));
                var home = container.Modals["home"];

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "home.Initialize", "BeforePush", "home.WillPushEnter", "home.WillPushEnterCompleted",
                    "home.DidPushEnter", "AfterPush"
                }));
                eventLog.Clear();

                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false,
                    modalId: "details",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "details"))));
                Assert.That(receiver.ModalIdsAtCallback, Is.EquivalentTo(new[] { "home" }));
                Assert.That(receiver.OrderedModalIdsAtCallback, Is.EqualTo(new[] { "home" }));
                Assert.That(receiver.IsInTransitionAtCallback, Is.True);
                var details = container.Modals["details"];
                var detailsObject = details.gameObject;

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(receiver.ModalIdsAtCallback, Is.EquivalentTo(new[] { "home", "details" }));
                Assert.That(receiver.OrderedModalIdsAtCallback, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(receiver.IsInTransitionAtCallback, Is.True);
                await TransitionWaiter.WaitUntilAsync(() => detailsObject == null, "the details modal to be destroyed");

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "details.Initialize", "BeforePush",
                    "home.WillPushExit", "details.WillPushEnter", "details.WillPushEnterCompleted",
                    "home.DidPushExit", "details.DidPushEnter", "AfterPush",
                    "BeforePop", "details.WillPopExit", "home.WillPopEnter",
                    "details.DidPopExit", "home.DidPopEnter", "AfterPop", "details.Cleanup"
                }));
                Assert.That(receiver.Calls, Is.EqualTo(new[]
                {
                    ("BeforePush", home, (RuntimeModal)null),
                    ("AfterPush", home, (RuntimeModal)null),
                    ("BeforePush", details, home),
                    ("AfterPush", details, home),
                    ("BeforePop", home, details),
                    ("AfterPop", home, details)
                }));
            }

            [Test]
            public async Task レシーバーの登録を解除した_後続の遷移を通知しない()
            {
                var container = CreateContainer();
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingModalCallbackReceiver>();
                container.AddCallbackReceiver(receiver);
                await PushModalsAsync(container, "home");
                Assert.That(receiver.Calls, Has.Count.EqualTo(2));
                receiver.Calls.Clear();

                container.RemoveCallbackReceiver(receiver);
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));

                Assert.That(receiver.Calls, Is.Empty);
            }

            [Test]
            public async Task Awake前からレシーバーコンポーネントがある_明示登録なしで遷移を通知する()
            {
                var container = CreateContainer(configureBeforeAwake: modalContainer =>
                    modalContainer.gameObject.AddComponent<RecordingModalCallbackReceiver>());
                var receiver = container.GetComponent<RecordingModalCallbackReceiver>();

                await PushModalsAsync(container, "home");

                var home = container.Modals["home"];
                Assert.That(receiver.Calls, Is.EqualTo(new[]
                {
                    ("BeforePush", home, (RuntimeModal)null), ("AfterPush", home, (RuntimeModal)null)
                }));
            }
        }

        public sealed class Preload : ModalContainerTest
        {
            private static readonly bool[] LoadResults = { true, false };

            [Test]
            public async Task ロードを要求する_要求とロード完了を区別して取得できる()
            {
                var container = CreateContainer();
                RegisterModal("home");
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);

                _scene.AssetLoader.CompletesImmediately = false;
                var preload = container.Preload("home").AsTask();

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.False);
                Assert.That(preload.IsCompleted, Is.False);

                _scene.AssetLoader.CompleteLoad("home");
                await TransitionWaiter.WaitAsync(preload);

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(container.Modals, Is.Empty);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                container.ReleasePreloaded("home");
            }

            [Test]
            public async Task ロードに失敗する_例外を返し同じキーを再び先読みできる()
            {
                var container = CreateContainer();
                RegisterModal("home");
                var loadException = new TimeoutException("Load failed.");

                LogAssert.Expect(LogType.Exception, "TimeoutException: Load failed.");
                _scene.AssetLoader.CompletesImmediately = false;
                var preload = container.Preload("home");
                _scene.AssetLoader.FailLoad("home", loadException);
                var (exception, _) = await WaitForExceptionAsync(container, preload);

                Assert.That(exception, Is.SameAs(loadException));
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);

                _scene.AssetLoader.CompletesImmediately = true;
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                Assert.That(container.IsPreloaded("home"), Is.True);
            }

            [Test]
            public async Task 解放した先読みのロードが同じキーの再要求後に終わる_再要求した先読みを保持する(
                [ValueSource(nameof(LoadResults))] bool loadSucceeds)
            {
                var container = CreateContainer();
                RegisterModal("home");
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var releasedPreload = container.Preload("home");
                container.ReleasePreloaded("home");
                var latestPreload = container.Preload("home").AsTask();

                if (loadSucceeds)
                    _scene.AssetLoader.CompleteLoad("home");
                else
                    _scene.AssetLoader.FailLoad("home", new TimeoutException());
                var (exception, _) = await WaitForExceptionAsync(container, releasedPreload);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.False);
                Assert.That(latestPreload.IsCompleted, Is.False);
                // The failed load returns no handle, so there is nothing to release.
                var expectedReleaseCount = Convert.ToInt32(loadSucceeds);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(expectedReleaseCount));

                _scene.AssetLoader.CompleteLoad("home");
                await TransitionWaiter.WaitAsync(latestPreload);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(expectedReleaseCount));
            }

            [Test]
            public async Task ロード中にコンテナを破棄する_ロードをキャンセルして先読みを終了する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                _scene.AssetLoader.CompletesImmediately = false;
                var preload = container.Preload("home");

                await DestroyContainerAsync(container);
                var (exception, _) = await WaitForExceptionAsync(container, preload);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(_scene.AssetLoader.PendingLoadCount("home"), Is.Zero);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task キャンセルに応じないロード中にコンテナを破棄する_完了を待たず終了し遅れて届いたアセットを解放する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                var preload = container.Preload("home");

                await DestroyContainerAsync(container);
                var (exception, _) = await WaitForExceptionAsync(container, preload);
                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());

                _scene.AssetLoader.CompleteLoad("home");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            // Unity does not call OnDestroy of a container that has never been active, so the load is not canceled there.
            [Test]
            public async Task 一度もアクティブになっていないコンテナをロード中に破棄する_届いたアセットを解放してキャンセルを返す()
            {
                var containerObject = new GameObject("ModalContainer", typeof(RectTransform));
                containerObject.SetActive(false);
                var container = containerObject.AddComponent<ModalContainer>();
                container.AssetLoader = _scene.AssetLoader;
                RegisterModal("home");
                _scene.AssetLoader.CompletesImmediately = false;
                var preload = container.Preload("home").AsTask();

                await DestroyContainerAsync(container);
                _scene.AssetLoader.CompleteLoad("home");
                await TransitionWaiter.WaitUntilAsync(() => preload.IsCompleted, "the preload to be canceled");

                Assert.That(preload.IsCanceled, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task コンテナが破棄済み_ロードを始めずキャンセルを返す()
            {
                var container = CreateContainer();
                RegisterModal("home");
                await DestroyContainerAsync(container);

                var (exception, _) = await WaitForExceptionAsync(container, container.Preload("home"));

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.Zero);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task ロードがすぐに完了する_ロード済みとして取得できる()
            {
                var container = CreateContainer();
                RegisterModal("home");

                await TransitionWaiter.WaitAsync(container.Preload("home"));

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(container.Modals, Is.Empty);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                container.ReleasePreloaded("home");
            }

            [Test]
            public async Task ロード済みのキーを再度要求する_既存のリソースを保持して失敗を返す()
            {
                var container = CreateContainer();
                RegisterModal("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Preload("home"));

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);
                container.ReleasePreloaded("home");
            }
        }

        public sealed class ReleasePreloaded : ModalContainerTest
        {
            [Test]
            public async Task ロード済みのキーを指定する_リソースを解放して同じキーを再び先読みできる()
            {
                var container = CreateContainer();
                RegisterModal("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));

                container.ReleasePreloaded("home");

                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));

                await TransitionWaiter.WaitAsync(container.Preload("home"));
                Assert.That(container.IsPreloaded("home"), Is.True);
            }

            [Test]
            public async Task 解放済みのキーを指定する_二重に解放せず例外を投げる()
            {
                var container = CreateContainer();
                RegisterModal("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                container.ReleasePreloaded("home");

                Assert.That(() => container.ReleasePreloaded("home"), Throws.InvalidOperationException);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task ロード中のキーを指定する_ロードをキャンセルして先読みを終了する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                _scene.AssetLoader.CompletesImmediately = false;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var preload = container.Preload("home");

                container.ReleasePreloaded("home");
                var (exception, _) = await WaitForExceptionAsync(container, preload);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(_scene.AssetLoader.PendingLoadCount("home"), Is.Zero);
            }

            [Test]
            public async Task キャンセルに応じないロード中のキーを指定する_完了を待たず終了し遅れて届いたアセットを解放する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var preload = container.Preload("home");

                container.ReleasePreloaded("home");
                var (exception, _) = await WaitForExceptionAsync(container, preload);
                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());

                _scene.AssetLoader.CompleteLoad("home");
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task キャンセルを受けた呼び出し元がすぐに同じキーを先読みする_新しい先読みを保持する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                _scene.AssetLoader.CompletesImmediately = false;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var preload = PreloadAgainAfterCancellationAsync();

                _scene.AssetLoader.CompletesImmediately = true;
                container.ReleasePreloaded("home");
                await TransitionWaiter.WaitAsync(preload);

                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);

                async Awaitable PreloadAgainAfterCancellationAsync()
                {
                    try
                    {
                        await container.Preload("home");
                    }
                    catch (OperationCanceledException)
                    {
                        await container.Preload("home");
                    }
                }
            }

            [Test]
            public async Task 先読み後にAssetLoaderを差し替えた_先読みに使ったAssetLoaderで解放する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                container.AssetLoader = new FakeAssetLoader();

                container.ReleasePreloaded("home");

                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public void 未要求のキーを指定する_例外を投げる()
            {
                var container = CreateContainer();

                Assert.That(() => container.ReleasePreloaded("missing"), Throws.InvalidOperationException);
                Assert.That(_scene.AssetLoader.ReleaseCount("missing"), Is.Zero);
            }
        }

        public sealed class OnDestroy : ModalContainerTest
        {
            private static readonly bool[] CleanupSettings = { false, true };

            [Test]
            public async Task 先読み完了後に一度も有効にせず破棄する_先読みしたアセットを解放する()
            {
                var container = _scene.CreateContainer<ModalContainer>(c => c.AssetLoader = _scene.AssetLoader,
                    activate: false);
                _scene.CreatePrefab("dialog");
                await TransitionWaiter.WaitAsync(container.Preload("dialog"));
                Assert.That(container.IsPreloaded("dialog"), Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("dialog"), Is.Zero);

                Object.Destroy(container.gameObject);
                await TransitionWaiter.WaitUntilAsync(() => container == null, "the inactive container to be destroyed");
                await Awaitable.NextFrameAsync();

                Assert.That(_scene.AssetLoader.ReleaseCount("dialog"), Is.EqualTo(1));
            }

            [Test]
            public async Task モーダルを保持している_設定に従って後始末しアセットと背景を解放する(
                [ValueSource(nameof(CleanupSettings))] bool callCleanup)
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "details");
                var eventLog = new List<string>();
                container.Modals["home"].AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home"));
                container.Modals["details"].AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "details"));
                var backdrops = container.GetComponentsInChildren<ModalBackdrop>();
                Assert.That(backdrops, Has.Length.EqualTo(2));
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = callCleanup;
                    Object.Destroy(container.gameObject);
                    await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                var expectedEvents = callCleanup ? new[] { "home.Cleanup", "details.Cleanup" } : Array.Empty<string>();
                Assert.That(eventLog, Is.EqualTo(expectedEvents));
                Assert.That(backdrops.All(backdrop => backdrop == null), Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
            }

            [Test]
            public async Task 複数枚戻った後のCleanupを待っている_残りのモーダルも後始末して全アセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home", "middle", "top");
                var middleObject = container.Modals["middle"].gameObject;
                var topObject = container.Modals["top"].gameObject;
                var eventLog = new List<string>();
                var topCleanup = new TaskCompletionSource<bool>();
                container.Modals["top"].AddLifecycleEvent(
                    new RecordingModalLifecycleEvent(eventLog, "top") { CleanupCompletion = topCleanup.Task });
                container.Modals["middle"].AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "middle"));
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, popCount: 2));
                eventLog.Clear();
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    await DestroyContainerAsync(container);
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                topCleanup.SetResult(true);
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                // Cleanup of the top modal has already started before the container is destroyed.
                Assert.That(eventLog, Is.EqualTo(new[] { "middle.Cleanup" }));
                Assert.That(middleObject == null && topObject == null, Is.True);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "middle", "top" }));
            }

            [Test]
            public async Task Cleanupがコンテナの破棄によりキャンセルされる_例外をログに出さずアセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var cleanup = new TaskCompletionSource<bool>();
                container.Modals["home"].AddLifecycleEvent(
                    new RecordingModalLifecycleEvent(new List<string>(), "home") { CleanupCompletion = cleanup.Task });
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await DestroyContainerAsync(container);

                cleanup.SetCanceled();
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task ロード後にAssetLoaderを差し替えた_ロードに使ったAssetLoaderで解放する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var replacedAssetLoader = new FakeAssetLoader();
                container.AssetLoader = replacedAssetLoader;

                await DestroyContainerAsync(container);

                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                Assert.That(replacedAssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task アセットの解放に失敗する_例外をログに出して残りのアセットも解放する()
            {
                var container = CreateContainer();
                container.AssetLoader = new AssetLoaderFailingInFirstRelease(_scene.AssetLoader);
                await PushModalsAsync(container, "home", "details");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Release failed.");
                await DestroyContainerAsync(container);

                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task 先読み後にAssetLoaderを差し替えた_先読みに使ったAssetLoaderで解放する()
            {
                var container = CreateContainer();
                RegisterModal("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                container.AssetLoader = new FakeAssetLoader();

                await DestroyContainerAsync(container);

                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 先読みしたアセットの解放に失敗する_例外をログに出して残りの後始末も完了する()
            {
                var container = CreateContainer();
                container.AssetLoader = new AssetLoaderFailingInFirstRelease(_scene.AssetLoader);
                RegisterModal("home");
                RegisterModal("details");
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                await TransitionWaiter.WaitAsync(container.Preload("details"));

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Release failed.");
                await DestroyContainerAsync(container);

                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                Assert.That(ModalContainer.Instances.Any(instance => ReferenceEquals(instance, container)), Is.False);
            }

            [Test]
            public async Task モーダルのCleanupで先読みを解放する_破棄時に二重に解放しない()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                await TransitionWaiter.WaitAsync(container.Preload("details"));
                container.Modals["home"].AddLifecycleEvent(onCleanup: () =>
                {
                    container.ReleasePreloaded("details");
                    return AwaitableUtility.Completed();
                });
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    await DestroyContainerAsync(container);
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }
        }

        public sealed class Find : ModalContainerTest
        {
            [Test]
            public async Task 同じ名前で後から作成したコンテナを破棄する_先に登録したコンテナを返す()
            {
                var containerName = Guid.NewGuid().ToString();
                var originalContainer = CreateContainer(containerName);
                LogAssert.Expect(LogType.Exception, new Regex("^ArgumentException:"));
                var duplicateObject = CreateContainer(containerName).gameObject;

                Object.Destroy(duplicateObject);
                await TransitionWaiter.WaitUntilAsync(() => duplicateObject == null,
                    "the duplicate container to be destroyed");

                Assert.That(ModalContainer.Find(containerName), Is.SameAs(originalContainer));
            }

            [Test]
            public async Task 名前付きコンテナが生存している_破棄されるまで名前で取得できる()
            {
                var containerName = Guid.NewGuid().ToString();
                var container = CreateContainer(containerName);
                var containerObject = container.gameObject;
                Assert.That(ModalContainer.Find(containerName), Is.SameAs(container));
                Assert.That(ModalContainer.Instances, Does.Contain(container));

                Object.Destroy(containerObject);
                await TransitionWaiter.WaitUntilAsync(() => containerObject == null, "the container to be destroyed");

                Assert.That(ModalContainer.Find(containerName), Is.Null);
                Assert.That(ModalContainer.Instances.Any(instance => ReferenceEquals(instance, container)), Is.False);
            }
        }

        public sealed class Of : ModalContainerTest
        {
            [Test]
            public async Task 表示中のモーダルのTransformを指定する_所属するコンテナを返す()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                var modalTransform = container.Modals["home"].transform;

                Assert.That(ModalContainer.Of(modalTransform), Is.SameAs(container));
            }

            [Test]
            public void 同じコンテナ内でキャッシュを使わずに再検索する_所属するコンテナを返す()
            {
                var container = CreateContainer();
                var rectTransform = (RectTransform)new GameObject("Child", typeof(RectTransform)).transform;
                rectTransform.SetParent(container.transform, false);
                Assert.That(ModalContainer.Of(rectTransform, useCache: true), Is.SameAs(container));

                Assert.That(ModalContainer.Of(rectTransform, useCache: false), Is.SameAs(container));
                Assert.That(ModalContainer.Of(rectTransform, useCache: true), Is.SameAs(container));
            }

            [Test]
            public void 別のコンテナへ移動してキャッシュを使わずに再検索する_新しいコンテナを返す()
            {
                var originalContainer = CreateContainer();
                var newContainer = CreateContainer();
                var rectTransform = (RectTransform)new GameObject("Child", typeof(RectTransform)).transform;
                rectTransform.SetParent(originalContainer.transform, false);
                Assert.That(ModalContainer.Of(rectTransform, useCache: true), Is.SameAs(originalContainer));

                rectTransform.SetParent(newContainer.transform, false);

                Assert.That(ModalContainer.Of(rectTransform, useCache: false), Is.SameAs(newContainer));
                Assert.That(ModalContainer.Of(rectTransform, useCache: true), Is.SameAs(newContainer));
            }

            [Test]
            public void コンテナの外へ移動してキャッシュを使わずに再検索する_古いキャッシュを削除する()
            {
                var container = CreateContainer();
                var rectTransform = (RectTransform)new GameObject("Child", typeof(RectTransform)).transform;
                rectTransform.SetParent(container.transform, false);
                Assert.That(ModalContainer.Of(rectTransform, useCache: true), Is.SameAs(container));

                rectTransform.SetParent(_scene.Canvas.transform, false);

                Assert.That(ModalContainer.Of(rectTransform, useCache: false), Is.Null);
                Assert.That(ModalContainer.Of(rectTransform, useCache: true), Is.Null);
            }
        }

        private static FieldInfo SerializedField<T>(string name)
        {
            return typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(typeof(T).FullName, name);
        }

        private ModalContainer CreateContainer(string containerName = null, Action<ModalContainer> configureBeforeAwake = null)
        {
            return _scene.CreateContainer<ModalContainer>(container =>
            {
                SerializedField<ModalContainer>("_name").SetValue(container, containerName ?? Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
                configureBeforeAwake?.Invoke(container);
            });
        }

        private RuntimeModal RegisterModal(string resourceKey)
        {
            return _scene.CreatePrefab(resourceKey).AddComponent<RuntimeModal>();
        }

        private async Task PushModalsAsync(ModalContainer container, params string[] resourceKeys)
        {
            foreach (var resourceKey in resourceKeys)
            {
                RegisterModal(resourceKey);
                await TransitionWaiter.WaitAsync(container.Push(resourceKey, playAnimation: false,
                    modalId: resourceKey));
            }
        }

        // Returns whether the container is in transition at the moment when the caller receives the exception.
        private static async Task<(Exception exception, bool isInTransition)> WaitForExceptionAsync(
            ModalContainer container, Awaitable transition)
        {
            (Exception exception, bool isInTransition) failure = default;
            await TransitionWaiter.WaitAsync(ObserveFailureAsync());
            Assert.That(failure.exception, Is.Not.Null, "The transition finished without an exception.");
            return failure;

            async Awaitable ObserveFailureAsync()
            {
                try
                {
                    await transition;
                }
                catch (Exception exception)
                {
                    failure = (exception, container.IsInTransition);
                }
            }
        }

        private static async Task DestroyContainerAsync(ModalContainer container)
        {
            Object.Destroy(container.gameObject);
            await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");
        }

        // The modal must play FailingTransitionAnimation, which changes the scale on every playback update.
        // Destroy immediately so that the next update accesses the destroyed modal.
        private static async Task DestroyContainerDuringAnimationAsync(ModalContainer container, RuntimeModal modal)
        {
            await TransitionWaiter.WaitUntilAsync(() => modal.transform.localScale != Vector3.one,
                "the animation to start changing the modal");
            Object.DestroyImmediate(container.gameObject);
        }

        private RecordingModalCallbackReceiver AddRecordingReceiver(ModalContainer container, List<string> eventLog,
            string failingEvent)
        {
            var receiver = _scene.Canvas.gameObject.AddComponent<RecordingModalCallbackReceiver>();
            receiver.EventLog = eventLog;
            receiver.FailingEvent = failingEvent;
            container.AddCallbackReceiver(receiver);
            return receiver;
        }

        private static void RecordPlayback(RecordingTransitionAnimation animation, string name, List<string> animationLog)
        {
            animation.SetupPerformed += () => animationLog.Add($"{name}.Setup");
            animation.Completed += () => animationLog.Add($"{name}.Completed");
        }

        private static void AddFailingAnimation(RuntimeModal modal,
            List<ModalTransitionAnimationContainer.TransitionAnimation> animations,
            TransitionAnimationFailurePoint failurePoint)
        {
            var animation = modal.gameObject.AddComponent<FailingTransitionAnimation>();
            animation.FailurePoint = failurePoint;
            animations.Add(new ModalTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.MonoBehaviour,
                AnimationBehaviour = animation
            });
        }

        private static RecordingTransitionAnimation AddAnimation(RuntimeModal modal,
            List<ModalTransitionAnimationContainer.TransitionAnimation> animations)
        {
            var animation = modal.gameObject.AddComponent<RecordingTransitionAnimation>();
            animations.Add(new ModalTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.MonoBehaviour,
                AnimationBehaviour = animation
            });
            return animation;
        }

        private sealed class AssetLoaderFailingInFirstRelease : IAssetLoader
        {
            private readonly IAssetLoader _assetLoader;
            private bool _hasFailed;

            public AssetLoaderFailingInFirstRelease(IAssetLoader assetLoader)
            {
                _assetLoader = assetLoader;
            }

            public async Awaitable<AssetHandle<T>> LoadAsync<T>(string key,
                CancellationToken cancellationToken = default) where T : Object
            {
                var assetHandle = await _assetLoader.LoadAsync<T>(key, cancellationToken);
                return new AssetHandle<T>(assetHandle.Asset, () =>
                {
                    assetHandle.Dispose();
                    if (_hasFailed)
                        return;

                    _hasFailed = true;
                    throw new InvalidOperationException("Release failed.");
                });
            }
        }
    }
}
