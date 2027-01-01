using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;
using Object = UnityEngine.Object;
using RuntimeSheet = UnityScreenNavigator.Sheet;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Sheet
{
    public abstract class SheetContainerTest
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

        public sealed class RegisterAsync : SheetContainerTest
        {
            [Test]
            public async Task IDを指定する_非表示で初期化し同じフレームで登録を完了する()
            {
                var container = CreateContainer();
                var prefab = _scene.CreatePrefab("home").AddComponent<RuntimeSheet>();
                prefab.gameObject.SetActive(true);
                var eventLog = new List<string>();
                var loadedSheets = new List<(string sheetId, RuntimeSheet sheet)>();
                RuntimeSheet registeredAtLoad = null;

                var registration = container.RegisterAsync("home", sheetId: "initial", onLoad: loaded =>
                {
                    loadedSheets.Add(loaded);
                    registeredAtLoad = container.Sheets[loaded.sheetId];
                    eventLog.Add("OnLoad");
                    loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
                }).AsTask();
                Assert.That(registration.IsCompleted, Is.True);
                await TransitionWaiter.WaitAsync(registration);

                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                Assert.That(registration.Result, Is.EqualTo("initial"));
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "initial" }));
                var home = container.Sheets["initial"];
                Assert.That(home, Is.Not.SameAs(prefab));
                Assert.That(registeredAtLoad, Is.SameAs(home));
                Assert.That(loadedSheets, Is.EqualTo(new[] { ("initial", home) }));
                Assert.That(eventLog, Is.EqualTo(new[] { "OnLoad", "home.Initialize" }));
                Assert.That(container.ActiveSheet, Is.Null);
                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(home.gameObject.activeInHierarchy, Is.False);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                var rect = (RectTransform)home.transform;
                Assert.That(rect.parent, Is.SameAs(container.transform));
                Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero));
            }

            [Test]
            public async Task Initializeが失敗する_登録を取り消して例外を返しCleanupの完了後に破棄する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                GameObject homeObject = null;

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: home.Initialize failed.");
                var exception = await WaitForExceptionAsync(container.RegisterAsync("home", onLoad: loaded =>
                {
                    homeObject = loaded.sheet.gameObject;
                    loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home")
                    {
                        FailingEvent = "home.Initialize",
                        CleanupCompletion = cleanup.Task
                    });
                }));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo("home.Initialize failed."));
                Assert.That(eventLog, Is.EqualTo(new[] { "home.Initialize", "home.Cleanup" }));
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(homeObject != null, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);
                LogAssert.Expect(LogType.Exception, new Regex("^ArgumentException:"));
                var (showException, _) = await WaitForExceptionAsync(container,
                    container.ShowByResourceKeyAsync("home", playAnimation: false));
                Assert.That(showException, Is.TypeOf<ArgumentException>());
                Assert.That(((ArgumentException)showException).ParamName, Is.EqualTo("resourceKey"));

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the new sheet to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task ロード中にコンテナを破棄する_ロードをキャンセルしてシートを生成しない()
            {
                var containerName = Guid.NewGuid().ToString();
                var container = CreateContainer(containerName);
                _scene.CreatePrefab("home");
                var loadedSheets = new List<(string sheetId, RuntimeSheet sheet)>();
                _scene.AssetLoader.CompletesImmediately = false;
                var observedFailure = ObserveFailureAsync();

                await DestroyContainerAsync(container);
                await TransitionWaiter.WaitAsync(observedFailure);
                var (exception, foundContainer, isInInstances) = await observedFailure;

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(ReferenceEquals(foundContainer, null), Is.True);
                Assert.That(isInInstances, Is.False);
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(_scene.AssetLoader.PendingLoadCount("home"), Is.Zero);
                LogAssert.NoUnexpectedReceived();

                async Task<(Exception exception, SheetContainer foundContainer, bool isInInstances)>
                    ObserveFailureAsync()
                {
                    try
                    {
                        await container.RegisterAsync("home", onLoad: loadedSheets.Add);
                    }
                    catch (Exception exception)
                    {
                        return (exception, SheetContainer.Find(containerName),
                            SheetContainer.Instances.Any(instance => ReferenceEquals(instance, container)));
                    }

                    throw new AssertionException("The operation finished without an exception.");
                }
            }
        }

        public sealed class ShowAsync : SheetContainerTest
        {
            [Test]
            public async Task 最初のシートをアニメーションなしで表示する_指定したシートだけが画面全体に表示される()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                var home = container.Sheets["home"];
                var enterAnimation = AddAnimation(home, home.AnimationContainer.EnterAnimations);
                var rect = (RectTransform)home.transform;
                rect.anchoredPosition = Vector2.left * 100f;

                await TransitionWaiter.WaitAsync(container.ShowAsync("home", playAnimation: false));

                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Sheets["details"].gameObject.activeInHierarchy, Is.False);
                Assert.That(enterAnimation.SetupCalled, Is.False);
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero));
            }

            [Test]
            public async Task アニメーションの開始前に失敗する_両方のシートを遷移前の状態に戻して例外を返す()
            {
                const string failingEvent = "details.WillEnter";
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.ShowAsync("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var homeCanvasGroup = home.GetComponent<CanvasGroup>();
                homeCanvasGroup.alpha = 0.5f;
                var receiver = AddRecordingReceiver(container, failingEvent);
                var homeListener = new RecordingSheetLifecycleEvent(receiver.EventLog, "home")
                {
                    FailingEvent = failingEvent
                };
                var detailsListener = new RecordingSheetLifecycleEvent(receiver.EventLog, "details")
                {
                    FailingEvent = failingEvent
                };
                home.AddLifecycleEvent(homeListener);
                details.AddLifecycleEvent(detailsListener);

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.ShowAsync("details", playAnimation: true));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "home", "details" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(homeCanvasGroup.alpha, Is.EqualTo(0.5f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(details.gameObject.activeSelf, Is.False);
                Assert.That(details.IsTransitioning, Is.False);
                Assert.That(details.TransitionAnimationType, Is.Null);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);

                receiver.FailingEvent = null;
                homeListener.FailingEvent = null;
                detailsListener.FailingEvent = null;
                await TransitionWaiter.WaitAsync(container.ShowAsync("details", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));
            }

            [Test]
            public async Task 表示中のシートを指定する_再表示を拒否する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.ShowAsync("home", playAnimation: false));

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.ShowByResourceKeyAsync("home", playAnimation: false));

                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.True);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
            }
        }

        public sealed class HideAsync : SheetContainerTest
        {
            [Test]
            public async Task WillExitが未完了_退場準備を待って設定に従って非表示にし登録を維持する()
            {
                const bool playAnimation = false;
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.ShowAsync("home", playAnimation: false));
                var home = container.Sheets["home"];
                var exit = AddAnimation(home, home.AnimationContainer.ExitAnimations);
                var eventLog = new List<string>();
                var willExit = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home")
                {
                    WillExitCompletion = willExit.Task
                });

                var transition = container.HideAsync(playAnimation).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("home.WillExit"), "WillExit to start");
                await Awaitable.NextFrameAsync();

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(home.TransitionAnimationType, Is.EqualTo(SheetTransitionAnimationType.Exit));
                Assert.That(exit.SetupCalled, Is.False);
                Assert.That(transition.IsCompleted, Is.False);

                willExit.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(exit.SetupCalled, Is.EqualTo(playAnimation));
                Assert.That(exit.LastTime, Is.EqualTo(playAnimation ? exit.Duration : 0f));
                Assert.That(exit.PartnerRectTransform, Is.Null);
                Assert.That(eventLog, Is.EqualTo(new[] { "home.WillExit", "home.DidExit" }));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.ActiveSheet, Is.Null);
                Assert.That(container.Sheets["home"], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.False);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task 表示中のシートがない_遷移を始めず非表示を拒否する()
            {
                var container = CreateContainer();

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.HideAsync(playAnimation: false));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.Null);
            }
        }

        public sealed class CallbackReceiver : SheetContainerTest
        {
            [Test]
            public async Task 表示を切り替えて非表示にする_入退場の前後でアクティブシートの更新前に通知する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingSheetCallbackReceiver>();
                receiver.ObservedContainer = container;
                container.AddCallbackReceiver(receiver);
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(receiver.EventLog, "home"));
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(receiver.EventLog, "details"));

                await TransitionWaiter.WaitAsync(container.ShowAsync("home", playAnimation: false));
                await TransitionWaiter.WaitAsync(container.ShowAsync("details", playAnimation: false));
                await TransitionWaiter.WaitAsync(container.HideAsync(playAnimation: false));

                Assert.That(receiver.EventLog, Is.EqualTo(new[]
                {
                    "BeforeShow", "home.WillEnter", "home.WillEnterCompleted", "home.DidEnter", "AfterShow",
                    "BeforeShow", "home.WillExit", "details.WillEnter", "details.WillEnterCompleted",
                    "home.DidExit", "details.DidEnter", "AfterShow",
                    "BeforeHide", "details.WillExit", "details.DidExit", "AfterHide"
                }));
                Assert.That(receiver.Calls, Is.EqualTo(new[]
                {
                    ("BeforeShow", home, (RuntimeSheet)null),
                    ("AfterShow", home, (RuntimeSheet)null),
                    ("BeforeShow", details, home),
                    ("AfterShow", details, home),
                    ("BeforeHide", (RuntimeSheet)null, details),
                    ("AfterHide", (RuntimeSheet)null, details)
                }));
                Assert.That(receiver.StatesAtCallback, Is.EqualTo(new[]
                {
                    ((string)null, (RuntimeSheet)null, true), ((string)null, (RuntimeSheet)null, true),
                    ("home", home, true), ("home", home, true),
                    ("details", details, true), ("details", details, true)
                }));
            }
        }

        public sealed class UnregisterAllAsync : SheetContainerTest
        {
            [Test]
            public async Task Cleanupを保留している_完了を待ってから全シートを解放する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.ShowAsync("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var homeObject = home.gameObject;
                var detailsObject = details.gameObject;
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "details")
                {
                    CleanupCompletion = cleanup.Task
                });
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = false;
                    var unregistration = container.UnregisterAllAsync().AsTask();
                    await Awaitable.NextFrameAsync();

                    Assert.That(eventLog, Does.Contain("details.Cleanup"));
                    Assert.That(unregistration.IsCompleted, Is.False);
                    Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
                    Assert.That(container.Sheets, Is.Empty);
                    Assert.That(container.ActiveSheetId, Is.Null);
                    Assert.That(container.ActiveSheet, Is.Null);
                    Assert.That(homeObject != null && detailsObject != null, Is.True);

                    cleanup.SetResult(true);
                    await TransitionWaiter.WaitAsync(unregistration);
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                    cleanup.TrySetResult(true);
                }

                Assert.That(eventLog, Is.EquivalentTo(new[] { "home.Cleanup", "details.Cleanup" }));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null && detailsObject == null,
                    "both unregistered sheet GameObjects to be destroyed");
                await TransitionWaiter.WaitForFailureAsync<ArgumentException>(
                    () => container.ShowByResourceKeyAsync("home", playAnimation: false));
            }
        }

        private static FieldInfo SerializedField<T>(string name)
        {
            return typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(typeof(T).FullName, name);
        }

        private SheetContainer CreateContainer(string containerName = null,
            Action<SheetContainer> configureBeforeAwake = null)
        {
            var nameField = SerializedField<SheetContainer>("_name");
            return _scene.CreateContainer<SheetContainer>(container =>
            {
                nameField.SetValue(container, containerName ?? Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
                configureBeforeAwake?.Invoke(container);
            });
        }

        private async Task RegisterSheetsAsync(SheetContainer container, params string[] resourceKeys)
        {
            foreach (var resourceKey in resourceKeys)
            {
                _scene.CreatePrefab(resourceKey);
                await TransitionWaiter.WaitAsync(container.RegisterAsync(resourceKey,
                    sheetId: resourceKey));
            }
        }

        private static async Task<Exception> WaitForExceptionAsync(Awaitable<string> registration)
        {
            Exception registrationException = null;
            await TransitionWaiter.WaitAsync(ObserveFailureAsync());
            Assert.That(registrationException, Is.Not.Null, "The registration finished without an exception.");
            return registrationException;

            async Awaitable ObserveFailureAsync()
            {
                try
                {
                    await registration;
                }
                catch (Exception exception)
                {
                    registrationException = exception;
                }
            }
        }

        // Returns whether the container is in transition at the moment when the caller receives the exception.
        private static async Task<(Exception exception, bool isInTransition)> WaitForExceptionAsync(
            SheetContainer container, Awaitable transition)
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

        private static async Task DestroyContainerAsync(SheetContainer container)
        {
            Object.Destroy(container.gameObject);
            await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");
        }

        private RecordingSheetCallbackReceiver AddRecordingReceiver(SheetContainer container, string failingEvent)
        {
            var receiver = _scene.Canvas.gameObject.AddComponent<RecordingSheetCallbackReceiver>();
            receiver.FailingEvent = failingEvent;
            container.AddCallbackReceiver(receiver);
            return receiver;
        }

        private static RecordingTransitionAnimation AddAnimation(RuntimeSheet sheet,
            List<SheetTransitionAnimationContainer.TransitionAnimation> animations)
        {
            var animation = sheet.gameObject.AddComponent<RecordingTransitionAnimation>();
            animations.Add(new SheetTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.MonoBehaviour,
                AnimationBehaviour = animation
            });
            return animation;
        }
    }
}
