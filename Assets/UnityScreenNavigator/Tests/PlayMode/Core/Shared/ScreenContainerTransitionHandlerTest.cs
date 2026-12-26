using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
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

        public sealed class OnDestroy : ScreenContainerTransitionHandlerTest
        {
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
            public async Task 遷移中に破棄処理が例外で中断する_Instancesから外れて操作禁止を解除する(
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
                    // OnDestroy throws when it removes the null name from the cache.
                    var container = await CreateContainerInTransitionAsync(containerKind, containerName: null);
                    LogAssert.Expect(LogType.Exception, new Regex(nameof(ArgumentNullException)));

                    await DestroyContainerAsync(container);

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

        private static async Task DestroyContainerAsync(MonoBehaviour container)
        {
            Object.Destroy(container.gameObject);
            await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");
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
            public bool IsInTransition => false;
            public bool IsInteractionLocked { get; private set; }

            public void SetInteractionLocked(bool locked)
            {
                IsInteractionLocked = locked;
            }
        }
    }
}
