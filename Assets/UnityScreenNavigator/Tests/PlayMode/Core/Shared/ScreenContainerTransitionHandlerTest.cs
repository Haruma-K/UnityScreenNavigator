using System;
using System.Collections.Generic;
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

            [TestCase(false)]
            [TestCase(true)]
            public void 操作を禁止する途中で例外が発生する_状態を元に戻して発生した例外を返す(bool rollbackFails)
            {
                var lockFailure = new InvalidOperationException("Lock failed.");
                var rollbackFailure = new OperationCanceledException("Rollback failed.");
                var container = new FakeScreenContainer
                {
                    OnSetInteractionLocked = locked =>
                    {
                        if (locked)
                            throw lockFailure;
                        if (rollbackFails)
                            throw rollbackFailure;
                    }
                };
                var transitionHandler = new ScreenContainerTransitionHandler(container);
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = false;

                    var exception = Assert.Catch(() => transitionHandler.Begin());

                    if (rollbackFails)
                    {
                        Assert.That(exception, Is.TypeOf<AggregateException>());
                        Assert.That(((AggregateException)exception).InnerExceptions,
                            Is.EqualTo(new Exception[] { lockFailure, rollbackFailure }));
                    }
                    else
                        Assert.That(exception, Is.SameAs(lockFailure));
                    Assert.That(transitionHandler.IsInTransition, Is.False);
                    Assert.That(container.IsInteractionLocked, Is.False);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [TestCase(false)]
            [TestCase(true)]
            public void 操作禁止中に別の遷移が始まり操作禁止に失敗する_残りのコンテナも操作禁止にして例外を返す(
                bool rollbackFails)
            {
                var lockFailure = new InvalidOperationException("Lock failed.");
                var rollbackFailure = new InvalidOperationException("Rollback failed.");
                var container = new FakeScreenContainer();
                var otherContainer = new FakeScreenContainer();
                var throwingContainer = new FakeScreenContainer
                {
                    OnSetInteractionLocked = locked =>
                    {
                        if (locked && rollbackFails)
                            throw rollbackFailure;
                    }
                };
                var containers = new[] { container, otherContainer, throwingContainer, new FakeScreenContainer() };
                var transitionHandler = new ScreenContainerTransitionHandler(container, () => containers);
                var otherTransitionHandler = new ScreenContainerTransitionHandler(otherContainer, () => containers);
                container.TransitionHandler = transitionHandler;
                otherContainer.TransitionHandler = otherTransitionHandler;
                container.OnSetInteractionLocked = _ =>
                {
                    container.OnSetInteractionLocked = null;
                    otherTransitionHandler.Begin();
                    throw lockFailure;
                };
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;

                    var exception = Assert.Catch(transitionHandler.Begin);

                    if (rollbackFails)
                    {
                        Assert.That(exception, Is.TypeOf<AggregateException>());
                        Assert.That(((AggregateException)exception).InnerExceptions,
                            Is.EqualTo(new[] { lockFailure, rollbackFailure }));
                    }
                    else
                        Assert.That(exception, Is.SameAs(lockFailure));
                    Assert.That(transitionHandler.IsInTransition, Is.False);
                    Assert.That(otherTransitionHandler.IsInTransition, Is.True);
                    Assert.That(containers.Select(item => item.IsInteractionLocked), Is.All.True);

                    otherTransitionHandler.End();
                    Assert.That(containers.Select(item => item.IsInteractionLocked), Is.All.False);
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
                var transitionHandler = new ScreenContainerTransitionHandler(new FakeScreenContainer());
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
            public async Task 個別制御でCanvasGroupを共有するコンテナが遷移中_最後の遷移が終わるまで操作禁止を維持する()
            {
                var pageContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                pageContainer.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("home");
                _scene.CreatePrefab("dialog");
                _scene.AssetLoader.CompletesImmediately = false;
                var canvasGroup = pageContainer.GetComponent<CanvasGroup>();
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = false;
                    var pageTransition = pageContainer.Push("home", playAnimation: false);
                    var modalContainer = pageContainer.gameObject.AddComponent<ModalContainer>();
                    modalContainer.AssetLoader = _scene.AssetLoader;
                    var modalTransition = modalContainer.Push("dialog", playAnimation: false);

                    _scene.AssetLoader.CompleteLoad("dialog");
                    await TransitionWaiter.WaitAsync(modalTransition);

                    Assert.That(pageContainer.IsInTransition, Is.True);
                    Assert.That(canvasGroup.interactable, Is.False);

                    _scene.AssetLoader.CompleteLoad("home");
                    await TransitionWaiter.WaitAsync(pageTransition);

                    Assert.That(canvasGroup.interactable, Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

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
            public void 操作禁止の解除中に複数の例外が発生する_残りの操作禁止も解除してすべての例外を返す()
            {
                var firstFailure = new InvalidOperationException("First unlock failed.");
                var secondFailure = new OperationCanceledException("Second unlock failed.");
                var firstContainer = CreateContainerThatFailsToUnlock(firstFailure);
                var secondContainer = CreateContainerThatFailsToUnlock(secondFailure);
                var remainingContainer = new FakeScreenContainer();
                var transitionHandler = new ScreenContainerTransitionHandler(firstContainer,
                    () => new[] { firstContainer, secondContainer, remainingContainer });
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    transitionHandler.Begin();
                    Assert.That(remainingContainer.IsInteractionLocked, Is.True);

                    var exception = Assert.Throws<AggregateException>(transitionHandler.End);

                    Assert.That(exception.InnerExceptions, Is.EqualTo(new Exception[] { firstFailure, secondFailure }));
                    Assert.That(remainingContainer.IsInteractionLocked, Is.False);
                    Assert.That(transitionHandler.IsInTransition, Is.False);
                }
                finally
                {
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
                var container = new FakeScreenContainer();
                var transitionHandler = new ScreenContainerTransitionHandler(container);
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

                    container.SetInteractionLocked(true);
                    transitionHandler.End();

                    Assert.That(transitionHandler.IsInTransition, Is.False);
                    Assert.That(container.IsInteractionLocked, Is.True);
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

        public sealed class TransitionAndUnlockFailures : ScreenContainerTransitionHandlerTest
        {
            private bool _previousEnableInteraction;
            private bool _previousControlAll;

            [SetUp]
            public void EnableGlobalInteractionLock()
            {
                var settings = UnityScreenNavigatorSettings.Instance;
                _previousEnableInteraction = settings.EnableInteractionInTransition;
                _previousControlAll = settings.ControlInteractionsOfAllContainers;
                settings.EnableInteractionInTransition = false;
                settings.ControlInteractionsOfAllContainers = true;
            }

            [TearDown]
            public void RestoreInteractionSettings()
            {
                var settings = UnityScreenNavigatorSettings.Instance;
                settings.EnableInteractionInTransition = _previousEnableInteraction;
                settings.ControlInteractionsOfAllContainers = _previousControlAll;
            }

            [Test]
            public async Task PageのPushと操作禁止の解除が失敗する_両方の例外を返して履歴から外れたページを後片付けする()
            {
                var container = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("home");
                _scene.CreatePrefab("next");
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false, stack: false,
                    pageId: "home"));
                var removedPage = container.Pages["home"];
                var cleanedUp = false;
                removedPage.AddLifecycleEvent(onCleanup: () =>
                {
                    cleanedUp = true;
                    return AwaitableUtility.Completed();
                });
                var transitionFailure = new InvalidOperationException("DidPushEnter failed.");
                var unlockFailure = new InvalidOperationException("Unlock failed.");
                SetTransitionHandlerWithUnlockFailure(container, unlockFailure);
                LogAssert.Expect(LogType.Exception, new Regex(Regex.Escape(transitionFailure.Message)));

                var transition = container.Push("next", playAnimation: false, pageId: "next", onLoad: loaded =>
                    loaded.page.AddLifecycleEvent(onDidPushEnter: () => throw transitionFailure)).AsTask();

                await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted, "the failed page push to finish");
                var exception = transition.Exception?.GetBaseException();
                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions,
                    Is.EquivalentTo(new[] { transitionFailure, unlockFailure }));
                await TransitionWaiter.WaitUntilAsync(() => removedPage == null, "the removed page to be destroyed");
                Assert.That(cleanedUp, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task ModalのPushと操作禁止の解除が失敗する_両方の例外を返す()
            {
                var container = CreateContainer<ModalContainer>(Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("dialog");
                var transitionFailure = new InvalidOperationException("DidPushEnter failed.");
                var unlockFailure = new InvalidOperationException("Unlock failed.");
                SetTransitionHandlerWithUnlockFailure(container, unlockFailure);
                LogAssert.Expect(LogType.Exception, new Regex(Regex.Escape(transitionFailure.Message)));

                var transition = container.Push("dialog", playAnimation: false, onLoad: loaded =>
                    loaded.modal.AddLifecycleEvent(onDidPushEnter: () => throw transitionFailure)).AsTask();

                await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted, "the failed modal push to finish");
                var exception = transition.Exception?.GetBaseException();
                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions,
                    Is.EquivalentTo(new[] { transitionFailure, unlockFailure }));
            }

            [TestCase(false)]
            [TestCase(true)]
            public async Task Sheetの表示または非表示と操作禁止の解除が失敗する_両方の例外を返す(bool hide)
            {
                var container = CreateContainer<SheetContainer>(Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("home");
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
                if (hide)
                    await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));

                var transitionFailure = new InvalidOperationException("Sheet lifecycle event failed.");
                var unlockFailure = new InvalidOperationException("Unlock failed.");
                void FailLifecycleEvent() => throw transitionFailure;
                container.Sheets["home"].AddLifecycleEvent(onDidEnter: FailLifecycleEvent,
                    onDidExit: FailLifecycleEvent);
                SetTransitionHandlerWithUnlockFailure(container, unlockFailure);
                LogAssert.Expect(LogType.Exception, new Regex(Regex.Escape(transitionFailure.Message)));

                var transition = (hide ? container.Hide(playAnimation: false) :
                    container.Show("home", playAnimation: false)).AsTask();

                await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted,
                    "the failed sheet transition to finish");
                var exception = transition.Exception?.GetBaseException();
                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions,
                    Is.EquivalentTo(new[] { transitionFailure, unlockFailure }));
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
                    var (_, exitingScreen, pop) = await PushScreenAsync(containerKind, Cleanup, WillPopExit);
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

            [TestCase(ContainerKind.Page)]
            [TestCase(ContainerKind.Modal)]
            public async Task 操作禁止の解除に失敗する_退場した画面の後片付けを完了する(ContainerKind containerKind)
            {
                _scene.CreatePrefab("top");
                var unlockFailure = new InvalidOperationException("Unlock failed.");
                var cleanedUp = false;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var (container, exitingScreen, pop) = await PushScreenAsync(containerKind, () =>
                    {
                        cleanedUp = true;
                        return AwaitableUtility.Completed();
                    });
                    SetTransitionHandlerWithUnlockFailure(container, unlockFailure);
                    LogAssert.Expect(LogType.Exception, "InvalidOperationException: Unlock failed.");

                    var transition = pop().AsTask();

                    await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted, "the failed pop to finish");
                    Assert.That(transition.Exception?.GetBaseException(), Is.SameAs(unlockFailure));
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

            [TestCase(ContainerKind.Page)]
            [TestCase(ContainerKind.Modal)]
            public async Task Pop処理と操作禁止の解除が失敗する_両方の例外を返す(ContainerKind containerKind)
            {
                _scene.CreatePrefab("top");
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var (container, _, pop) = await PushScreenAsync(containerKind, onCleanup: null);
                    var orderedIds = (IList<string>)(container is PageContainer pageContainer
                        ? pageContainer.OrderedPageIds
                        : ((ModalContainer)container).OrderedModalIds);
                    var unlockFailure = new InvalidOperationException("Unlock failed.");
                    SetTransitionHandlerWithUnlockFailure(container, unlockFailure);
                    LogAssert.Expect(LogType.Exception,
                        new Regex($"{nameof(KeyNotFoundException)}|{nameof(AggregateException)}"));

                    orderedIds[0] = "missing";
                    try
                    {
                        var transition = pop().AsTask();
                        await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted, "the failed pop to finish");

                        var exception = transition.Exception?.GetBaseException();
                        Assert.That(exception, Is.TypeOf<AggregateException>());
                        var innerExceptions = ((AggregateException)exception).InnerExceptions;
                        Assert.That(innerExceptions, Has.Count.EqualTo(2));
                        Assert.That(innerExceptions[0], Is.TypeOf<KeyNotFoundException>());
                        Assert.That(innerExceptions[1], Is.SameAs(unlockFailure));
                    }
                    finally
                    {
                        orderedIds[0] = "top";
                    }
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            private async Task<(MonoBehaviour Container, GameObject Screen, Func<Awaitable> Pop)> PushScreenAsync(
                ContainerKind containerKind, Func<Awaitable> onCleanup, Func<Awaitable> onWillPopExit = null)
            {
                if (containerKind == ContainerKind.Page)
                {
                    var container = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                    container.AssetLoader = _scene.AssetLoader;
                    await TransitionWaiter.WaitAsync(container.Push("top", playAnimation: false, pageId: "top"));
                    var page = container.Pages["top"];
                    page.AddLifecycleEvent(onWillPopExit: onWillPopExit, onCleanup: onCleanup);
                    return (container, page.gameObject, () => container.Pop(playAnimation: false));
                }

                var modalContainer = CreateContainer<ModalContainer>(Guid.NewGuid().ToString());
                modalContainer.AssetLoader = _scene.AssetLoader;
                await TransitionWaiter.WaitAsync(modalContainer.Push("top", playAnimation: false, modalId: "top"));
                var modal = modalContainer.Modals["top"];
                modal.AddLifecycleEvent(onWillPopExit: onWillPopExit, onCleanup: onCleanup);
                return (modalContainer, modal.gameObject, () => modalContainer.Pop(playAnimation: false));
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
            public async Task 破棄時のロック解除通知から共有コンテナを追加する_遷移前の操作可否を引き継ぐ()
            {
                var idleContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                var listener = idleContainer.gameObject.AddComponent<CanvasGroupChangedListener>();
                var pageContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                pageContainer.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("home");
                var containerObject = pageContainer.gameObject;
                var canvasGroup = containerObject.GetComponent<CanvasGroup>();
                var willPushEnter = new TaskCompletionSource<bool>();
                var willPushEnterStarted = false;
                SheetContainer addedContainer = null;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var transition = pageContainer.Push("home", playAnimation: false, onLoad: loaded =>
                        loaded.page.AddLifecycleEvent(onWillPushEnter: async () =>
                        {
                            willPushEnterStarted = true;
                            await willPushEnter.Task;
                        })).AsTask();
                    await TransitionWaiter.WaitUntilAsync(() => willPushEnterStarted, "WillPushEnter to start");
                    listener.OnChanged = () =>
                    {
                        listener.OnChanged = null;
                        addedContainer = containerObject.AddComponent<SheetContainer>();
                    };

                    Object.Destroy(pageContainer);
                    await TransitionWaiter.WaitUntilAsync(() => pageContainer == null, "the PageContainer to be destroyed");

                    Assert.That(addedContainer, Is.Not.Null);
                    Assert.That(addedContainer.Interactable, Is.True);
                    Assert.That(canvasGroup.interactable, Is.True);

                    willPushEnter.SetResult(true);
                    await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted, "the canceled push to finish");
                    Assert.That(transition.IsCanceled, Is.True);
                }
                finally
                {
                    listener.OnChanged = null;
                    willPushEnter.TrySetResult(true);
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [TestCase(ContainerKind.Page)]
            [TestCase(ContainerKind.Modal)]
            public async Task 最後のPushのキャンセルから共有コンテナを追加する_操作できる(ContainerKind containerKind)
            {
                var containerName = Guid.NewGuid().ToString();
                MonoBehaviour container = containerKind switch
                {
                    ContainerKind.Page => CreateContainer<PageContainer>(containerName,
                        pageContainer => pageContainer.AssetLoader = _scene.AssetLoader),
                    ContainerKind.Modal => CreateContainer<ModalContainer>(containerName,
                        modalContainer => modalContainer.AssetLoader = _scene.AssetLoader),
                    _ => throw new ArgumentOutOfRangeException(nameof(containerKind), containerKind, null)
                };
                var containerObject = container.gameObject;
                var canvasGroup = containerObject.GetComponent<CanvasGroup>();
                _scene.CreatePrefab("in-transition");
                _scene.AssetLoader.CompletesImmediately = false;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var addContainerOnCancellation = AddContainerOnPushCancellationAsync().AsTask();
                    Assert.That(canvasGroup.interactable, Is.False);

                    Object.Destroy(container);
                    await TransitionWaiter.WaitAsync(addContainerOnCancellation);

                    var addedContainer = await addContainerOnCancellation;
                    Assert.That(addedContainer.Interactable, Is.True);
                    Assert.That(canvasGroup.interactable, Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }

                async Awaitable<SheetContainer> AddContainerOnPushCancellationAsync()
                {
                    try
                    {
                        await StartTransition(container);
                    }
                    catch (OperationCanceledException)
                    {
                        return containerObject.AddComponent<SheetContainer>();
                    }

                    throw new AssertionException("Expected the Push to be canceled when the container was destroyed.");
                }
            }

            [TestCase(ContainerKind.Page)]
            [TestCase(ContainerKind.Modal)]
            public async Task 全体ロック中のPushキャンセルから共有コンテナを追加する_遷移後に操作できる(
                ContainerKind containerKind)
            {
                var remainingContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                remainingContainer.AssetLoader = _scene.AssetLoader;
                var containerName = Guid.NewGuid().ToString();
                MonoBehaviour container = containerKind switch
                {
                    ContainerKind.Page => CreateContainer<PageContainer>(containerName,
                        pageContainer => pageContainer.AssetLoader = _scene.AssetLoader),
                    ContainerKind.Modal => CreateContainer<ModalContainer>(containerName,
                        modalContainer => modalContainer.AssetLoader = _scene.AssetLoader),
                    _ => throw new ArgumentOutOfRangeException(nameof(containerKind), containerKind, null)
                };
                var containerObject = container.gameObject;
                var canvasGroup = containerObject.GetComponent<CanvasGroup>();
                SheetContainer addedContainer = null;
                _scene.CreatePrefab("home");
                _scene.CreatePrefab("in-transition");
                _scene.AssetLoader.CompletesImmediately = false;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var remainingTransition = remainingContainer.Push("home", playAnimation: false);
                    var addContainerOnCancellation = AddContainerOnPushCancellationAsync();

                    Object.Destroy(container);
                    await TransitionWaiter.WaitAsync(addContainerOnCancellation);

                    Assert.That(addedContainer, Is.Not.Null);
                    Assert.That(canvasGroup.interactable, Is.False);

                    _scene.AssetLoader.CompleteLoad("home");
                    await TransitionWaiter.WaitAsync(remainingTransition);

                    Assert.That(canvasGroup.interactable, Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }

                async Awaitable AddContainerOnPushCancellationAsync()
                {
                    try
                    {
                        await StartTransition(container);
                    }
                    catch (OperationCanceledException)
                    {
                        addedContainer = containerObject.AddComponent<SheetContainer>();
                    }
                }
            }

            [Test]
            public async Task ロック中の読み込みキャンセルから共有コンテナを追加する_遷移後に操作できる(
                [ValueSource(typeof(ScreenContainerTransitionHandlerTest), nameof(ContainerKinds))]
                ContainerKind containerKind)
            {
                var transitioningContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                transitioningContainer.AssetLoader = _scene.AssetLoader;
                var containerName = Guid.NewGuid().ToString();
                MonoBehaviour container = containerKind switch
                {
                    ContainerKind.Page => CreateContainer<PageContainer>(containerName,
                        pageContainer => pageContainer.AssetLoader = _scene.AssetLoader),
                    ContainerKind.Modal => CreateContainer<ModalContainer>(containerName,
                        modalContainer => modalContainer.AssetLoader = _scene.AssetLoader),
                    ContainerKind.Sheet => CreateContainer<SheetContainer>(containerName,
                        sheetContainer => sheetContainer.AssetLoader = _scene.AssetLoader),
                    _ => throw new ArgumentOutOfRangeException(nameof(containerKind), containerKind, null)
                };
                var containerObject = container.gameObject;
                var canvasGroup = containerObject.GetComponent<CanvasGroup>();
                ModalContainer addedContainer = null;
                var wasRegisteredAtCancellation = true;
                _scene.CreatePrefab("home");
                _scene.CreatePrefab("pending");
                _scene.AssetLoader.CompletesImmediately = false;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    var transition = transitioningContainer.Push("home", playAnimation: false);
                    var load = AddContainerOnCancellationAsync();

                    Object.Destroy(container);
                    await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");
                    await TransitionWaiter.WaitAsync(load);

                    Assert.That(addedContainer, Is.Not.Null);
                    Assert.That(wasRegisteredAtCancellation, Is.False);
                    Assert.That(canvasGroup.interactable, Is.False);

                    _scene.AssetLoader.CompleteLoad("home");
                    await TransitionWaiter.WaitAsync(transition);

                    Assert.That(canvasGroup.interactable, Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }

                async Awaitable AddContainerOnCancellationAsync()
                {
                    try
                    {
                        switch (container)
                        {
                            case PageContainer pageContainer:
                                await pageContainer.Preload("pending");
                                break;
                            case ModalContainer modalContainer:
                                await modalContainer.Preload("pending");
                                break;
                            case SheetContainer sheetContainer:
                                await sheetContainer.Register("pending");
                                break;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        wasRegisteredAtCancellation = IsInInstances(container);
                        addedContainer = containerObject.AddComponent<ModalContainer>();
                    }
                }
            }

            [Test]
            public async Task 遷移中の破棄でCleanupから共有コンテナを追加する_遷移前の操作可否を引き継ぐ()
            {
                var pageContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                pageContainer.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("home");
                _scene.CreatePrefab("next");
                var containerObject = pageContainer.gameObject;
                var canvasGroup = containerObject.GetComponent<CanvasGroup>();
                ModalContainer modalContainer = null;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    settings.CallCleanupWhenDestroy = true;
                    await TransitionWaiter.WaitAsync(pageContainer.Push("home", playAnimation: false, onLoad: loaded =>
                        loaded.page.AddLifecycleEvent(onCleanup: () =>
                        {
                            modalContainer = containerObject.AddComponent<ModalContainer>();
                            return AwaitableUtility.Completed();
                        })));
                    _scene.AssetLoader.CompletesImmediately = false;
                    _ = pageContainer.Push("next", playAnimation: false);
                    Assert.That(canvasGroup.interactable, Is.False);

                    Object.Destroy(pageContainer);
                    await TransitionWaiter.WaitUntilAsync(() => pageContainer == null, "the PageContainer to be destroyed");

                    Assert.That(modalContainer, Is.Not.Null);
                    Assert.That(modalContainer.Interactable, Is.True);
                    Assert.That(canvasGroup.interactable, Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }
            }

            [TestCase(true)]
            [TestCase(false)]
            public async Task 遷移中に同じCanvasGroupを使うコンテナを追加して元のコンテナを破棄する_遷移前の操作可否に戻る(
                bool initiallyInteractable)
            {
                var pageContainer = CreateContainer<PageContainer>(Guid.NewGuid().ToString());
                pageContainer.Interactable = initiallyInteractable;
                pageContainer.AssetLoader = _scene.AssetLoader;
                _scene.CreatePrefab("home");
                _scene.AssetLoader.CompletesImmediately = false;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    _ = pageContainer.Push("home", playAnimation: false);
                    Assert.That(pageContainer.IsInTransition, Is.True);
                    var modalContainer = pageContainer.gameObject.AddComponent<ModalContainer>();
                    var canvasGroup = pageContainer.GetComponent<CanvasGroup>();
                    Assert.That(canvasGroup.interactable, Is.False);

                    Object.Destroy(pageContainer);
                    await TransitionWaiter.WaitUntilAsync(() => pageContainer == null, "the PageContainer to be destroyed");

                    Assert.That(canvasGroup.interactable, Is.EqualTo(initiallyInteractable));
                    Assert.That(modalContainer.Interactable, Is.EqualTo(initiallyInteractable));
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [Test]
            public async Task 他のコンテナの操作禁止を解除できない_残ったCanvasGroupの操作禁止を解除する(
                [ValueSource(typeof(ScreenContainerTransitionHandlerTest), nameof(ContainerKinds))]
                ContainerKind containerKind)
            {
                var containerName = Guid.NewGuid().ToString();
                MonoBehaviour container = containerKind switch
                {
                    ContainerKind.Page => CreateContainer<PageContainer>(containerName),
                    ContainerKind.Modal => CreateContainer<ModalContainer>(containerName),
                    ContainerKind.Sheet => CreateContainer<SheetContainer>(containerName),
                    _ => throw new ArgumentOutOfRangeException(nameof(containerKind), containerKind, null)
                };
                var canvasGroup = container.GetComponent<CanvasGroup>();
                var transitionHandler = SetTransitionHandlerWithUnlockFailure(container,
                    new InvalidOperationException("Unlock failed."));
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    transitionHandler.Begin();
                    Assert.That(canvasGroup.interactable, Is.False);
                    LogAssert.Expect(LogType.Exception, "InvalidOperationException: Unlock failed.");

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
            return (ScreenContainerTransitionHandler)GetTransitionHandlerField(container).GetValue(container);
        }

        private static FieldInfo GetTransitionHandlerField(MonoBehaviour container)
        {
            return container.GetType().GetField("_transitionHandler", BindingFlags.Instance | BindingFlags.NonPublic)
                   ?? throw new MissingFieldException(container.GetType().FullName, "_transitionHandler");
        }

        private static ScreenContainerTransitionHandler SetTransitionHandlerWithUnlockFailure(MonoBehaviour container,
            Exception failure)
        {
            var failingContainer = CreateContainerThatFailsToUnlock(failure);
            var handler = new ScreenContainerTransitionHandler((IScreenContainer)container,
                () => PageContainer.Instances.Concat<IScreenContainer>(ModalContainer.Instances)
                    .Concat(SheetContainer.Instances).Append(failingContainer));
            GetTransitionHandlerField(container).SetValue(container, handler);
            return handler;
        }

        private static FakeScreenContainer CreateContainerThatFailsToUnlock(Exception failure)
        {
            return new FakeScreenContainer
            {
                OnSetInteractionLocked = locked =>
                {
                    if (!locked)
                        throw failure;
                }
            };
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

        private sealed class FakeScreenContainer : IScreenContainer
        {
            public Action<bool> OnSetInteractionLocked { get; set; }
            public ScreenContainerTransitionHandler TransitionHandler { get; set; }
            public bool IsInTransition => TransitionHandler?.IsInTransition ?? false;
            public bool IsInteractionLocked { get; private set; }

            public void SetInteractionLocked(bool locked)
            {
                IsInteractionLocked = locked;
                OnSetInteractionLocked?.Invoke(locked);
            }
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
