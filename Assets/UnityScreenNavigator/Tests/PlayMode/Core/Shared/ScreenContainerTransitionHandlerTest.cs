using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityScreenNavigator.Tests.PlayMode.Core.Sheet;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    public abstract class ScreenContainerTransitionHandlerTest
    {
        public enum ContainerKind
        {
            Page,
            Modal,
            Sheet
        }

        private static readonly ContainerKind[] ContainerKinds =
        {
            ContainerKind.Page, ContainerKind.Modal, ContainerKind.Sheet
        };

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

        public sealed class Awake : ScreenContainerTransitionHandlerTest
        {
            [TestCase(false)]
            [TestCase(true)]
            public void 新しいコンテナの操作を禁止する通知から遷移を終了する_後続の遷移に応じて操作可否を更新する(
                bool startNextTransition)
            {
                var transitionHandler = GetTransitionHandler(CreateContainer<PageContainer>(Guid.NewGuid().ToString()));
                var nextTransitionHandler = GetTransitionHandler(
                    CreateContainer<PageContainer>(Guid.NewGuid().ToString()));
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    transitionHandler.Begin();

                    var interactableAfterEnd = false;
                    var newContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString(), container =>
                    {
                        var canvasGroup = container.gameObject.AddComponent<CanvasGroup>();
                        var listener = container.gameObject.AddComponent<CanvasGroupChangedListener>();
                        listener.OnChanged = () =>
                        {
                            if (canvasGroup.interactable)
                                return;

                            listener.OnChanged = null;
                            transitionHandler.End();
                            interactableAfterEnd = canvasGroup.interactable;
                            if (startNextTransition)
                                nextTransitionHandler.Begin();
                        };
                    });

                    Assert.That(transitionHandler.IsInTransition, Is.False);
                    Assert.That(interactableAfterEnd, Is.True);
                    Assert.That(nextTransitionHandler.IsInTransition, Is.EqualTo(startNextTransition));
                    Assert.That(IsCanvasGroupInteractable(newContainer), Is.EqualTo(!startNextTransition));
                }
                finally
                {
                    transitionHandler.End();
                    nextTransitionHandler.End();
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [TestCase(false, true, false)]
            [TestCase(false, false, true)]
            [TestCase(true, true, true)]
            public async Task 別のコンテナが遷移中_設定に従って新しいコンテナの操作を制御する(
                bool enableInteractionInTransition, bool controlAllContainers, bool expectedInteractable)
            {
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = enableInteractionInTransition;
                    settings.ControlInteractionsOfAllContainers = controlAllContainers;
                    var transitioningContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                    transitioningContainer.AssetLoader = _scene.AssetLoader;
                    _scene.CreatePrefab("home");
                    _scene.AssetLoader.CompletesImmediately = false;
                    var transition = transitioningContainer.Push("home", playAnimation: false);
                    Assert.That(transitioningContainer.IsInTransition, Is.True);

                    var newContainers = CreateIdleContainers();
                    var disabledContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString(),
                        container => container.gameObject.AddComponent<CanvasGroup>().interactable = false);

                    Assert.That(newContainers.Select(IsCanvasGroupInteractable), Is.All.EqualTo(expectedInteractable));
                    Assert.That(disabledContainer.Interactable, Is.False);
                    Assert.That(IsCanvasGroupInteractable(disabledContainer), Is.False);

                    _scene.AssetLoader.CompleteLoad("home");
                    await TransitionWaiter.WaitAsync(transition);
                    Assert.That(newContainers.Select(IsCanvasGroupInteractable), Is.All.True);
                    Assert.That(disabledContainer.Interactable, Is.False);
                    Assert.That(IsCanvasGroupInteractable(disabledContainer), Is.False);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }
        }

        public sealed class Begin : ScreenContainerTransitionHandlerTest
        {
            [Test]
            public void 別のコンテナのOnCanvasGroupChangedが例外を投げる_遷移終了時に全コンテナの操作禁止を解除する()
            {
                const string failureMessage = "CanvasGroup change notification failed.";
                var listeningContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                var transitioningContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                var transitionHandler = GetTransitionHandler(transitioningContainer);
                var listener = listeningContainer.gameObject.AddComponent<CanvasGroupChangedListener>();
                listener.OnChanged = () => throw new InvalidOperationException(failureMessage);
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;

                    LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failureMessage}");
                    transitionHandler.Begin();

                    Assert.That(IsCanvasGroupInteractable(listeningContainer), Is.False);
                    Assert.That(IsCanvasGroupInteractable(transitioningContainer), Is.False);

                    LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failureMessage}");
                    transitionHandler.End();

                    Assert.That(IsCanvasGroupInteractable(listeningContainer), Is.True);
                    Assert.That(IsCanvasGroupInteractable(transitioningContainer), Is.True);
                    LogAssert.NoUnexpectedReceived();
                }
                finally
                {
                    listener.OnChanged = null;
                    try
                    {
                        transitionHandler.End();
                    }
                    finally
                    {
                        settings.EnableInteractionInTransition = previousEnableInteraction;
                        settings.ControlInteractionsOfAllContainers = previousControlAll;
                    }
                }
            }

            [Test]
            public void 操作を禁止する通知から遷移を終了する_全コンテナの操作禁止を解除する()
            {
                var containers = CreateIdleContainers();
                var transitionHandler = GetTransitionHandler(containers[0]);
                var listener = containers[0].gameObject.AddComponent<CanvasGroupChangedListener>();
                listener.OnChanged = () =>
                {
                    listener.OnChanged = null;
                    transitionHandler.End();
                };
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;

                    transitionHandler.Begin();

                    Assert.That(transitionHandler.IsInTransition, Is.False);
                    Assert.That(containers.Select(IsCanvasGroupInteractable), Is.All.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [TestCase(false)]
            [TestCase(true)]
            public async Task 操作を禁止する通知から同じコンテナで遷移を開始する_二度目の遷移を拒否する(
                bool controlAllContainers)
            {
                var container = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("home");
                _scene.CreatePrefab("reentrant");
                var listener = container.gameObject.AddComponent<CanvasGroupChangedListener>();
                Task reentrantTransition = null;
                listener.OnChanged = () =>
                {
                    listener.OnChanged = null;
                    reentrantTransition = container.Push("reentrant", playAnimation: false, pageId: "reentrant").AsTask();
                };
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = controlAllContainers;
                    LogAssert.Expect(LogType.Exception,
                        "InvalidOperationException: Cannot transition because the screen is already in transition.");

                    await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false, pageId: "home"));

                    Assert.That(reentrantTransition, Is.Not.Null);
                    await TransitionWaiter.WaitUntilAsync(() => reentrantTransition.IsCompleted,
                        "the nested navigation operation to finish");
                    Assert.That(reentrantTransition.Exception?.GetBaseException(), Is.TypeOf<InvalidOperationException>());
                    Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task 別のコンテナのCanvasGroupが破棄済み_残りのコンテナの操作を終了まで禁止する()
            {
                var container = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("home");
                var containerWithoutCanvasGroup = CreateContainer<ModalContainer>(Guid.NewGuid().ToString());
                var idleContainer = CreateContainer<SheetContainer>(Guid.NewGuid().ToString());
                await DestroyCanvasGroupAsync(containerWithoutCanvasGroup);
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    _scene.AssetLoader.CompletesImmediately = false;

                    var transition = container.Push("home", playAnimation: false).AsTask();

                    Assert.That(transition.IsCompleted, Is.False);
                    Assert.That(container.IsInTransition, Is.True);
                    Assert.That(IsCanvasGroupInteractable(container), Is.False);
                    Assert.That(IsCanvasGroupInteractable(idleContainer), Is.False);

                    _scene.AssetLoader.CompleteLoad("home");
                    await TransitionWaiter.WaitAsync(transition);
                    Assert.That(container.IsInTransition, Is.False);
                    Assert.That(IsCanvasGroupInteractable(container), Is.True);
                    Assert.That(IsCanvasGroupInteractable(idleContainer), Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task 遷移中に破棄されたコンテナで遷移を開始する_他のコンテナを操作禁止にせず拒否する(
                [ValueSource(typeof(ScreenContainerTransitionHandlerTest), nameof(ContainerKinds))]
                ContainerKind containerKind)
            {
                var idleContainers = CreateIdleContainers();
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var destroyedContainer = await CreateContainerInTransitionAsync(containerKind,
                        Guid.NewGuid().ToString());
                    await DestroyContainerAsync(destroyedContainer);

                    await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                        () => StartTransition(destroyedContainer));

                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public void Awakeに失敗したコンテナがある_残りのコンテナの操作を終了まで禁止する()
            {
                var idleContainers = CreateIdleContainers();
                var failedContainer = CreatePageContainerFailedInAwake();
                Assert.That(IsInInstances(failedContainer), Is.False);
                var transitionHandler = GetTransitionHandler(idleContainers[0]);
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;

                    transitionHandler.Begin();
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.False);

                    transitionHandler.End();
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }
        }

        public sealed class End : ScreenContainerTransitionHandlerTest
        {
            private static readonly bool[] HasFinishedTransition = { false, true };

            [Test]
            public void 操作禁止を解除する通知から次の遷移を始める_全コンテナの操作禁止を維持する()
            {
                var containers = CreateIdleContainers();
                var transitionHandler = GetTransitionHandler(containers[0]);
                var nextTransitionHandler = GetTransitionHandler(containers[1]);
                var listener = containers[0].gameObject.AddComponent<CanvasGroupChangedListener>();
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    transitionHandler.Begin();
                    listener.OnChanged = () =>
                    {
                        listener.OnChanged = null;
                        nextTransitionHandler.Begin();
                    };

                    transitionHandler.End();

                    Assert.That(nextTransitionHandler.IsInTransition, Is.True);
                    Assert.That(containers.Select(IsCanvasGroupInteractable), Is.All.False);
                }
                finally
                {
                    nextTransitionHandler.End();
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task 遷移が失敗し別のコンテナのCanvasGroupが破棄済み_操作禁止を解除して元の例外を返す()
            {
                var containerWithoutCanvasGroup = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                var idleContainers = CreateIdleContainers();
                var container = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("home");
                var willPushEnter = new TaskCompletionSource<bool>();
                var transitionFailure = new InvalidOperationException("WillPushEnter failed.");
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var transition = container.Push("home", playAnimation: false, onLoad: loaded =>
                        loaded.page.AddLifecycleEvent(onWillPushEnter: async () => await willPushEnter.Task)).AsTask();
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.False);
                    await DestroyCanvasGroupAsync(containerWithoutCanvasGroup);
                    LogAssert.Expect(LogType.Exception, "InvalidOperationException: WillPushEnter failed.");

                    willPushEnter.SetException(transitionFailure);
                    await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted, "the failed push to finish");

                    Assert.That(transition.Exception?.GetBaseException(), Is.SameAs(transitionFailure));
                    Assert.That(container.IsInTransition, Is.False);
                    Assert.That(IsCanvasGroupInteractable(container), Is.True);
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task 操作禁止のコンテナがある_別のコンテナの遷移終了後も指定値を保つ(
                [ValueSource(typeof(ScreenContainerTransitionHandlerTest), nameof(ContainerKinds))]
                ContainerKind disabledContainerKind)
            {
                var (disabledContainer, getDisabledContainerInteractable) =
                    CreateDisabledContainer(disabledContainerKind);
                var transitioningContainer = CreateContainer<ModalContainer>(Guid.NewGuid().ToString());
                transitioningContainer.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("dialog");
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    _scene.AssetLoader.CompletesImmediately = false;
                    var transition = transitioningContainer.Push("dialog", playAnimation: false);

                    Assert.That(getDisabledContainerInteractable(), Is.False);
                    Assert.That(IsCanvasGroupInteractable(disabledContainer), Is.False);
                    Assert.That(IsCanvasGroupInteractable(transitioningContainer), Is.False);

                    _scene.AssetLoader.CompleteLoad("dialog");
                    await TransitionWaiter.WaitAsync(transition);
                    Assert.That(getDisabledContainerInteractable(), Is.False);
                    Assert.That(IsCanvasGroupInteractable(disabledContainer), Is.False);
                    Assert.That(IsCanvasGroupInteractable(transitioningContainer), Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public void 遷移中でない_操作可否を変えずに正常終了する(
                [ValueSource(nameof(HasFinishedTransition))] bool hasFinishedTransition)
            {
                var container = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                var transitionHandler = GetTransitionHandler(container);
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = false;
                    if (hasFinishedTransition)
                    {
                        transitionHandler.Begin();
                        transitionHandler.End();
                    }

                    ((IScreenContainer)container).SetInteractionLocked(true);
                    transitionHandler.End();

                    Assert.That(transitionHandler.IsInTransition, Is.False);
                    Assert.That(IsCanvasGroupInteractable(container), Is.False);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            private (MonoBehaviour Container, Func<bool> GetInteractable) CreateDisabledContainer(
                ContainerKind containerKind)
            {
                var containerName = Guid.NewGuid().ToString();
                switch (containerKind)
                {
                    case ContainerKind.Page:
                        var pageContainer = CreateContainer<PageContainer>(containerName);
                        pageContainer.Interactable = false;
                        return (pageContainer, () => pageContainer.Interactable);
                    case ContainerKind.Modal:
                        var modalContainer = CreateContainer<ModalContainer>(containerName);
                        modalContainer.Interactable = false;
                        return (modalContainer, () => modalContainer.Interactable);
                    case ContainerKind.Sheet:
                        var sheetContainer = CreateContainer<SheetContainer>(containerName);
                        sheetContainer.Interactable = false;
                        return (sheetContainer, () => sheetContainer.Interactable);
                    default:
                        throw new ArgumentOutOfRangeException(nameof(containerKind), containerKind, null);
                }
            }
        }

        public sealed class Pop : ScreenContainerTransitionHandlerTest
        {
            [TestCase(ContainerKind.Page)]
            [TestCase(ContainerKind.Modal)]
            public async Task 退場準備中に別のコンテナのCanvasGroupが破棄される_退場した画面の後片付けを完了する(
                ContainerKind containerKind)
            {
                var containerWithoutCanvasGroup = CreateContainer<ModalContainer>(Guid.NewGuid().ToString());
                _scene.CreatePrefab("top");
                var willPopExit = new TaskCompletionSource<bool>();
                var willPopExitStarted = false;
                var cleanedUp = false;

                async Awaitable WillPopExit()
                {
                    willPopExitStarted = true;
                    await willPopExit.Task;
                }

                Awaitable Cleanup()
                {
                    cleanedUp = true;
                    return AwaitableUtility.Completed();
                }

                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var (exitingScreen, pop) = await PushScreenAsync(containerKind, Cleanup, WillPopExit);
                    var transition = pop().AsTask();

                    await TransitionWaiter.WaitUntilAsync(() => willPopExitStarted, "WillPopExit to start");
                    await DestroyCanvasGroupAsync(containerWithoutCanvasGroup);

                    willPopExit.SetResult(true);
                    await TransitionWaiter.WaitAsync(transition);
                    await TransitionWaiter.WaitUntilAsync(() => exitingScreen == null,
                        "the popped screen to be destroyed");
                    Assert.That(cleanedUp, Is.True);
                    Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "top" }));
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            private async Task<(GameObject Screen, Func<Awaitable> Pop)> PushScreenAsync(
                ContainerKind containerKind, Func<Awaitable> onCleanup, Func<Awaitable> onWillPopExit)
            {
                if (containerKind == ContainerKind.Page)
                {
                    var container = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                    container.AssetLoader = _scene.AssetLoader;
                    await TransitionWaiter.WaitAsync(container.Push("top", playAnimation: false, pageId: "top"));
                    var page = container.Pages["top"];
                    page.AddLifecycleEvent(onWillPopExit: onWillPopExit, onCleanup: onCleanup);
                    return (page.gameObject, () => container.Pop(playAnimation: false));
                }

                var modalContainer = CreateContainer<ModalContainer>(Guid.NewGuid().ToString());
                modalContainer.AssetLoader = _scene.AssetLoader;
                await TransitionWaiter.WaitAsync(modalContainer.Push("top", playAnimation: false, modalId: "top"));
                var modal = modalContainer.Modals["top"];
                modal.AddLifecycleEvent(onWillPopExit: onWillPopExit, onCleanup: onCleanup);
                return (modal.gameObject, () => modalContainer.Pop(playAnimation: false));
            }
        }

        public sealed class OnDestroy : ScreenContainerTransitionHandlerTest
        {
            [Test]
            public async Task WillPushEnterの待機中にシーンをアンロードする_残るコンテナの操作禁止を解除する()
            {
                const string resourceKey = "home";
                var survivingContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                _scene.CreatePrefab(resourceKey);
                var willPushEnter = new TaskCompletionSource<bool>();
                var willPushEnterStarted = false;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                var subScene = SceneManager.CreateScene("WillPushEnter Sub Scene");
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var unloadedContainer = CreatePageContainerInScene(subScene);
                    var transition = unloadedContainer.Push(resourceKey, playAnimation: false, onLoad: loaded =>
                        loaded.page.AddLifecycleEvent(onWillPushEnter: async () =>
                        {
                            willPushEnterStarted = true;
                            await willPushEnter.Task;
                        })).AsTask();
                    await TransitionWaiter.WaitUntilAsync(() => willPushEnterStarted, "WillPushEnter to start");
                    Assert.That(IsCanvasGroupInteractable(survivingContainer), Is.False);

                    await SceneManager.UnloadSceneAsync(subScene);

                    Assert.That(IsCanvasGroupInteractable(survivingContainer), Is.True);
                    Assert.That(_scene.AssetLoader.ReleaseCount(resourceKey), Is.EqualTo(1));

                    willPushEnter.SetResult(true);
                    await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted, "the canceled push to finish");
                    Assert.That(transition.IsCanceled, Is.True);
                    LogAssert.NoUnexpectedReceived();
                }
                finally
                {
                    try
                    {
                        if (subScene.IsValid() && subScene.isLoaded)
                            await SceneManager.UnloadSceneAsync(subScene);
                    }
                    finally
                    {
                        willPushEnter.TrySetResult(true);
                        settings.EnableInteractionInTransition = previousEnableInteraction;
                        settings.ControlInteractionsOfAllContainers = previousControlAll;
                    }
                }
            }

            [Test]
            public async Task 入場アニメーションの再生中にシーンをアンロードする_残るコンテナの操作禁止を解除する()
            {
                const string resourceKey = "home";
                var survivingContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                _scene.CreatePrefab(resourceKey);
                ControlledSheetAnimation enterAnimation = null;
                var animationProgress = 0f;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                var subScene = SceneManager.CreateScene("Animation Sub Scene");
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var unloadedContainer = CreatePageContainerInScene(subScene);
                    var transition = unloadedContainer.Push(resourceKey, playAnimation: true, onLoad: loaded =>
                    {
                        var page = loaded.page;
                        enterAnimation = page.gameObject.AddComponent<ControlledSheetAnimation>();
                        page.AnimationContainer.PushEnterAnimations.Add(new PageTransitionAnimationContainer.TransitionAnimation
                        {
                            AssetType = AnimationAssetType.MonoBehaviour,
                            AnimationBehaviour = enterAnimation
                        });
                        page.TransitionAnimationProgressChanged += progress => animationProgress = progress;
                    }).AsTask();
                    await TransitionWaiter.WaitUntilAsync(() => animationProgress > 0f, "the enter animation to advance");
                    Assert.That(IsCanvasGroupInteractable(survivingContainer), Is.False);

                    await SceneManager.UnloadSceneAsync(subScene);

                    Assert.That(IsCanvasGroupInteractable(survivingContainer), Is.True);
                    Assert.That(_scene.AssetLoader.ReleaseCount(resourceKey), Is.EqualTo(1));

                    enterAnimation.CompleteOnNextUpdate();
                    await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted, "the canceled push to finish");
                    Assert.That(transition.IsCanceled, Is.True);
                    LogAssert.NoUnexpectedReceived();
                }
                finally
                {
                    try
                    {
                        if (subScene.IsValid() && subScene.isLoaded)
                            await SceneManager.UnloadSceneAsync(subScene);
                    }
                    finally
                    {
                        enterAnimation?.CompleteOnNextUpdate();
                        settings.EnableInteractionInTransition = previousEnableInteraction;
                        settings.ControlInteractionsOfAllContainers = previousControlAll;
                    }
                }
            }

            [Test]
            public async Task 遷移中にコンテナコンポーネントだけを破棄する_残ったCanvasGroupの操作禁止を解除する(
                [ValueSource(typeof(ScreenContainerTransitionHandlerTest), nameof(ContainerKinds))]
                ContainerKind containerKind)
            {
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var container = await CreateContainerInTransitionAsync(containerKind, Guid.NewGuid().ToString());
                    var canvasGroup = container.GetComponent<CanvasGroup>();
                    Assert.That(canvasGroup.interactable, Is.False);

                    Object.Destroy(container);
                    await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");

                    Assert.That(canvasGroup.interactable, Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task 遷移中_残りのコンテナの操作禁止を解除する(
                [ValueSource(typeof(ScreenContainerTransitionHandlerTest), nameof(ContainerKinds))]
                ContainerKind containerKind)
            {
                var idleContainers = CreateIdleContainers();
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var container = await CreateContainerInTransitionAsync(containerKind, Guid.NewGuid().ToString());
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.False);

                    await DestroyContainerAsync(container);

                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task 別のコンテナも遷移中_その遷移が終わるまで操作禁止を維持する()
            {
                var idleContainers = CreateIdleContainers();
                var remainingContainer = CreateContainer<ModalContainer>(Guid.NewGuid().ToString());
                remainingContainer.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("remaining");
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var container = await CreateContainerInTransitionAsync(ContainerKind.Page,
                        Guid.NewGuid().ToString());
                    var remainingTransition = remainingContainer.Push("remaining", playAnimation: false);

                    await DestroyContainerAsync(container);
                    Assert.That(IsCanvasGroupInteractable(remainingContainer), Is.False);
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.False);

                    _scene.AssetLoader.CompleteLoad("remaining");
                    await TransitionWaiter.WaitAsync(remainingTransition);
                    Assert.That(IsCanvasGroupInteractable(remainingContainer), Is.True);
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task 名前がnullのコンテナを遷移中に破棄する_例外を出さずInstancesから外れて操作禁止を解除する(
                [ValueSource(typeof(ScreenContainerTransitionHandlerTest), nameof(ContainerKinds))]
                ContainerKind containerKind)
            {
                var idleContainers = CreateIdleContainers();
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var container = await CreateContainerInTransitionAsync(containerKind, containerName: null);

                    await DestroyContainerAsync(container);

                    LogAssert.NoUnexpectedReceived();
                    Assert.That(IsInInstances(container), Is.False);
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task Awakeに失敗している_例外を出さずに破棄する()
            {
                var container = CreatePageContainerFailedInAwake();

                await DestroyContainerAsync(container);

                LogAssert.NoUnexpectedReceived();
            }

            private PageContainer CreatePageContainerInScene(Scene scene)
            {
                var container = CreateContainer<PageContainer>(Guid.NewGuid().ToString(),
                    pageContainer => pageContainer.AssetLoader = _scene.AssetLoader);
                var canvas = new GameObject("Sub Scene Canvas", typeof(RectTransform), typeof(Canvas));
                container.transform.SetParent(canvas.transform, false);
                SceneManager.MoveGameObjectToScene(canvas, scene);
                return container;
            }
        }

        private MonoBehaviour[] CreateIdleContainers()
        {
            return new MonoBehaviour[]
            {
                CreateContainer<PageContainer>(Guid.NewGuid().ToString()),
                CreateContainer<ModalContainer>(Guid.NewGuid().ToString()),
                CreateContainer<SheetContainer>(Guid.NewGuid().ToString())
            };
        }

        private PageContainer CreatePageContainerFailedInAwake()
        {
            var duplicateName = Guid.NewGuid().ToString();
            CreateContainer<PageContainer>(duplicateName);
            LogAssert.Expect(LogType.Exception, new Regex(nameof(ArgumentException)));
            return CreateContainer<PageContainer>(duplicateName);
        }

        private async Task<MonoBehaviour> CreateContainerInTransitionAsync(ContainerKind containerKind,
            string containerName)
        {
            _scene.CreatePrefab("in-transition");
            switch (containerKind)
            {
                case ContainerKind.Page:
                    var pageContainer = CreateContainer<PageContainer>(containerName);
                    pageContainer.AssetLoader = _scene.AssetLoader;
                    _scene.AssetLoader.CompletesImmediately = false;
                    _ = pageContainer.Push("in-transition", playAnimation: false);
                    return pageContainer;
                case ContainerKind.Modal:
                    var modalContainer = CreateContainer<ModalContainer>(containerName);
                    modalContainer.AssetLoader = _scene.AssetLoader;
                    _scene.AssetLoader.CompletesImmediately = false;
                    _ = modalContainer.Push("in-transition", playAnimation: false);
                    return modalContainer;
                case ContainerKind.Sheet:
                    var sheetContainer = CreateContainer<SheetContainer>(containerName);
                    sheetContainer.AssetLoader = _scene.AssetLoader;
                    await TransitionWaiter.WaitAsync(sheetContainer.Register("in-transition", sheetId: "in-transition"));
                    // Show does not load the asset, so keep the transition pending in WillEnter.
                    var willEnter = new TaskCompletionSource<bool>();
                    sheetContainer.Sheets["in-transition"].AddLifecycleEvent(
                        onWillEnter: async () => await willEnter.Task);
                    _ = sheetContainer.Show("in-transition", playAnimation: false);
                    return sheetContainer;
                default:
                    throw new ArgumentOutOfRangeException(nameof(containerKind), containerKind, null);
            }
        }

        private static Awaitable StartTransition(MonoBehaviour container)
        {
            return container switch
            {
                PageContainer pageContainer => pageContainer.Push("in-transition", playAnimation: false),
                ModalContainer modalContainer => modalContainer.Push("in-transition", playAnimation: false),
                SheetContainer sheetContainer => sheetContainer.Show("in-transition", playAnimation: false),
                _ => throw new ArgumentOutOfRangeException(nameof(container), container, null)
            };
        }

        private TContainer CreateContainer<TContainer>(string containerName, Action<TContainer> configureBeforeAwake = null)
            where TContainer : MonoBehaviour
        {
            var nameField = typeof(TContainer).GetField("_name", BindingFlags.Instance | BindingFlags.NonPublic)
                            ?? throw new MissingFieldException(typeof(TContainer).FullName, "_name");
            return _scene.CreateContainer<TContainer>(container =>
            {
                nameField.SetValue(container, containerName);
                configureBeforeAwake?.Invoke(container);
            });
        }

        private static bool IsCanvasGroupInteractable(MonoBehaviour container)
        {
            return container.GetComponent<CanvasGroup>().interactable;
        }

        private static ScreenContainerTransitionHandler GetTransitionHandler(MonoBehaviour container)
        {
            var handlerField = container.GetType()
                                   .GetField("_transitionHandler", BindingFlags.Instance | BindingFlags.NonPublic)
                               ?? throw new MissingFieldException(container.GetType().FullName, "_transitionHandler");
            return (ScreenContainerTransitionHandler)handlerField.GetValue(container);
        }

        private static async Task DestroyContainerAsync(MonoBehaviour container)
        {
            Object.Destroy(container.gameObject);
            await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");
        }

        private static async Task DestroyCanvasGroupAsync(MonoBehaviour container)
        {
            var canvasGroup = container.GetComponent<CanvasGroup>();
            Object.Destroy(canvasGroup);
            await TransitionWaiter.WaitUntilAsync(() => canvasGroup == null, "the CanvasGroup to be destroyed");
        }

        // Compare references because a destroyed container is equal to null.
        private static bool IsInInstances(MonoBehaviour container)
        {
            return PageContainer.Instances.Concat<MonoBehaviour>(ModalContainer.Instances)
                .Concat(SheetContainer.Instances)
                .Any(instance => ReferenceEquals(instance, container));
        }

        private sealed class CanvasGroupChangedListener : UIBehaviour
        {
            public Action OnChanged { get; set; }

            protected override void OnCanvasGroupChanged()
            {
                OnChanged?.Invoke();
            }
        }
    }
}
