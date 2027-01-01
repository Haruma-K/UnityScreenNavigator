using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;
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

        public sealed class PushAsync : ModalContainerTest
        {
            [Test]
            public async Task 空のコンテナにIDを指定してアニメーションなしで遷移する_指定IDのモーダルを初期化して表示する()
            {
                var container = CreateContainer();
                var prefab = RegisterModal("home");
                AddAnimation(prefab, prefab.AnimationContainer.EnterAnimations);
                var eventLog = new List<string>();
                var loadedModals = new List<(string modalId, RuntimeModal modal)>();

                var transition = container.PushAsync("home", playAnimation: false, modalId: "initial", onLoad: loadedModal =>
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
            public async Task アニメーションの開始前に失敗する_新しいモーダルを破棄して遷移前の状態に戻す()
            {
                const string failingEvent = "details.WillPushEnter";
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
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.PushAsync("details",
                    playAnimation: true, modalId: "details", onLoad: loaded =>
                    {
                        detailsObject = loaded.modal.gameObject;
                        loaded.modal.AddLifecycleEvent(
                            new RecordingModalLifecycleEvent(eventLog, "details") { FailingEvent = failingEvent });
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
                await TransitionWaiter.WaitAsync(container.PushAsync("details", playAnimation: false,
                    modalId: "details"));
                Assert.That(container.OrderedModalIds, Is.EqualTo(new[] { "home", "details" }));
            }
        }

        public sealed class CallbackReceiver : ModalContainerTest
        {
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
                await TransitionWaiter.WaitAsync(container.PushAsync("home", playAnimation: false,
                    modalId: "home",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "home"))));
                var home = container.Modals["home"];

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "home.Initialize", "BeforePush", "home.WillPushEnter", "home.WillPushEnterCompleted",
                    "home.DidPushEnter", "AfterPush"
                }));
                eventLog.Clear();

                await TransitionWaiter.WaitAsync(container.PushAsync("details", playAnimation: false,
                    modalId: "details",
                    onLoad: loaded => loaded.modal.AddLifecycleEvent(new RecordingModalLifecycleEvent(eventLog, "details"))));
                Assert.That(receiver.ModalIdsAtCallback, Is.EquivalentTo(new[] { "home" }));
                Assert.That(receiver.OrderedModalIdsAtCallback, Is.EqualTo(new[] { "home" }));
                Assert.That(receiver.IsInTransitionAtCallback, Is.True);
                var details = container.Modals["details"];
                var detailsObject = details.gameObject;

                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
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
        }

        public sealed class ReleasePreloaded : ModalContainerTest
        {
            [Test]
            public async Task ロード済みのキーを指定する_リソースを解放して同じキーを再び先読みできる()
            {
                var container = CreateContainer();
                RegisterModal("home");
                await TransitionWaiter.WaitAsync(container.PreloadAsync("home"));

                container.ReleasePreloaded("home");

                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));

                await TransitionWaiter.WaitAsync(container.PreloadAsync("home"));
                Assert.That(container.IsPreloaded("home"), Is.True);
            }
        }

        public sealed class OnDestroy : ModalContainerTest
        {
            [Test]
            public async Task ロード後にAssetLoaderを差し替えた_ロードに使ったAssetLoaderで解放する()
            {
                var container = CreateContainer();
                await PushModalsAsync(container, "home");
                RegisterModal("details");
                await TransitionWaiter.WaitAsync(container.PreloadAsync("details"));
                var replacedAssetLoader = new FakeAssetLoader();
                container.AssetLoader = replacedAssetLoader;

                await DestroyContainerAsync(container);

                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
                Assert.That(replacedAssetLoader.ReleasedKeys, Is.Empty);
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
                await TransitionWaiter.WaitAsync(container.PushAsync(resourceKey, playAnimation: false,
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

        private RecordingModalCallbackReceiver AddRecordingReceiver(ModalContainer container, List<string> eventLog,
            string failingEvent)
        {
            var receiver = _scene.Canvas.gameObject.AddComponent<RecordingModalCallbackReceiver>();
            receiver.EventLog = eventLog;
            receiver.FailingEvent = failingEvent;
            container.AddCallbackReceiver(receiver);
            return receiver;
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
    }
}
