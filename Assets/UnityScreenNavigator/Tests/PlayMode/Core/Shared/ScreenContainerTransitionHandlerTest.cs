using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    public abstract class ScreenContainerTransitionHandlerTest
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

        public sealed class Awake : ScreenContainerTransitionHandlerTest
        {
            [TestCase(false, true, false)]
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
                    var transition = transitioningContainer.PushAsync("home", playAnimation: false);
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
            [TestCase(false)]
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
                    reentrantTransition = container.PushAsync("reentrant", playAnimation: false, pageId: "reentrant").AsTask();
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

                    await TransitionWaiter.WaitAsync(container.PushAsync("home", playAnimation: false, pageId: "home"));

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

                    var transition = container.PushAsync("home", playAnimation: false).AsTask();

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
        }

        public sealed class OnDestroy : ScreenContainerTransitionHandlerTest
        {
            [Test]
            public async Task 遷移中のコンテナを破棄する_他のコンテナの操作を再び許可する()
            {
                var idleContainers = CreateIdleContainers();
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = true;
                    _scene.CreatePrefab("in-transition");
                    var container = CreateContainer<PageContainer>(null);
                    container.AssetLoader = _scene.AssetLoader;
                    _scene.AssetLoader.CompletesImmediately = false;
                    _ = container.PushAsync("in-transition", playAnimation: false);
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.False);

                    await DestroyContainerAsync(container);

                    LogAssert.NoUnexpectedReceived();
                    Assert.That(IsInInstances(container), Is.False);
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.True);

                    await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                        () => container.PushAsync("in-transition", playAnimation: false));
                    Assert.That(idleContainers.Select(IsCanvasGroupInteractable), Is.All.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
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
