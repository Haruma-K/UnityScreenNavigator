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

                    Assert.That(idleContainers.Select(container => container.Interactable), Is.All.True);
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
                    Assert.That(idleContainers.Select(container => container.Interactable), Is.All.False);

                    transitionHandler.End();
                    Assert.That(idleContainers.Select(container => container.Interactable), Is.All.True);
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

                    container.Interactable = false;
                    transitionHandler.End();

                    Assert.That(transitionHandler.IsInTransition, Is.False);
                    Assert.That(container.Interactable, Is.False);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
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
                    Assert.That(idleContainers.Select(idleContainer => idleContainer.Interactable), Is.All.False);

                    await DestroyContainerAsync(container);

                    Assert.That(idleContainers.Select(idleContainer => idleContainer.Interactable), Is.All.True);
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
                    Assert.That(remainingContainer.Interactable, Is.False);
                    Assert.That(idleContainers.Select(idleContainer => idleContainer.Interactable), Is.All.False);

                    _scene.AssetLoader.CompleteLoad("remaining");
                    await TransitionWaiter.WaitAsync(remainingTransition);
                    Assert.That(remainingContainer.Interactable, Is.True);
                    Assert.That(idleContainers.Select(idleContainer => idleContainer.Interactable), Is.All.True);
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
                    Assert.That(idleContainers.Select(idleContainer => idleContainer.Interactable), Is.All.True);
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

        private IScreenContainer[] CreateIdleContainers()
        {
            return new IScreenContainer[]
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

        private TContainer CreateContainer<TContainer>(string containerName) where TContainer : MonoBehaviour
        {
            var nameField = typeof(TContainer).GetField("_name", BindingFlags.Instance | BindingFlags.NonPublic)
                            ?? throw new MissingFieldException(typeof(TContainer).FullName, "_name");
            return _scene.CreateContainer<TContainer>(container => nameField.SetValue(container, containerName));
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
            public bool Interactable { get; set; } = true;
        }
    }
}
