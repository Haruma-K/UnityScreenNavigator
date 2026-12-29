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
using UnityScreenNavigator.Tests.Shared;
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

        public sealed class Register : SheetContainerTest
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

                var registration = container.Register("home", sheetId: "initial", onLoad: loaded =>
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
            public async Task ジェネリック版でIDを省略する_ロード完了後に指定型のシートを生成してIDを返す()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var loadedSheets = new List<(string sheetId, TestSheet sheet)>();

                _scene.AssetLoader.CompletesImmediately = false;
                var registration = container.Register<TestSheet>("home", onLoad: loadedSheets.Add).AsTask();
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(registration.IsCompleted, Is.False);

                _scene.AssetLoader.CompleteLoad("home");
                await TransitionWaiter.WaitAsync(registration);

                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                Assert.That(loadedSheets, Has.Count.EqualTo(1));
                var (sheetId, home) = loadedSheets[0];
                Assert.That(Guid.TryParse(sheetId, out _), Is.True);
                Assert.That(registration.Result, Is.EqualTo(sheetId));
                Assert.That(container.Sheets[sheetId], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.False);
                Assert.That(home.EventLog, Is.EqualTo(new[] { "sheet.Initialize" }));
            }

            [Test]
            public async Task 異なるキーの登録を並行して始める_後から始めた登録だけ先に完了できる()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home").AddComponent<RuntimeSheet>().Identifier = "home";
                _scene.CreatePrefab("details").AddComponent<RuntimeSheet>().Identifier = "details";
                var loadedHome = new List<(string sheetId, RuntimeSheet sheet)>();
                var loadedDetails = new List<(string sheetId, RuntimeSheet sheet)>();

                _scene.AssetLoader.CompletesImmediately = false;
                var homeRegistration = container.Register("home", sheetId: "first", onLoad: loadedHome.Add).AsTask();
                var detailsRegistration = container.Register("details", sheetId: "second", onLoad: loadedDetails.Add)
                    .AsTask();
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.LoadCount("details"), Is.EqualTo(1));

                _scene.AssetLoader.CompleteLoad("details");
                await TransitionWaiter.WaitAsync(detailsRegistration);

                Assert.That(homeRegistration.IsCompleted, Is.False);
                Assert.That(loadedHome, Is.Empty);
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "second" }));
                var details = container.Sheets["second"];
                Assert.That(details.Identifier, Is.EqualTo("details"));
                Assert.That(detailsRegistration.Result, Is.EqualTo("second"));
                Assert.That(loadedDetails, Is.EqualTo(new[] { ("second", details) }));

                _scene.AssetLoader.CompleteLoad("home");
                await TransitionWaiter.WaitAsync(homeRegistration);

                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "first", "second" }));
                Assert.That(container.Sheets["second"], Is.SameAs(details));
                var home = container.Sheets["first"];
                Assert.That(home.Identifier, Is.EqualTo("home"));
                Assert.That(homeRegistration.Result, Is.EqualTo("first"));
                Assert.That(loadedHome, Is.EqualTo(new[] { ("first", home) }));
                Assert.That(loadedDetails, Has.Count.EqualTo(1));
            }

            [Test]
            public async Task Type版でプレハブにない型を指定する_指定型のシート自身にライフサイクルを通知する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");

                await TransitionWaiter.WaitAsync(container.Register(typeof(TestSheet), "home",
                    sheetId: "initial"));
                Assert.That(container.Sheets["initial"], Is.TypeOf<TestSheet>());
                var home = (TestSheet)container.Sheets["initial"];
                await TransitionWaiter.WaitAsync(container.Show("initial", playAnimation: false));
                await TransitionWaiter.WaitAsync(container.Hide(playAnimation: false));

                Assert.That(home.EventLog, Is.EqualTo(new[]
                {
                    "sheet.Initialize", "sheet.WillEnter", "sheet.DidEnter", "sheet.WillExit", "sheet.DidExit"
                }));
            }

            [Test]
            public async Task Initializeが未完了_シートを辞書に追加してから初期化の完了を待つ()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home").SetActive(true);
                var eventLog = new List<string>();
                var initialize = new TaskCompletionSource<bool>();
                var listener = new RecordingSheetLifecycleEvent(eventLog, "home")
                {
                    InitializeCompletion = initialize.Task
                };

                var registration = container.Register("home", sheetId: "home",
                    onLoad: loaded => loaded.sheet.AddLifecycleEvent(listener)).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("home.Initialize"),
                    "Initialize to start");
                await Awaitable.NextFrameAsync();
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Sheets["home"].gameObject.activeInHierarchy, Is.False);
                Assert.That(registration.IsCompleted, Is.False);

                initialize.SetResult(true);
                await TransitionWaiter.WaitAsync(registration);
                Assert.That(registration.Result, Is.EqualTo("home"));
            }

            [Test]
            public async Task ロードに失敗する_例外を返し同じIDで再び登録できる()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var loadedSheets = new List<(string sheetId, RuntimeSheet sheet)>();
                var loadException = new TimeoutException("Load failed.");

                _scene.AssetLoader.CompletesImmediately = false;
                LogAssert.Expect(LogType.Exception, "TimeoutException: Load failed.");
                var registration = container.Register("home", sheetId: "home", onLoad: loadedSheets.Add);
                _scene.AssetLoader.FailLoad("home", loadException);
                var exception = await WaitForExceptionAsync(registration);

                Assert.That(exception, Is.SameAs(loadException));
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(container.Sheets, Is.Empty);

                _scene.AssetLoader.CompletesImmediately = true;
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "home" }));
            }

            [Test]
            public async Task シートでない型を指定する_生成したオブジェクトを残さずアセットを解放する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");

                await TransitionWaiter.WaitForFailureAsync<InvalidCastException>(
                    async () => await container.Register(typeof(CanvasGroup), "home"));
                await TransitionWaiter.WaitUntilAsync(() => Object
                    .FindObjectsByType<CanvasGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .All(canvasGroup => canvasGroup.name != "home(Clone)"), "the instantiated object to be destroyed");

                Assert.That(container.Sheets, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 登録済みのIDを指定する_既存のシートを保持したままロード前に拒否する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                var home = container.Sheets["home"];
                _scene.CreatePrefab("details");

                await TransitionWaiter.WaitForFailureAsync<ArgumentException>(
                    async () => await container.Register("details", sheetId: "home"));

                Assert.That(_scene.AssetLoader.LoadCount("details"), Is.Zero);
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(container.Sheets["home"], Is.SameAs(home));
                await TransitionWaiter.WaitAsync(container.ShowByResourceKey("home", playAnimation: false));
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task ロード中の登録と同じIDを指定する_後の登録をロード前に拒否し先の登録を完了する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home").AddComponent<RuntimeSheet>().Identifier = "home";
                _scene.CreatePrefab("details");
                _scene.AssetLoader.CompletesImmediately = false;
                var homeRegistration = container.Register("home", sheetId: "shared").AsTask();

                LogAssert.Expect(LogType.Exception, new Regex(nameof(ArgumentException)));
                var exception = await WaitForExceptionAsync(
                    container.Register("details", sheetId: "shared"));
                Assert.That(exception, Is.TypeOf<ArgumentException>());
                Assert.That(exception.Message, Does.StartWith("The sheet with id 'shared' already exists."));
                Assert.That(_scene.AssetLoader.LoadCount("details"), Is.Zero);

                _scene.AssetLoader.CompleteLoad("home");
                await TransitionWaiter.WaitAsync(homeRegistration);

                Assert.That(homeRegistration.Result, Is.EqualTo("shared"));
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "shared" }));
                Assert.That(container.Sheets["shared"].Identifier, Is.EqualTo("home"));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task 初期化前のonLoadが失敗する_Cleanupを呼ばずに登録を取り消して破棄する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var eventLog = new List<string>();
                GameObject homeObject = null;

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: OnLoad failed.");
                var exception = await WaitForExceptionAsync(container.Register("home", onLoad: loaded =>
                {
                    homeObject = loaded.sheet.gameObject;
                    loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
                    throw new InvalidOperationException("OnLoad failed.");
                }));

                Assert.That(exception.Message, Is.EqualTo("OnLoad failed."));
                Assert.That(eventLog, Is.Empty);
                Assert.That(container.Sheets, Is.Empty);
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the new sheet to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task Initializeの待機中にシートが破棄される_登録を取り消してIDを再利用できる()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var initialize = new AwaitableCompletionSource();
                var registration = container.Register("home", sheetId: "home", onLoad: loaded =>
                    loaded.sheet.AddLifecycleEvent(initialize: () => initialize.Awaitable));

                Object.DestroyImmediate(container.Sheets["home"].gameObject);
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                initialize.SetResult();
                var exception = await WaitForExceptionAsync(registration);

                Assert.That(exception, Is.TypeOf<OperationCanceledException>());
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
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
                var exception = await WaitForExceptionAsync(container.Register("home", onLoad: loaded =>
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
                    container.ShowByResourceKey("home", playAnimation: false));
                Assert.That(showException, Is.TypeOf<ArgumentException>());
                Assert.That(((ArgumentException)showException).ParamName, Is.EqualTo("resourceKey"));

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the new sheet to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 失敗したシートのCleanupも失敗する_Cleanupの例外はログに出し元の例外を返して破棄する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var eventLog = new List<string>();
                GameObject homeObject = null;

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: cleanup.Cleanup failed.");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: initialize.Initialize failed.");
                var exception = await WaitForExceptionAsync(container.Register("home", onLoad: loaded =>
                {
                    homeObject = loaded.sheet.gameObject;
                    loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "initialize")
                    {
                        FailingEvent = "initialize.Initialize"
                    });
                    loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "cleanup")
                    {
                        FailingEvent = "cleanup.Cleanup"
                    });
                }));

                Assert.That(exception.Message, Is.EqualTo("initialize.Initialize failed."));
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the new sheet to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task Initializeの待機中に表示したシートの初期化が失敗する_表示中のシートがない状態に戻す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "details");
                _scene.CreatePrefab("home");
                var initialize = new TaskCompletionSource<bool>();
                var cleanup = new TaskCompletionSource<bool>();
                var registration = container.Register("home", sheetId: "home", onLoad: loaded =>
                    loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(new List<string>(), "home")
                    {
                        InitializeCompletion = initialize.Task,
                        CleanupCompletion = cleanup.Task
                    }));
                var home = container.Sheets["home"];
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Initialize failed.");
                initialize.SetException(new InvalidOperationException("Initialize failed."));
                await WaitForExceptionAsync(registration);

                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.ActiveSheet, Is.Null);
                Assert.That(home.gameObject.activeSelf, Is.False);
                await TransitionWaiter.WaitAsync(container.Show("details", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => home == null, "the new sheet to be destroyed");
            }

            [Test]
            public async Task Initializeの待機中に全登録を解除する_Cleanup後に次の優先度の初期化を始めない()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var initialize = new AwaitableCompletionSource();
                var eventLog = new List<string>();
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                settings.CallCleanupWhenDestroy = true;
                try
                {
                    var registration = container.Register("home", sheetId: "home", onLoad: loaded =>
                    {
                        loaded.sheet.AddLifecycleEvent(initialize: () => initialize.Awaitable);
                        loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"), priority: 1);
                    }).AsTask();
                    var sheet = container.Sheets["home"];

                    container.UnregisterAll();
                    await TransitionWaiter.WaitUntilAsync(() => sheet == null, "the unregistered sheet to be destroyed");
                    LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                    initialize.SetResult();
                    await TransitionWaiter.WaitUntilAsync(() => registration.IsCompleted, "registration to be canceled");

                    Assert.That(registration.IsCanceled, Is.True);
                    Assert.That(eventLog, Is.EqualTo(new[] { "home.Cleanup" }));
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }
            }

            [Test]
            public async Task Initializeの待機中に表示したシートがDidEnterで破棄される_登録をキャンセルしCleanupの完了後に解放する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var initialize = new TaskCompletionSource<bool>();
                var cleanup = new TaskCompletionSource<bool>();
                var cleanupStarted = false;
                var registration = RegisterWithInitializeCompletion(container, "home", "home", initialize.Task);
                var home = container.Sheets["home"];
                home.AddLifecycleEvent(onDidEnter: () => Object.DestroyImmediate(home.gameObject));
                home.AddLifecycleEvent(onCleanup: async () =>
                {
                    cleanupStarted = true;
                    await cleanup.Task;
                });

                try
                {
                    await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                    Assert.That(cleanupStarted, Is.True);

                    LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                    initialize.SetResult(true);
                    var exception = await WaitForExceptionAsync(registration);

                    Assert.That(exception, Is.TypeOf<OperationCanceledException>());
                    Assert.That(container.Sheets, Is.Empty);
                    Assert.That(container.ActiveSheetId, Is.Null);
                    Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);
                }
                finally
                {
                    cleanup.SetResult(true);
                }

                await TransitionWaiter.WaitUntilAsync(() => _scene.AssetLoader.ReleaseCount("home") > 0,
                    "the sheet asset to be released");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 退場アニメーション中に破棄された入場シートのInitializeが完了する_登録がキャンセルされる()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var exitAnimation =
                    AddAnimation<ControlledSheetAnimation>(home, home.AnimationContainer.ExitAnimations, null);
                _scene.CreatePrefab("details");
                var initialize = new TaskCompletionSource<bool>();
                var registration = RegisterWithInitializeCompletion(container, "details", "details", initialize.Task);
                var details = container.Sheets["details"];
                var enterAnimation = AddAnimation(details, details.AnimationContainer.EnterAnimations);

                var show = container.Show("details", playAnimation: true);
                try
                {
                    await TransitionWaiter.WaitUntilAsync(() => enterAnimation.LastTime == enterAnimation.Duration,
                        "the sheet to finish its enter animation");
                    Object.DestroyImmediate(details.gameObject);

                    LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                    initialize.SetResult(true);
                    var exception = await WaitForExceptionAsync(registration);

                    Assert.That(exception, Is.TypeOf<OperationCanceledException>());
                    Assert.That(container.Sheets.ContainsKey("details"), Is.False);
                }
                finally
                {
                    exitAnimation.CompleteOnNextUpdate();
                }

                await TransitionWaiter.WaitAsync(show);
            }

            [Test]
            public async Task 同じキーの2つの登録が開始順に失敗する_登録済みのシートをキーで表示できる()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "profile");
                var secondInitialize = new TaskCompletionSource<bool>();
                var thirdInitialize = new TaskCompletionSource<bool>();
                var second = RegisterWithInitializeCompletion(container, "profile", "second", secondInitialize.Task);
                var third = RegisterWithInitializeCompletion(container, "profile", "third", thirdInitialize.Task);

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Second failed.");
                secondInitialize.SetException(new InvalidOperationException("Second failed."));
                await WaitForExceptionAsync(second);
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Third failed.");
                thirdInitialize.SetException(new InvalidOperationException("Third failed."));
                await WaitForExceptionAsync(third);

                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "profile" }));
                await TransitionWaiter.WaitAsync(container.ShowByResourceKey("profile", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("profile"));
                Assert.That(_scene.AssetLoader.ReleaseCount("profile"), Is.EqualTo(2));
            }

            [Test]
            public async Task 同じキーの後の登録が完了してから失敗する_後から登録したシートをキーで表示できる()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("profile");
                var firstInitialize = new TaskCompletionSource<bool>();
                var first = RegisterWithInitializeCompletion(container, "profile", "first", firstInitialize.Task);
                await TransitionWaiter.WaitAsync(container.Register("profile", sheetId: "second"));

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: First failed.");
                firstInitialize.SetException(new InvalidOperationException("First failed."));
                await WaitForExceptionAsync(first);

                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "second" }));
                await TransitionWaiter.WaitAsync(container.ShowByResourceKey("profile", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("second"));
                Assert.That(_scene.AssetLoader.ReleaseCount("profile"), Is.EqualTo(1));
            }

            [Test]
            public async Task ロード中にコンテナを破棄する_ロードをキャンセルしてシートを生成しない()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var loadedSheets = new List<(string sheetId, RuntimeSheet sheet)>();
                _scene.AssetLoader.CompletesImmediately = false;
                var registration = container.Register("home", onLoad: loadedSheets.Add);

                await DestroyContainerAsync(container);
                var exception = await WaitForExceptionAsync(registration);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(_scene.AssetLoader.PendingLoadCount("home"), Is.Zero);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task キャンセルに応じないロード中にコンテナを破棄する_完了を待たず終了し遅れて届いたアセットを解放する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var loadedSheets = new List<(string sheetId, RuntimeSheet sheet)>();
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                var registration = container.Register("home", onLoad: loadedSheets.Add);

                await DestroyContainerAsync(container);
                var exception = await WaitForExceptionAsync(registration);
                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());

                _scene.AssetLoader.CompleteLoad("home");
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task ロード中にコンテナを破棄する_キャンセルを受けた呼び出し元は破棄されたコンテナを取得できない()
            {
                var containerName = Guid.NewGuid().ToString();
                var container = CreateContainer(containerName);
                _scene.CreatePrefab("home");
                _scene.AssetLoader.CompletesImmediately = false;
                var foundContainer = container;
                var instancesContainDestroyedContainer = true;
                var registration = FindContainerAfterCancellationAsync();

                await DestroyContainerAsync(container);
                await TransitionWaiter.WaitAsync(registration);

                Assert.That(ReferenceEquals(foundContainer, null), Is.True);
                Assert.That(instancesContainDestroyedContainer, Is.False);

                async Awaitable FindContainerAfterCancellationAsync()
                {
                    try
                    {
                        await container.Register("home");
                    }
                    catch (OperationCanceledException)
                    {
                        foundContainer = SheetContainer.Find(containerName);
                        instancesContainDestroyedContainer =
                            SheetContainer.Instances.Any(instance => ReferenceEquals(instance, container));
                    }
                }
            }

            [Test]
            public async Task Initializeの待機中にコンテナを破棄する_待機の完了を待たず全アセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                _scene.CreatePrefab("details");
                var initialize = new TaskCompletionSource<bool>();
                var registration = RegisterWithInitializeCompletion(container, "details", "details", initialize.Task);

                await DestroyContainerAsync(container);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));

                initialize.SetResult(true);
                var exception = await WaitForExceptionAsync(registration);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task Initializeの待機中にコンテナのコンポーネントだけを破棄する_シートを残さずキャンセルを返す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                _scene.CreatePrefab("details");
                var containerTransform = container.transform;
                var initialize = new TaskCompletionSource<bool>();
                var registration = RegisterWithInitializeCompletion(container, "details", "details", initialize.Task);
                Object.Destroy(container);
                await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");

                initialize.SetResult(true);
                var exception = await WaitForExceptionAsync(registration);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                await TransitionWaiter.WaitUntilAsync(() => containerTransform.childCount == 0,
                    "all the sheets to be destroyed");
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task Initializeがコンテナの破棄後に失敗する_Initializeの例外を含むキャンセルを返す()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var initialize = new TaskCompletionSource<bool>();
                var registration = RegisterWithInitializeCompletion(container, "home", "home", initialize.Task);
                await DestroyContainerAsync(container);

                var initializeException = new InvalidOperationException("Initialize failed after destroy.");
                initialize.SetException(initializeException);
                var exception = await WaitForExceptionAsync(registration);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.SameAs(initializeException));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task コンテナの破棄による後始末の中でInitializeが完了する_登録を完了せず全アセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                _scene.CreatePrefab("details");
                var initialize = new TaskCompletionSource<bool>();
                var registration = RegisterWithInitializeCompletion(container, "details", "details", initialize.Task);
                // The registration resumes synchronously in OnDestroy, where the container is not yet equal to null.
                container.Sheets["home"].AddLifecycleEvent(onCleanup: () =>
                {
                    initialize.SetResult(true);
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

                var exception = await WaitForExceptionAsync(registration);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task リソースキーがnull_ロード前に登録を拒否する()
            {
                var container = CreateContainer();

                await TransitionWaiter.WaitForFailureAsync<ArgumentNullException>(
                    async () => await container.Register(resourceKey: null));

                Assert.That(container.Sheets, Is.Empty);
                Assert.That(container.IsInTransition, Is.False);
            }

            [Test]
            public async Task 描画順を指定する_RenderingOrderの昇順で同じ値は登録順に並べる()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("front").AddComponent<RuntimeSheet>().RenderingOrder = 10;
                _scene.CreatePrefab("back").AddComponent<RuntimeSheet>().RenderingOrder = -1;
                _scene.CreatePrefab("middle").AddComponent<RuntimeSheet>().RenderingOrder = -1;

                await TransitionWaiter.WaitAsync(container.Register("front", sheetId: "front"));
                await TransitionWaiter.WaitAsync(container.Register("back", sheetId: "back"));
                await TransitionWaiter.WaitAsync(container.Register("middle", sheetId: "middle"));

                Assert.That(container.Sheets["back"].transform.GetSiblingIndex(), Is.Zero);
                Assert.That(container.Sheets["middle"].transform.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(container.Sheets["front"].transform.GetSiblingIndex(), Is.EqualTo(2));
            }

            [TestCase(0, 5, 3)]
            [TestCase(1, 1, 2)]
            [TestCase(2, 10, 3)]
            [TestCase(2, 1, 1)]
            public async Task 画面以外の子がある_既存の子の順序を保って描画順に追加する(
                int nonScreenIndex, int renderingOrder, int expectedSiblingIndex)
            {
                var container = CreateContainer();
                _scene.CreatePrefab("back").AddComponent<RuntimeSheet>().RenderingOrder = 0;
                _scene.CreatePrefab("front").AddComponent<RuntimeSheet>().RenderingOrder = 5;
                _scene.CreatePrefab("new-sheet").AddComponent<RuntimeSheet>().RenderingOrder = renderingOrder;
                await TransitionWaiter.WaitAsync(container.Register("back", sheetId: "back"));
                await TransitionWaiter.WaitAsync(container.Register("front", sheetId: "front"));
                var nonScreen = new GameObject("Non-screen child", typeof(RectTransform)).transform;
                nonScreen.SetParent(container.transform, false);
                nonScreen.SetSiblingIndex(nonScreenIndex);

                await TransitionWaiter.WaitAsync(container.Register("new-sheet", sheetId: "new-sheet"));

                var expectedChildren = new List<Transform>
                {
                    container.Sheets["back"].transform, container.Sheets["front"].transform
                };
                expectedChildren.Insert(nonScreenIndex, nonScreen);
                expectedChildren.Insert(expectedSiblingIndex, container.Sheets["new-sheet"].transform);
                Assert.That(container.transform.Cast<Transform>().Select(child => child.gameObject),
                    Is.EqualTo(expectedChildren.Select(child => child.gameObject)));
            }
        }

        public sealed class Show : SheetContainerTest
        {
            private static readonly bool[] ControlAllContainers = { false, true };
            private static readonly SheetTransitionAnimationType[] FirstCompletedAnimations =
            {
                SheetTransitionAnimationType.Enter, SheetTransitionAnimationType.Exit
            };
            private static readonly string[] EventsBeforeCommit =
            {
                "BeforeShow", "home.WillExit", "details.WillEnter"
            };
            private static readonly string[] EventsAfterCommit = { "home.DidExit", "details.DidEnter", "AfterShow" };
            private static readonly bool[] ContainerDestructionScopes = { false, true };
            private static readonly bool[] ResumeTimings = { false, true };

            [Test]
            public async Task 最初のシートをアニメーションなしで表示する_指定したシートだけが画面全体に表示される()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                var home = container.Sheets["home"];
                var enterAnimation = AddAnimation(home, home.AnimationContainer.EnterAnimations);
                var rect = (RectTransform)home.transform;
                rect.anchoredPosition = Vector2.left * 100f;

                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));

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
            public async Task 別のシートから元のシートに戻る_初期化済みのインスタンスを再表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                await TransitionWaiter.WaitAsync(container.Register<TestSheet>("home",
                    sheetId: "home"));
                await RegisterSheetsAsync(container, "details");
                var home = (TestSheet)container.Sheets["home"];
                var details = container.Sheets["details"];
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                await TransitionWaiter.WaitAsync(container.Show("details", playAnimation: false));
                Assert.That(home.gameObject.activeInHierarchy, Is.False);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.Zero);

                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));

                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(home.EventLog, Is.EqualTo(new[]
                {
                    "sheet.Initialize", "sheet.WillEnter", "sheet.DidEnter", "sheet.WillExit", "sheet.DidExit",
                    "sheet.WillEnter", "sheet.DidEnter"
                }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(details.gameObject.activeInHierarchy, Is.False);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.LoadCount("details"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task 切り替え先に応じたアニメーションがある_入退場を並行再生して両方の完了後に通知する(
                [ValueSource(nameof(FirstCompletedAnimations))] SheetTransitionAnimationType firstCompleted)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var outgoing = container.Sheets["home"];
                var incoming = container.Sheets["details"];
                outgoing.Identifier = "old";
                incoming.Identifier = "new";
                var exitAnimations = outgoing.AnimationContainer.ExitAnimations;
                var enterAnimations = incoming.AnimationContainer.EnterAnimations;
                var unmatchedExit = AddAnimation<RecordingTransitionAnimation>(outgoing, exitAnimations, "^old$");
                var unmatchedEnter = AddAnimation<RecordingTransitionAnimation>(incoming, enterAnimations, "^new$");
                var exit = AddAnimation<ControlledSheetAnimation>(outgoing, exitAnimations, "^new$");
                var enter = AddAnimation<ControlledSheetAnimation>(incoming, enterAnimations, "^old$");
                var exitProgress = new List<float>();
                var enterProgress = new List<float>();
                outgoing.TransitionAnimationProgressChanged += exitProgress.Add;
                incoming.TransitionAnimationProgressChanged += enterProgress.Add;
                var animationLog = new List<string>();
                outgoing.AddLifecycleEvent(onDidExit: () => animationLog.Add("DidExit"));
                incoming.AddLifecycleEvent(onDidEnter: () => animationLog.Add("DidEnter"));
                container.AddCallbackReceiver(onAfterShow: _ => animationLog.Add("AfterShow"));
                exit.SetupPerformed += () => animationLog.Add("Exit.Setup");
                exit.Completed += () => animationLog.Add("Exit.Completed");
                enter.SetupPerformed += () => animationLog.Add("Enter.Setup");
                enter.Completed += () =>
                {
                    animationLog.Add("Enter.Completed");
                    enter.RectTransform.anchoredPosition = Vector2.right * 100f;
                };

                var transition = container.Show("details", playAnimation: true).AsTask();
                await TransitionWaiter.WaitUntilAsync(
                    () => exitProgress.Any(p => p > 0f && p < 1f) && enterProgress.Any(p => p > 0f && p < 1f),
                    "both animations to report playback progress");

                Assert.That(animationLog, Is.EqualTo(new[] { "Exit.Setup", "Enter.Setup" }));
                Assert.That(unmatchedExit.SetupCalled, Is.False);
                Assert.That(unmatchedEnter.SetupCalled, Is.False);
                Assert.That(exit.PartnerRectTransform, Is.SameAs(incoming.transform));
                Assert.That(enter.PartnerRectTransform, Is.SameAs(outgoing.transform));
                Assert.That(outgoing.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(incoming.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(outgoing.TransitionAnimationProgress, Is.EqualTo(exitProgress.Last()));
                Assert.That(incoming.TransitionAnimationProgress, Is.EqualTo(enterProgress.Last()));

                var (firstAnimation, secondAnimation, firstSheet) = firstCompleted == SheetTransitionAnimationType.Enter
                    ? (enter, exit, incoming)
                    : (exit, enter, outgoing);
                firstAnimation.CompleteOnNextUpdate();
                await TransitionWaiter.WaitUntilAsync(() => firstSheet.TransitionAnimationProgress == 1f,
                    "the first sheet to finish playback");
                await Awaitable.NextFrameAsync();

                Assert.That(animationLog, Is.EqualTo(new[]
                {
                    "Exit.Setup", "Enter.Setup", $"{firstCompleted}.Completed"
                }));
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsCompleted, Is.False);

                secondAnimation.CompleteOnNextUpdate();
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(animationLog.Skip(2).Take(2),
                    Is.EquivalentTo(new[] { "Exit.Completed", "Enter.Completed" }));
                Assert.That(animationLog.Skip(4), Is.EqualTo(new[] { "DidExit", "DidEnter", "AfterShow" }));
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));
                Assert.That(container.ActiveSheet, Is.SameAs(incoming));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Sheets["home"], Is.SameAs(outgoing));
                Assert.That(outgoing.gameObject.activeInHierarchy, Is.False);
                Assert.That(outgoing.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(incoming.gameObject.activeInHierarchy, Is.True);
                Assert.That(incoming.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(enter.RectTransform.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(enter.RectTransform.offsetMax, Is.EqualTo(Vector2.zero));

                Assert.That(exitProgress.First(), Is.Zero);
                Assert.That(exitProgress.Last(), Is.EqualTo(1f));
                Assert.That(enterProgress.Count, Is.GreaterThan(2));
                Assert.That(enterProgress.First(), Is.Zero);
                Assert.That(enterProgress.Last(), Is.EqualTo(1f));
            }

            [Test]
            public async Task 個別のアニメーションがない_設定の入退場アニメーションを適用する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var settings = UnityScreenNavigatorSettings.Instance;
                var enterField = SerializedField<UnityScreenNavigatorSettings>("_sheetEnterAnimation");
                var exitField = SerializedField<UnityScreenNavigatorSettings>("_sheetExitAnimation");
                var previousEnterAnimation = enterField.GetValue(settings);
                var previousExitAnimation = exitField.GetValue(settings);
                var enterAnimation = SimpleTransitionAnimationObject.CreateInstance(duration: 0.05f, afterAlpha: 0.75f);
                var exitScale = Vector3.one * 0.5f;
                var exitAnimation = SimpleTransitionAnimationObject.CreateInstance(duration: 0.05f, afterScale: exitScale);
                try
                {
                    enterField.SetValue(settings, enterAnimation);
                    exitField.SetValue(settings, exitAnimation);
                    await TransitionWaiter.WaitAsync(container.Show("details", playAnimation: true));
                }
                finally
                {
                    enterField.SetValue(settings, previousEnterAnimation);
                    exitField.SetValue(settings, previousExitAnimation);
                    Object.Destroy(enterAnimation);
                    Object.Destroy(exitAnimation);
                }

                Assert.That(container.Sheets["details"].GetComponent<CanvasGroup>().alpha, Is.EqualTo(0.75f));
                Assert.That(container.Sheets["home"].transform.localScale, Is.EqualTo(exitScale));
            }

            [Test]
            public async Task 入退場アニメーションが失敗する_両方のシートに最終状態を適用してすべての例外を返す(
                [ValueSource(typeof(FailingTransitionAnimation), nameof(FailingTransitionAnimation.FailurePoints))]
                TransitionAnimationFailurePoint failurePoint)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                AddAnimation<FailingTransitionAnimation>(home, home.AnimationContainer.ExitAnimations, null)
                    .FailurePoint = failurePoint;
                AddAnimation<FailingTransitionAnimation>(details, details.AnimationContainer.EnterAnimations, null)
                    .FailurePoint = failurePoint;

                LogAssert.Expect(LogType.Exception, new Regex("failed."));
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.Show("details", playAnimation: true));

                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EqualTo(new[] { $"{failurePoint} failed.", $"{failurePoint} failed." }));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));
                Assert.That(details.gameObject.activeInHierarchy, Is.True);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                var detailsRect = (RectTransform)details.transform;
                Assert.That(detailsRect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(detailsRect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(detailsRect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(detailsRect.offsetMax, Is.EqualTo(Vector2.zero));
                Assert.That(detailsRect.localScale, Is.EqualTo(Vector3.one));
                Assert.That(details.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(details.IsTransitioning, Is.False);
                Assert.That(details.TransitionAnimationType, Is.Null);
                Assert.That(home.gameObject.activeSelf, Is.False);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);

                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
            }

            [Test]
            public async Task アニメーションの開始前に失敗する_両方のシートを遷移前の状態に戻して例外を返す(
                [ValueSource(nameof(EventsBeforeCommit))] string failingEvent)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var homeCanvasGroup = home.GetComponent<CanvasGroup>();
                var homeRect = (RectTransform)home.transform;
                homeCanvasGroup.alpha = 0.5f;
                homeRect.anchoredPosition = Vector2.left * 100f;
                homeRect.localScale = Vector3.one * 2f;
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
                    container.Show("details", playAnimation: true));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "home", "details" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(homeCanvasGroup.alpha, Is.EqualTo(0.5f));
                Assert.That(homeRect.anchoredPosition, Is.EqualTo(Vector2.left * 100f));
                Assert.That(homeRect.localScale, Is.EqualTo(Vector3.one * 2f));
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
                await TransitionWaiter.WaitAsync(container.Show("details", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));
            }

            [Test]
            public async Task 退場シートの複数の処理と入場シートの処理が失敗する_すべての例外を入れ子にせずまとめて返す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var eventLog = new List<string>();
                foreach (var listenerName in new[] { "first", "second" })
                    container.Sheets["home"].AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, listenerName)
                    {
                        FailingEvent = $"{listenerName}.WillExit"
                    });
                container.Sheets["details"].AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "details")
                {
                    FailingEvent = "details.WillEnter"
                });

                LogAssert.Expect(LogType.Exception, new Regex("failed."));
                var (exception, _) = await WaitForExceptionAsync(container,
                    container.Show("details", playAnimation: false));

                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EquivalentTo(new[]
                    {
                        "first.WillExit failed.", "second.WillExit failed.", "details.WillEnter failed."
                    }));
            }

            [Test]
            public async Task 入場アニメーション中にシートコンポーネントが破棄される_登録と所有リソースを解放する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                var home = container.Sheets["home"];
                var homeObject = home.gameObject;
                var enterAnimation =
                    AddAnimation<ControlledSheetAnimation>(home, home.AnimationContainer.EnterAnimations, null);

                var show = container.Show("home", playAnimation: true);
                try
                {
                    await TransitionWaiter.WaitUntilAsync(() => home.TransitionAnimationProgress > 0f,
                        "the sheet enter animation to advance");
                    Object.DestroyImmediate(home);
                }
                finally
                {
                    enterAnimation.CompleteOnNextUpdate();
                }

                await TransitionWaiter.WaitAsync(show);

                Assert.That(container.Sheets, Is.Empty);
                Assert.That(container.ActiveSheetId, Is.Null);
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the sheet GameObject to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.Expect(LogType.Exception, new Regex("^ArgumentException:"));
                var (exception, _) = await WaitForExceptionAsync(container,
                    container.ShowByResourceKey("home", playAnimation: false));
                Assert.That(exception, Is.TypeOf<ArgumentException>());
                Assert.That(((ArgumentException)exception).ParamName, Is.EqualTo("resourceKey"));
            }

            [Test]
            public async Task WillEnterの待機中に入場するシートが破棄される_退場するシートを遷移前の状態に戻して例外を返す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var willEnter = HoldWillEnter(details);
                var transition = container.Show("details", playAnimation: false);

                Object.DestroyImmediate(details.gameObject);
                LogAssert.Expect(LogType.Exception, new Regex(nameof(InvalidOperationException)));
                willEnter.SetResult(true);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(isInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.IsTransitioning, Is.False);
            }

            [Test]
            public async Task WillEnterの待機中に退場するシートコンポーネントが破棄される_退場側の登録と所有リソースを解放する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var homeObject = home.gameObject;
                var details = container.Sheets["details"];
                var willEnter = HoldWillEnter(details);
                var transition = container.Show("details", playAnimation: false);

                Object.DestroyImmediate(home);
                willEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "details" }));
                Assert.That(container.ActiveSheet, Is.SameAs(details));
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null,
                    "the exiting sheet GameObject to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task InitializeとWillEnterの待機中にシートコンポーネントが破棄される_Cleanupの完了後に一度だけ解放する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var initialize = new AwaitableCompletionSource();
                var willEnter = new AwaitableCompletionSource();
                var cleanup = new AwaitableCompletionSource();
                var cleanupCount = 0;
                var registration = container.Register("home", sheetId: "home", onLoad: loaded =>
                    loaded.sheet.AddLifecycleEvent(initialize: () => initialize.Awaitable,
                        onWillEnter: () => willEnter.Awaitable, onCleanup: () =>
                        {
                            cleanupCount++;
                            return cleanup.Awaitable;
                        }));
                var home = container.Sheets["home"];
                var homeObject = home.gameObject;
                var show = container.Show("home", playAnimation: false);

                try
                {
                    Object.DestroyImmediate(home);
                    LogAssert.Expect(LogType.Exception, new Regex(nameof(InvalidOperationException)));
                    willEnter.SetResult();
                    var (showException, _) = await WaitForExceptionAsync(container, show);
                    Assert.That(showException, Is.TypeOf<InvalidOperationException>());
                    Assert.That(cleanupCount, Is.EqualTo(1));
                    Assert.That(container.Sheets, Is.Empty);
                    Assert.That(container.ActiveSheetId, Is.Null);

                    await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
                    var replacement = container.Sheets["home"];

                    LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                    initialize.SetResult();
                    var registrationException = await WaitForExceptionAsync(registration);

                    Assert.That(registrationException, Is.TypeOf<OperationCanceledException>());
                    Assert.That(container.Sheets["home"], Is.SameAs(replacement));
                    Assert.That(homeObject != null && !homeObject.activeSelf, Is.True);
                    Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);
                }
                finally
                {
                    cleanup.SetResult();
                }

                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the sheet GameObject to be destroyed");
                Assert.That(cleanupCount, Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task アニメーションの終了後に失敗する_新しいシートへの切り替えを確定して例外を返す(
                [ValueSource(nameof(EventsAfterCommit))] string failingEvent)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var receiver = AddRecordingReceiver(container, failingEvent);
                var eventLog = receiver.EventLog;
                container.AddCallbackReceiver(onAfterShow: _ => eventLog.Add("NextReceiver.AfterShow"));
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home") { FailingEvent = failingEvent });
                details.AddLifecycleEvent(
                    new RecordingSheetLifecycleEvent(eventLog, "details") { FailingEvent = failingEvent });

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.Show("details", playAnimation: false));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));
                Assert.That(details.gameObject.activeInHierarchy, Is.True);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(details.IsTransitioning, Is.False);
                Assert.That(details.TransitionAnimationType, Is.Null);
                Assert.That(home.gameObject.activeSelf, Is.False);
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(eventLog.SkipWhile(loggedEvent => loggedEvent != "home.DidExit"), Is.EqualTo(new[]
                {
                    "home.DidExit", "details.DidEnter", "AfterShow", "NextReceiver.AfterShow"
                }));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task WillExitが未完了_WillEnterを並行して始めて退場準備の完了後に表示を切り替える()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var exitAnimation = AddAnimation(home, home.AnimationContainer.ExitAnimations);
                var enterAnimation = AddAnimation(details, details.AnimationContainer.EnterAnimations);
                var homeRect = (RectTransform)home.transform;
                var detailsRect = (RectTransform)details.transform;
                homeRect.anchorMax = Vector2.zero;
                detailsRect.anchorMin = Vector2.one;
                home.GetComponent<CanvasGroup>().alpha = 0.5f;
                var exitProgress = new List<float>();
                var enterProgress = new List<float>();
                home.TransitionAnimationProgressChanged += exitProgress.Add;
                details.TransitionAnimationProgressChanged += enterProgress.Add;
                var eventLog = new List<string>();
                var willExit = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home")
                {
                    WillExitCompletion = willExit.Task
                });
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "details"));

                var show = container.Show("details", playAnimation: false);
                bool? showCompletedAtAfterShow = null;
                container.AddCallbackReceiver(onAfterShow: _ => showCompletedAtAfterShow = show.IsCompleted);
                (string activeId, bool inTransition) stateOnCompletion = default;
                var transition = CaptureStateOnCompletionAsync().AsTask();

                async Awaitable CaptureStateOnCompletionAsync()
                {
                    await show;
                    stateOnCompletion = (container.ActiveSheetId, container.IsInTransition);
                }

                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("details.WillEnterCompleted"),
                    "WillEnter to finish while WillExit is pending");
                await Awaitable.NextFrameAsync();

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "home.WillExit", "details.WillEnter", "details.WillEnterCompleted"
                }));
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsCompleted, Is.False);
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(homeRect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(homeRect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(homeRect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(homeRect.offsetMax, Is.EqualTo(Vector2.zero));
                Assert.That(details.gameObject.activeInHierarchy, Is.True);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(detailsRect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(detailsRect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(detailsRect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(detailsRect.offsetMax, Is.EqualTo(Vector2.zero));
                Assert.That(home.IsTransitioning, Is.True);
                Assert.That(home.TransitionAnimationType, Is.EqualTo(SheetTransitionAnimationType.Exit));
                Assert.That(home.TransitionAnimationProgress, Is.Zero);
                Assert.That(details.IsTransitioning, Is.True);
                Assert.That(details.TransitionAnimationType, Is.EqualTo(SheetTransitionAnimationType.Enter));
                Assert.That(details.TransitionAnimationProgress, Is.Zero);

                willExit.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(showCompletedAtAfterShow, Is.False);
                Assert.That(stateOnCompletion, Is.EqualTo(("details", false)));
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));
                Assert.That(container.ActiveSheet, Is.SameAs(details));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(exitAnimation.SetupCalled, Is.False);
                Assert.That(enterAnimation.SetupCalled, Is.False);
                Assert.That(home.gameObject.activeInHierarchy, Is.False);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(details.gameObject.activeInHierarchy, Is.True);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(exitProgress, Is.EqualTo(new[] { 0f, 1f }));
                Assert.That(details.IsTransitioning, Is.False);
                Assert.That(details.TransitionAnimationType, Is.Null);
                Assert.That(details.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(enterProgress, Is.EqualTo(new[] { 0f, 1f }));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task WillEnterが未完了_入場準備が終わるまで退場も入場も始めない()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var exit = AddAnimation(home, home.AnimationContainer.ExitAnimations);
                var enter = AddAnimation(details, details.AnimationContainer.EnterAnimations);
                var eventLog = new List<string>();
                var willEnter = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "details")
                {
                    WillEnterCompletion = willEnter.Task
                });
                exit.SetupPerformed += () => eventLog.Add("Exit.Setup");
                enter.SetupPerformed += () => eventLog.Add("Enter.Setup");

                var transition = container.Show("details", playAnimation: true).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("details.WillEnter"),
                    "WillEnter to start");
                await Awaitable.NextFrameAsync();

                Assert.That(eventLog, Is.EqualTo(new[] { "home.WillExit", "details.WillEnter" }));
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(exit.SetupCalled, Is.False);
                Assert.That(enter.SetupCalled, Is.False);
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsCompleted, Is.False);

                willEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(eventLog.Skip(2), Is.EqualTo(new[]
                {
                    "details.WillEnterCompleted", "Exit.Setup", "Enter.Setup", "home.DidExit", "details.DidEnter"
                }));
                Assert.That(exit.LastTime, Is.EqualTo(exit.Duration));
                Assert.That(enter.LastTime, Is.EqualTo(enter.Duration));
                Assert.That(container.ActiveSheet, Is.SameAs(details));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(home.gameObject.activeInHierarchy, Is.False);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
            }

            [Test]
            public async Task 同じpriorityのWillEnterが登録と逆順に完了する_全員の完了後に次のpriorityと表示を進める()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                _scene.CreatePrefab("details");
                await TransitionWaiter.WaitAsync(container.Register<TestSheet>("details",
                    sheetId: "details"));
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var details = (TestSheet)container.Sheets["details"];
                var eventLog = details.EventLog;
                eventLog.Clear();
                var firstCompletion = new TaskCompletionSource<bool>();
                var secondCompletion = new TaskCompletionSource<bool>();
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "later"), priority: 1);
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "first")
                {
                    WillEnterCompletion = firstCompletion.Task
                }, priority: -1);
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "second")
                {
                    WillEnterCompletion = secondCompletion.Task
                }, priority: -1);

                var transition = container.Show("details", playAnimation: false).AsTask();
                await TransitionWaiter.WaitUntilAsync(
                    () => eventLog.Contains("first.WillEnter") && eventLog.Contains("second.WillEnter"),
                    "both listeners with the lower priority to start");

                secondCompletion.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("second.WillEnterCompleted"),
                    "the second lifecycle listener to finish");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "first.WillEnter", "second.WillEnter", "second.WillEnterCompleted"
                }));
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsCompleted, Is.False);

                eventLog.Clear();
                firstCompletion.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                var remainingPreparation = new[]
                {
                    "first.WillEnterCompleted", "sheet.WillEnter", "later.WillEnter", "later.WillEnterCompleted"
                };
                Assert.That(eventLog.Take(remainingPreparation.Length), Is.EqualTo(remainingPreparation));
                Assert.That(eventLog.Skip(remainingPreparation.Length), Is.EquivalentTo(new[]
                {
                    "sheet.DidEnter", "first.DidEnter", "second.DidEnter", "later.DidEnter"
                }));
                Assert.That(container.ActiveSheet, Is.SameAs(details));
            }

            [Test]
            public async Task 遷移中_設定で指定した範囲の操作を完了まで禁止する(
                [ValueSource(nameof(ControlAllContainers))] bool controlAllContainers)
            {
                var container = CreateContainer();
                var other = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                var willEnter = HoldWillEnter(container.Sheets["home"]);
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = controlAllContainers;

                    var transition = container.Show("home", playAnimation: false);
                    Assert.That(container.IsInTransition, Is.True);
                    Assert.That(container.GetComponent<CanvasGroup>().interactable, Is.False);
                    Assert.That(other.GetComponent<CanvasGroup>().interactable, Is.EqualTo(!controlAllContainers));

                    willEnter.SetResult(true);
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
                await RegisterSheetsAsync(container, "home");
                var willEnter = HoldWillEnter(container.Sheets["home"]);
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = false;
                    var transition = container.Show("home", playAnimation: false);

                    Assert.That(container.IsInTransition, Is.True);
                    Assert.That(container.Interactable, Is.EqualTo(!interactable));
                    Assert.That(canvasGroup.interactable, Is.False);
                    container.Interactable = interactable;
                    Assert.That(container.Interactable, Is.EqualTo(interactable));
                    Assert.That(canvasGroup.interactable, Is.False);

                    willEnter.SetResult(true);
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
            public async Task 遷移中_ShowとHideを拒否しRegisterは受け付ける()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var willEnter = HoldWillEnter(container.Sheets["details"]);

                var transition = container.Show("details", playAnimation: false);
                await RegisterSheetsAsync(container, "extra");
                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Show("extra", playAnimation: false));
                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Hide(playAnimation: false));

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "home", "details", "extra" }));

                willEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));
                await TransitionWaiter.WaitAsync(container.Show("extra", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("extra"));
            }

            [Test]
            public async Task 未登録のIDを指定する_遷移を始めず表示中のシートを維持する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));

                LogAssert.Expect(LogType.Exception, new Regex("^ArgumentException:"));
                var (exception, _) = await WaitForExceptionAsync(container,
                    container.Show("missing", playAnimation: false));

                Assert.That(exception, Is.TypeOf<ArgumentException>());
                Assert.That(((ArgumentException)exception).ParamName, Is.EqualTo("sheetId"));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheet, Is.SameAs(container.Sheets["home"]));
                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task 表示中のIDを指定する_再表示を拒否する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Show("home", playAnimation: false));

                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.True);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
            }

            [Test]
            public async Task WillEnterの待機中に全シートの登録を解除する_表示中のシートがない状態で遷移を終える(
                [ValueSource(nameof(ResumeTimings))] bool resumesAfterDestroy)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                var home = container.Sheets["home"];
                var willEnter = HoldWillEnter(home);
                var transition = container.Show("home", playAnimation: false);

                container.UnregisterAll();
                await WaitForResumeTimingAsync(home, resumesAfterDestroy);
                willEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.ActiveSheet, Is.Null);
                Assert.That(container.IsInTransition, Is.False);
                await RegisterSheetsAsync(container, "details");
                await TransitionWaiter.WaitAsync(container.Show("details", playAnimation: false));
                Assert.That(container.ActiveSheet, Is.SameAs(container.Sheets["details"]));
            }

            [Test]
            public async Task WillEnterの待機中に全シートが破棄される_AfterShowにnullを渡す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var willEnter = HoldWillEnter(details);
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingSheetCallbackReceiver>();
                container.AddCallbackReceiver(receiver);
                var transition = container.Show("details", playAnimation: false);

                container.UnregisterAll();
                await TransitionWaiter.WaitUntilAsync(() => home == null && details == null,
                    "both sheets to be destroyed");
                willEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                var afterShowCalls = receiver.Calls.Where(call => call.eventName == "AfterShow").ToArray();
                Assert.That(afterShowCalls, Has.Length.EqualTo(1));
                Assert.That(ReferenceEquals(afterShowCalls[0].enterSheet, null), Is.True);
                Assert.That(ReferenceEquals(afterShowCalls[0].exitSheet, null), Is.True);
            }

            [Test]
            public async Task WillEnterの待機中に同じIDで別のシートを登録し直す_新しいシートを表示中とみなさない(
                [ValueSource(nameof(ResumeTimings))] bool resumesAfterDestroy)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                var oldHome = container.Sheets["home"];
                var willEnter = HoldWillEnter(oldHome);
                var transition = container.Show("home", playAnimation: false);

                container.UnregisterAll();
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
                await WaitForResumeTimingAsync(oldHome, resumesAfterDestroy);
                willEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.ActiveSheetId, Is.Null);
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                Assert.That(container.ActiveSheet, Is.SameAs(container.Sheets["home"]));
                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task WillEnterの待機中に入場するシートのInitializeが失敗する_表示中のシートがない状態で遷移を終える(
                [ValueSource(nameof(ResumeTimings))] bool resumesAfterDestroy)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "details");
                _scene.CreatePrefab("home");
                var initialize = new TaskCompletionSource<bool>();
                var registration = RegisterWithInitializeCompletion(container, "home", "home", initialize.Task);
                var home = container.Sheets["home"];
                var willEnter = HoldWillEnter(home);
                var transition = container.Show("home", playAnimation: false);

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Initialize failed.");
                initialize.SetException(new InvalidOperationException("Initialize failed."));
                await WaitForExceptionAsync(registration);
                await WaitForResumeTimingAsync(home, resumesAfterDestroy);
                willEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.ActiveSheet, Is.Null);
                Assert.That(container.IsInTransition, Is.False);
                await TransitionWaiter.WaitAsync(container.Show("details", playAnimation: false));
                Assert.That(container.ActiveSheet, Is.SameAs(container.Sheets["details"]));
            }

            [Test]
            public async Task 別のシートの表示中にWillEnterを待つシートのInitializeが失敗する_表示中だったシートを退場させて遷移を終える(
                [ValueSource(nameof(ResumeTimings))] bool resumesAfterDestroy)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "details");
                await TransitionWaiter.WaitAsync(container.Show("details", playAnimation: false));
                var details = container.Sheets["details"];
                var exitAnimation = AddAnimation(details, details.AnimationContainer.ExitAnimations);
                _scene.CreatePrefab("home");
                var initialize = new TaskCompletionSource<bool>();
                var registration = RegisterWithInitializeCompletion(container, "home", "home", initialize.Task);
                var home = container.Sheets["home"];
                var willEnter = HoldWillEnter(home);
                var transition = container.Show("home", playAnimation: true);

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Initialize failed.");
                initialize.SetException(new InvalidOperationException("Initialize failed."));
                await WaitForExceptionAsync(registration);
                await WaitForResumeTimingAsync(home, resumesAfterDestroy);
                willEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(exitAnimation.LastTime, Is.EqualTo(exitAnimation.Duration));
                Assert.That(details.gameObject.activeSelf, Is.False);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(details.IsTransitioning, Is.False);
            }

            [Test]
            public async Task 退場の再生中に入場済みのシートを破棄する_登録を解除して遷移を終える()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("panel");
                await TransitionWaiter.WaitAsync(container.Register("panel", sheetId: "first"));
                await TransitionWaiter.WaitAsync(container.Register("panel", sheetId: "next"));
                await TransitionWaiter.WaitAsync(container.Show("first", playAnimation: false));
                var first = container.Sheets["first"];
                var next = container.Sheets["next"];
                GameObject notifiedSheetObject = null;
                next.AddLifecycleEvent(onDidEnter: () => notifiedSheetObject = next.gameObject);
                var exitAnimation =
                    AddAnimation<ControlledSheetAnimation>(first, first.AnimationContainer.ExitAnimations, null);
                var enterAnimation = AddAnimation(next, next.AnimationContainer.EnterAnimations);

                var show = container.Show("next", playAnimation: true);
                try
                {
                    await TransitionWaiter.WaitUntilAsync(() => enterAnimation.LastTime == enterAnimation.Duration,
                        "the sheet to finish its enter animation");
                    Object.Destroy(next.gameObject);
                    await TransitionWaiter.WaitUntilAsync(() => next == null, "the entering sheet to be destroyed");
                }
                finally
                {
                    exitAnimation.CompleteOnNextUpdate();
                }
                await TransitionWaiter.WaitAsync(show);

                Assert.That(notifiedSheetObject, Is.Null);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "first" }));
                Assert.That(_scene.AssetLoader.ReleaseCount("panel"), Is.EqualTo(1));
                await TransitionWaiter.WaitAsync(container.ShowByResourceKey("panel", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("first"));
            }

            [Test]
            public async Task アニメーション再生中に全シートの登録を解除する_表示中のシートがない状態で遷移を終える()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var exitAnimation =
                    AddAnimation<ControlledSheetAnimation>(home, home.AnimationContainer.ExitAnimations, null);
                var enterAnimation =
                    AddAnimation<ControlledSheetAnimation>(details, details.AnimationContainer.EnterAnimations, null);
                var transition = container.Show("details", playAnimation: true);
                await TransitionWaiter.WaitUntilAsync(
                    () => home.TransitionAnimationProgress > 0f && details.TransitionAnimationProgress > 0f,
                    "both animations to report playback progress");

                container.UnregisterAll();
                await TransitionWaiter.WaitUntilAsync(() => home == null && details == null,
                    "both sheets to be destroyed");
                exitAnimation.CompleteOnNextUpdate();
                enterAnimation.CompleteOnNextUpdate();
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.IsInTransition, Is.False);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 表示中だったIDで別のシートを登録し直した後にWillEnterが失敗する_新しいシートを表示中とみなさずに遷移を終える()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var willEnter = HoldWillEnter(container.Sheets["details"]);
                var transition = container.Show("details", playAnimation: false);

                container.UnregisterAll();
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
                willEnter.SetException(new InvalidOperationException("WillEnter failed."));
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.Null);
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                Assert.That(container.ActiveSheet, Is.SameAs(container.Sheets["home"]));
            }

            [Test]
            public async Task 退場するシートの登録が取り消された後にWillEnterが失敗する_退場するシートを再び表示しない()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "details");
                _scene.CreatePrefab("home");
                var initialize = new TaskCompletionSource<bool>();
                var cleanup = new TaskCompletionSource<bool>();
                var registration = RegisterWithInitializeCompletion(container, "home", "home", initialize.Task);
                var home = container.Sheets["home"];
                home.AddLifecycleEvent(onCleanup: async () => await cleanup.Task);
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var willEnter = HoldWillEnter(container.Sheets["details"]);
                var transition = container.Show("details", playAnimation: false);
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Initialize failed.");
                initialize.SetException(new InvalidOperationException("Initialize failed."));
                await WaitForExceptionAsync(registration);

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: WillEnter failed.");
                willEnter.SetException(new InvalidOperationException("WillEnter failed."));
                await WaitForExceptionAsync(container, transition);

                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(home.gameObject.activeSelf, Is.False);

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => home == null, "the failed sheet to be destroyed");
            }

            [Test]
            public async Task DidEnterで全シートの登録を解除する_表示中のシートがない状態で遷移を終える()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                var home = container.Sheets["home"];
                var laterListenerCalled = false;
                home.AddLifecycleEvent(onDidEnter: container.UnregisterAll);
                home.AddLifecycleEvent(onDidEnter: () => laterListenerCalled = true);

                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                Assert.That(laterListenerCalled, Is.False);
                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.ActiveSheet, Is.Null);
                Assert.That(container.IsInTransition, Is.False);
            }

            [Test]
            public async Task WillEnterの待機中にコンテナを破棄する_シートを残さずキャンセルを返す(
                [ValueSource(nameof(ContainerDestructionScopes))] bool destroysOnlyComponent)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var eventLog = new List<string>();
                var willEnter = new TaskCompletionSource<bool>();
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "details")
                {
                    WillEnterCompletion = willEnter.Task
                });
                var transition = container.Show("details", playAnimation: false);
                await DestroyContainerAsync(container, destroysOnlyComponent);

                willEnter.SetResult(true);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(isInTransition, Is.False);
                Assert.That(eventLog, Does.Not.Contain("details.DidEnter"));
                await TransitionWaiter.WaitUntilAsync(() => home == null && details == null,
                    "both sheets to be destroyed");
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task コンテナの破棄による後始末の中でWillEnterが完了する_遷移を確定せずキャンセルを返す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                var eventLog = new List<string>();
                var willEnter = new TaskCompletionSource<bool>();
                container.Sheets["details"].AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "details")
                {
                    WillEnterCompletion = willEnter.Task
                });
                // The transition resumes synchronously in OnDestroy, where the container is not yet equal to null.
                container.Sheets["home"].AddLifecycleEvent(onCleanup: () =>
                {
                    willEnter.SetResult(true);
                    return AwaitableUtility.Completed();
                });
                var transition = container.Show("details", playAnimation: false);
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
                Assert.That(eventLog, Does.Not.Contain("details.DidEnter"));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 入場アニメーションがコンテナの破棄後に失敗する_アニメーションの例外を含むキャンセルを返す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                var home = container.Sheets["home"];
                var eventLog = new List<string>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
                var animationException = new InvalidOperationException("Animation failed after destroy.");
                AddAnimation(home, home.AnimationContainer.EnterAnimations).SetupPerformed += () =>
                {
                    Object.DestroyImmediate(container.gameObject);
                    throw animationException;
                };

                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.Show("home", playAnimation: true));

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.SameAs(animationException));
                Assert.That(isInTransition, Is.False);
                Assert.That(eventLog, Does.Not.Contain("home.DidEnter"));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            private static TaskCompletionSource<bool> HoldWillEnter(RuntimeSheet sheet)
            {
                var willEnter = new TaskCompletionSource<bool>();
                sheet.AddLifecycleEvent(onWillEnter: async () => await willEnter.Task);
                return willEnter;
            }
        }

        public sealed class ShowByResourceKey : SheetContainerTest
        {
            [Test]
            public async Task WillEnterの待機中に同じキーの最後のシートが破棄される_前に登録したシートを表示できる()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("profile");
                await TransitionWaiter.WaitAsync(container.Register("profile", sheetId: "first"));
                await TransitionWaiter.WaitAsync(container.Register("profile", sheetId: "last"));
                var last = container.Sheets["last"];
                var willEnter = new AwaitableCompletionSource();
                last.AddLifecycleEvent(onWillEnter: () => willEnter.Awaitable);
                var transition = container.ShowByResourceKey("profile", playAnimation: false);

                Object.DestroyImmediate(last.gameObject);
                LogAssert.Expect(LogType.Exception, new Regex(nameof(InvalidOperationException)));
                willEnter.SetResult();
                var (exception, _) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(container.Sheets.Keys, Is.EqualTo(new[] { "first" }));
                Assert.That(_scene.AssetLoader.ReleaseCount("profile"), Is.EqualTo(1));
                await TransitionWaiter.WaitAsync(container.ShowByResourceKey("profile", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("first"));
                await TransitionWaiter.WaitAsync(container.Register("profile", sheetId: "last"));
            }

            [Test]
            public async Task 同じキーで複数登録する_最後に登録したシートへ切り替える()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("profile");
                var first = container.Register("profile").AsTask();
                await TransitionWaiter.WaitAsync(first);
                var second = container.Register("profile").AsTask();
                await TransitionWaiter.WaitAsync(second);
                var firstId = first.Result;
                var secondId = second.Result;
                Assert.That(secondId, Is.Not.EqualTo(firstId));
                await TransitionWaiter.WaitAsync(container.Show(firstId, playAnimation: false));
                var outgoing = container.Sheets[firstId];
                var incoming = container.Sheets[secondId];
                var enter = AddAnimation(incoming, incoming.AnimationContainer.EnterAnimations);

                await TransitionWaiter.WaitAsync(container.ShowByResourceKey("profile", playAnimation: false));

                Assert.That(container.ActiveSheetId, Is.EqualTo(secondId));
                Assert.That(container.ActiveSheet, Is.SameAs(incoming));
                Assert.That(container.Sheets[firstId], Is.SameAs(outgoing));
                Assert.That(outgoing.gameObject.activeInHierarchy, Is.False);
                Assert.That(incoming.gameObject.activeInHierarchy, Is.True);
                Assert.That(enter.SetupCalled, Is.False);
                Assert.That(_scene.AssetLoader.LoadCount("profile"), Is.EqualTo(2));
            }

            [Test]
            public async Task 非表示にしたシートのキーを指定する_相手なしで入場アニメーションを再生して再表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "initial"));
                var home = container.Sheets["initial"];
                await TransitionWaiter.WaitAsync(container.Show("initial", playAnimation: false));
                await TransitionWaiter.WaitAsync(container.Hide(playAnimation: false));
                var enter = AddAnimation(home, home.AnimationContainer.EnterAnimations);

                await TransitionWaiter.WaitAsync(container.ShowByResourceKey("home", playAnimation: true));

                Assert.That(container.ActiveSheetId, Is.EqualTo("initial"));
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(enter.SetupCalled, Is.True);
                Assert.That(enter.LastTime, Is.EqualTo(enter.Duration));
                Assert.That(enter.PartnerRectTransform, Is.Null);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task 未登録のキーを指定する_遷移を始めず例外を返す()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "initial"));

                LogAssert.Expect(LogType.Exception, new Regex("^ArgumentException:"));
                var (exception, _) = await WaitForExceptionAsync(container,
                    container.ShowByResourceKey("initial", playAnimation: false));

                Assert.That(exception, Is.TypeOf<ArgumentException>());
                Assert.That(((ArgumentException)exception).ParamName, Is.EqualTo("resourceKey"));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.Null);
            }

            [Test]
            public async Task 表示中のキーを指定する_再表示を拒否する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.ShowByResourceKey("home", playAnimation: false));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task アニメーションの開始前に失敗する_表示中のシートを維持して例外を返す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                container.Sheets["details"].AddLifecycleEvent(
                    new RecordingSheetLifecycleEvent(new List<string>(), "details") { FailingEvent = "details.WillEnter" });

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: details.WillEnter failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.ShowByResourceKey("details", playAnimation: false));

                Assert.That(exception.Message, Is.EqualTo("details.WillEnter failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
            }

            [Test]
            public async Task アニメーションの終了後に失敗する_新しいシートへの切り替えを確定して例外を返す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                container.Sheets["details"].AddLifecycleEvent(
                    new RecordingSheetLifecycleEvent(new List<string>(), "details") { FailingEvent = "details.DidEnter" });

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: details.DidEnter failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.ShowByResourceKey("details", playAnimation: false));

                Assert.That(exception.Message, Is.EqualTo("details.DidEnter failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));
            }
        }

        public sealed class Hide : SheetContainerTest
        {
            private static readonly bool[] AnimationSettings = { false, true };
            private static readonly string[] HideEvents = { "BeforeHide", "home.WillExit", "home.DidExit", "AfterHide" };
            private static readonly bool[] ContainerDestructionScopes = { false, true };
            private static readonly bool[] ResumeTimings = { false, true };

            [Test]
            public async Task DidExitで全シートの登録を解除する_後続リスナーを呼ばずに遷移を終える()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var laterListenerCalled = false;
                home.AddLifecycleEvent(onDidExit: container.UnregisterAll);
                home.AddLifecycleEvent(onDidExit: () => laterListenerCalled = true, priority: 1);

                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    await TransitionWaiter.WaitAsync(container.Hide(playAnimation: false));
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                Assert.That(laterListenerCalled, Is.False);
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(container.IsInTransition, Is.False);
            }

            [Test]
            public async Task アニメーション付きのShow直後にHideする_Hideの進捗だけを順に通知する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                var home = container.Sheets["home"];
                AddAnimation(home, home.AnimationContainer.EnterAnimations);
                var exitAnimation = AddAnimation<ControlledSheetAnimation>(home, home.AnimationContainer.ExitAnimations,
                    null);
                var willExit = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(new List<string>(), "home")
                {
                    WillExitCompletion = willExit.Task
                });
                var exitProgress = new List<float>();
                float[] exitProgressBeforePlayback = null;
                home.TransitionAnimationProgressChanged += progress =>
                {
                    if (home.TransitionAnimationType == SheetTransitionAnimationType.Exit)
                        exitProgress.Add(progress);
                };

                await TransitionWaiter.WaitAsync(ShowThenHideAsync());

                Assert.That(exitProgressBeforePlayback, Is.EqualTo(new[] { 0f }));
                Assert.That(exitProgress, Is.Ordered);
                Assert.That(exitProgress.Last(), Is.EqualTo(1f));

                async Awaitable ShowThenHideAsync()
                {
                    await container.Show("home", playAnimation: true);
                    var hide = container.Hide(playAnimation: true);
                    await Awaitable.NextFrameAsync();
                    await Awaitable.NextFrameAsync();
                    exitProgressBeforePlayback = exitProgress.ToArray();
                    willExit.SetResult(true);

                    try
                    {
                        await TransitionWaiter.WaitUntilAsync(
                            () => exitProgress.Count(progress => progress > 0f && progress < 1f) >= 3,
                            "the exit animation to report intermediate progress three times");
                    }
                    finally
                    {
                        exitAnimation.CompleteOnNextUpdate();
                    }

                    await hide;
                }
            }

            [Test]
            public async Task WillExitが未完了_退場準備を待って設定に従って非表示にし登録を維持する(
                [ValueSource(nameof(AnimationSettings))] bool playAnimation)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var exit = AddAnimation(home, home.AnimationContainer.ExitAnimations);
                var eventLog = new List<string>();
                var willExit = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home")
                {
                    WillExitCompletion = willExit.Task
                });

                var transition = container.Hide(playAnimation).AsTask();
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
                    () => container.Hide(playAnimation: false));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.Null);
            }

            [Test]
            public async Task いずれかの段階で失敗する_残りの段階を実行して非表示を確定し例外を返す(
                [ValueSource(nameof(HideEvents))] string failingEvent)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var receiver = AddRecordingReceiver(container, failingEvent);
                var eventLog = receiver.EventLog;
                container.AddCallbackReceiver(
                    onBeforeHide: _ => eventLog.Add("NextReceiver.BeforeHide"),
                    onAfterHide: _ => eventLog.Add("NextReceiver.AfterHide"));
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home") { FailingEvent = failingEvent });

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.Hide(playAnimation: false));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "BeforeHide", "NextReceiver.BeforeHide", "home.WillExit", "home.DidExit", "AfterHide",
                    "NextReceiver.AfterHide"
                }));
                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.Sheets["home"], Is.SameAs(home));
                Assert.That(home.gameObject.activeSelf, Is.False);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);

                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
            }

            [Test]
            public async Task 退場アニメーションが失敗する_退場したシートに最終状態を適用して例外を返す(
                [ValueSource(typeof(FailingTransitionAnimation), nameof(FailingTransitionAnimation.FailurePoints))]
                TransitionAnimationFailurePoint failurePoint)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                AddAnimation<FailingTransitionAnimation>(home, home.AnimationContainer.ExitAnimations, null)
                    .FailurePoint = failurePoint;

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failurePoint} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.Hide(playAnimation: true));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failurePoint} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(home.gameObject.activeSelf, Is.False);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
            }

            [Test]
            public async Task WillExitの待機中にシートが破棄される_AfterHideにnullを渡す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var willExit = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(onWillExit: async () => await willExit.Task);
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingSheetCallbackReceiver>();
                container.AddCallbackReceiver(receiver);
                var transition = container.Hide(playAnimation: false);

                container.UnregisterAll();
                await TransitionWaiter.WaitUntilAsync(() => home == null, "the sheet to be destroyed");
                willExit.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                var afterHideCalls = receiver.Calls.Where(call => call.eventName == "AfterHide").ToArray();
                Assert.That(afterHideCalls, Has.Length.EqualTo(1));
                Assert.That(ReferenceEquals(afterHideCalls[0].exitSheet, null), Is.True);
            }

            [Test]
            public async Task WillExitの待機中に同じIDで別のシートを登録し直す_新しいシートを保持して遷移を終える(
                [ValueSource(nameof(ResumeTimings))] bool resumesAfterDestroy)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var oldHome = container.Sheets["home"];
                var willExit = new TaskCompletionSource<bool>();
                oldHome.AddLifecycleEvent(onWillExit: async () => await willExit.Task);
                var transition = container.Hide(playAnimation: false);

                container.UnregisterAll();
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
                var newHome = container.Sheets["home"];
                await WaitForResumeTimingAsync(oldHome, resumesAfterDestroy);
                willExit.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.IsInTransition, Is.False);
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                Assert.That(container.ActiveSheet, Is.SameAs(newHome));
                Assert.That(newHome.gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task アニメーション再生中に全シートの登録を解除する_表示中のシートがない状態で遷移を終える()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var exitAnimation =
                    AddAnimation<ControlledSheetAnimation>(home, home.AnimationContainer.ExitAnimations, null);
                var transition = container.Hide(playAnimation: true);
                await TransitionWaiter.WaitUntilAsync(() => home.TransitionAnimationProgress > 0f,
                    "the exit animation to report playback progress");

                container.UnregisterAll();
                await TransitionWaiter.WaitUntilAsync(() => home == null, "the sheet to be destroyed");
                exitAnimation.CompleteOnNextUpdate();
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.ActiveSheetId, Is.Null);
                Assert.That(container.IsInTransition, Is.False);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task WillExitの待機中にコンテナを破棄する_シートを残さずキャンセルを返す(
                [ValueSource(nameof(ContainerDestructionScopes))] bool destroysOnlyComponent)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var eventLog = new List<string>();
                var willExit = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home")
                {
                    WillExitCompletion = willExit.Task
                });
                var transition = container.Hide(playAnimation: false);
                await DestroyContainerAsync(container, destroysOnlyComponent);

                willExit.SetResult(true);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(isInTransition, Is.False);
                Assert.That(eventLog, Does.Not.Contain("home.DidExit"));
                await TransitionWaiter.WaitUntilAsync(() => home == null, "the sheet to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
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

                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                await TransitionWaiter.WaitAsync(container.Show("details", playAnimation: false));
                await TransitionWaiter.WaitAsync(container.Hide(playAnimation: false));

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

            [Test]
            public async Task Awake前に追加したレシーバー_自動登録され解除後は通知を受けない()
            {
                var container = CreateContainer(configureBeforeAwake: sheetContainer =>
                    sheetContainer.gameObject.AddComponent<RecordingSheetCallbackReceiver>());
                var receiver = container.GetComponent<RecordingSheetCallbackReceiver>();
                await RegisterSheetsAsync(container, "home");

                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                Assert.That(receiver.Calls, Is.EqualTo(new[]
                {
                    ("BeforeShow", home, (RuntimeSheet)null), ("AfterShow", home, (RuntimeSheet)null)
                }));

                container.RemoveCallbackReceiver(receiver);
                receiver.Calls.Clear();
                await TransitionWaiter.WaitAsync(container.Hide(playAnimation: false));
                Assert.That(receiver.Calls, Is.Empty);
            }
        }

        public sealed class UnregisterAll : SheetContainerTest
        {
            [Test]
            public async Task 表示中と非表示のシートがある_後始末の完了を待たずに全シートを解放して登録情報を消す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var homeObject = home.gameObject;
                var detailsObject = details.gameObject;
                var eventLog = new List<string>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "details"));
                var cleanup = new TaskCompletionSource<bool>();
                var releasesAtCleanup = -1;
                details.AddLifecycleEvent(onCleanup: async () =>
                {
                    releasesAtCleanup = _scene.AssetLoader.ReleasedKeys.Count;
                    await cleanup.Task;
                });
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    container.UnregisterAll();

                    Assert.That(eventLog, Is.EquivalentTo(new[] { "home.Cleanup", "details.Cleanup" }));
                    Assert.That(releasesAtCleanup, Is.Zero);
                    Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                    Assert.That(container.Sheets, Is.Empty);
                    Assert.That(container.ActiveSheetId, Is.Null);
                    Assert.That(container.ActiveSheet, Is.Null);
                    Assert.That(home != null && details != null, Is.True);
                    await TransitionWaiter.WaitUntilAsync(() => homeObject == null && detailsObject == null,
                        "both unregistered sheet GameObjects to be destroyed");
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                    cleanup.SetResult(true);
                }
            }

            [Test]
            public async Task Cleanup中に自身のInitializeが完了する_全シートのCleanupを開始してからアセットを解放する()
            {
                var container = CreateContainer();
                var releasesAtCleanupStart = new List<int>();
                var firstRegistration = RegisterInitializingSheet("first");
                var secondRegistration = RegisterInitializingSheet("second");
                Assert.That(firstRegistration.IsCompleted || secondRegistration.IsCompleted, Is.False);
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                    LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                    container.UnregisterAll();
                    await TransitionWaiter.WaitUntilAsync(() => firstRegistration.IsCompleted && secondRegistration.IsCompleted,
                        "both registrations to be canceled");
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                Assert.That(firstRegistration.IsCanceled, Is.True);
                Assert.That(secondRegistration.IsCanceled, Is.True);
                Assert.That(releasesAtCleanupStart, Is.EqualTo(new[] { 0, 0 }));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "first", "second" }));

                Task<string> RegisterInitializingSheet(string key)
                {
                    _scene.CreatePrefab(key);
                    var initialize = new AwaitableCompletionSource();
                    return container.Register(key, sheetId: key, onLoad: loaded =>
                        loaded.sheet.AddLifecycleEvent(initialize: () => initialize.Awaitable, onCleanup: () =>
                        {
                            releasesAtCleanupStart.Add(_scene.AssetLoader.ReleasedKeys.Count);
                            initialize.SetResult();
                            return AwaitableUtility.Completed();
                        })).AsTask();
                }
            }

            [Test]
            public async Task 全シートを解放した後に同じIDで登録する_新しいシートを表示できる()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                var oldHome = container.Sheets["home"];
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));

                container.UnregisterAll();
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
                await TransitionWaiter.WaitAsync(container.ShowByResourceKey("home", playAnimation: false));

                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.ActiveSheet, Is.Not.SameAs(oldHome));
                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task Cleanupが失敗する_例外をログに出して残りのシートも後始末して解放する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home", "details");
                var homeObject = container.Sheets["home"].gameObject;
                var detailsObject = container.Sheets["details"].gameObject;
                var eventLog = new List<string>();
                foreach (var (sheetId, sheet) in container.Sheets)
                    sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, sheetId)
                    {
                        FailingEvent = $"{sheetId}.Cleanup"
                    });
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    LogAssert.Expect(LogType.Exception, "InvalidOperationException: home.Cleanup failed.");
                    LogAssert.Expect(LogType.Exception, "InvalidOperationException: details.Cleanup failed.");
                    container.UnregisterAll();
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                Assert.That(eventLog, Is.EquivalentTo(new[] { "home.Cleanup", "details.Cleanup" }));
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null && detailsObject == null,
                    "both unregistered sheet GameObjects to be destroyed");
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task ロード中の登録がある_ロードをキャンセルして登録を終了する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                _scene.AssetLoader.CompletesImmediately = false;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var registration = container.Register("home", sheetId: "home");

                container.UnregisterAll();
                var exception = await WaitForExceptionAsync(registration);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(_scene.AssetLoader.PendingLoadCount("home"), Is.Zero);
            }

            [Test]
            public async Task キャンセルに応じないロード中の登録がある_その登録を終了し同じIDで始めた新しい登録を維持する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                _scene.CreatePrefab("details").AddComponent<RuntimeSheet>().Identifier = "details";
                var loadedSheets = new List<(string sheetId, RuntimeSheet sheet)>();
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var canceledRegistration = container.Register("home", sheetId: "shared", onLoad: loadedSheets.Add);

                container.UnregisterAll();
                var newRegistration = container.Register("details", sheetId: "shared");
                var exception = await WaitForExceptionAsync(canceledRegistration);
                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());

                _scene.AssetLoader.CompleteLoad("home");
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "home" }));
                // The ID is still reserved by the new registration.
                await TransitionWaiter.WaitForFailureAsync<ArgumentException>(
                    async () => await container.Register("home", sheetId: "shared"));

                _scene.AssetLoader.CompleteLoad("details");
                await TransitionWaiter.WaitAsync(newRegistration);
                Assert.That(container.Sheets["shared"].Identifier, Is.EqualTo("details"));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "home" }));
            }

            [Test]
            public async Task キャンセルを受けた呼び出し元がすぐに同じIDで登録する_新しい登録を保持する()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                _scene.CreatePrefab("details");
                _scene.AssetLoader.CompletesImmediately = false;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var registration = RegisterAgainAfterCancellationAsync();

                _scene.AssetLoader.CompletesImmediately = true;
                container.UnregisterAll();
                await TransitionWaiter.WaitAsync(registration);

                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "details" }));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "home" }));

                async Awaitable RegisterAgainAfterCancellationAsync()
                {
                    try
                    {
                        await container.Register("details", sheetId: "details");
                    }
                    catch (OperationCanceledException)
                    {
                        await container.Register("details", sheetId: "details");
                    }
                }
            }

            [Test]
            public async Task Initializeを待つ登録がある_待たずに解放し同じIDで登録し直したシートを保持する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var initialize = new TaskCompletionSource<bool>();
                var canceledRegistration = RegisterWithInitializeCompletion(container, "home", "home", initialize.Task);
                var canceledSheet = container.Sheets["home"];

                container.UnregisterAll();
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
                var home = container.Sheets["home"];
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                initialize.SetResult(true);
                var exception = await WaitForExceptionAsync(canceledRegistration);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                await TransitionWaiter.WaitUntilAsync(() => canceledSheet == null, "the canceled sheet to be destroyed");
                await TransitionWaiter.WaitAsync(container.ShowByResourceKey("home", playAnimation: false));
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task Awakeの中で呼ぶ_登録をキャンセルして生成したシートを残さない()
            {
                var container = CreateContainer();
                var prefab = _scene.CreatePrefab("home");
                prefab.AddComponent<TestSheet>();
                prefab.AddComponent<PrefabAwakeCallback>();
                prefab.SetActive(true);
                var loadedSheets = new List<(string sheetId, TestSheet sheet)>();
                GameObject instantiatedSheetObject = null;
                List<string> sheetEventLog = null;
                PrefabAwakeCallback.OnAwake = instance =>
                {
                    instantiatedSheetObject = instance;
                    sheetEventLog = instance.GetComponent<TestSheet>().EventLog;
                    container.UnregisterAll();
                };

                try
                {
                    LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                    var exception = await WaitForExceptionAsync(
                        container.Register<TestSheet>("home", onLoad: loadedSheets.Add));

                    Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                    Assert.That(instantiatedSheetObject, Is.Not.Null);
                    Assert.That(instantiatedSheetObject, Is.Not.SameAs(prefab));
                    Assert.That(loadedSheets, Is.Empty);
                    Assert.That(sheetEventLog, Does.Not.Contain("sheet.Initialize"));
                    Assert.That(container.Sheets, Is.Empty);
                    await TransitionWaiter.WaitUntilAsync(() => instantiatedSheetObject == null,
                        "the canceled sheet GameObject to be destroyed");
                    Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                }
                finally
                {
                    PrefabAwakeCallback.OnAwake = null;
                    if (instantiatedSheetObject != null)
                        Object.Destroy(instantiatedSheetObject);
                }
            }

            [Test]
            public async Task onLoadの中で呼ぶ_初期化も後始末もせずに登録をキャンセルして一度だけ解放する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var eventLog = new List<string>();
                Exception exception;
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                    exception = await WaitForExceptionAsync(container.Register("home", onLoad: loaded =>
                    {
                        loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
                        container.UnregisterAll();
                    }));
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(eventLog, Is.Empty);
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 登録に失敗したシートのCleanupを待っている_待たずに一度だけ解放する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var cleanup = new TaskCompletionSource<bool>();
                GameObject homeObject = null;
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: home.Initialize failed.");
                await WaitForExceptionAsync(container.Register("home", onLoad: loaded =>
                {
                    homeObject = loaded.sheet.gameObject;
                    loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(new List<string>(), "home")
                    {
                        FailingEvent = "home.Initialize",
                        CleanupCompletion = cleanup.Task
                    });
                }));

                container.UnregisterAll();
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the failed sheet to be destroyed");

                cleanup.SetResult(true);
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            private sealed class PrefabAwakeCallback : MonoBehaviour
            {
                public static Action<GameObject> OnAwake { get; set; }

                private void Awake()
                {
                    OnAwake?.Invoke(gameObject);
                }
            }
        }

        public sealed class OnDestroy : SheetContainerTest
        {
            private static readonly bool[] CleanupSettings = { false, true };

            [Test]
            public async Task 登録完了後に一度も有効にせず破棄する_登録したシートのアセットを解放する()
            {
                var container = _scene.CreateContainer<SheetContainer>(c => c.AssetLoader = _scene.AssetLoader,
                    activate: false);
                _scene.CreatePrefab("home");
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "home"));
                Assert.That(container.Sheets.ContainsKey("home"), Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);

                await DestroyContainerAsync(container);
                await Awaitable.NextFrameAsync();

                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task シートを保持している_設定に従って後始末し全アセットを解放する(
                [ValueSource(nameof(CleanupSettings))] bool callCleanup)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                _scene.CreatePrefab("details");
                await TransitionWaiter.WaitAsync(container.Register<TestSheet>("details",
                    sheetId: "details"));
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = (TestSheet)container.Sheets["details"];
                var eventLog = details.EventLog;
                eventLog.Clear();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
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

                var expectedEvents = callCleanup ? new[] { "home.Cleanup", "sheet.Cleanup" } : Array.Empty<string>();
                Assert.That(eventLog, Is.EquivalentTo(expectedEvents));
                Assert.That(home == null && details == null, Is.True);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task Cleanupがコンテナの破棄によりキャンセルされる_例外をログに出さずアセットを一度だけ解放する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: home.Initialize failed.");
                await WaitForExceptionAsync(container.Register("home", onLoad: loaded =>
                {
                    loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home")
                    {
                        FailingEvent = "home.Initialize",
                        CleanupCompletion = cleanup.Task
                    });
                }));
                Assert.That(eventLog, Does.Contain("home.Cleanup"));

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
                await RegisterSheetsAsync(container, "home");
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
                await RegisterSheetsAsync(container, "home", "details");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Release failed.");
                await DestroyContainerAsync(container);

                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
            }
        }

        public sealed class Find : SheetContainerTest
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

                Assert.That(SheetContainer.Find(containerName), Is.SameAs(originalContainer));
            }

            [Test]
            public async Task 名前付きコンテナが生存している_破棄されるまで名前で取得できる()
            {
                var containerName = Guid.NewGuid().ToString();
                var container = CreateContainer(containerName);
                Assert.That(SheetContainer.Find(containerName), Is.SameAs(container));
                Assert.That(SheetContainer.Instances, Does.Contain(container));

                Object.Destroy(container.gameObject);
                await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");

                Assert.That(SheetContainer.Find(containerName), Is.Null);
                Assert.That(SheetContainer.Instances.Any(instance => ReferenceEquals(instance, container)),
                    Is.False);
            }
        }

        public sealed class Of : SheetContainerTest
        {
            [Test]
            public async Task 表示中のシートのTransformを指定する_所属するコンテナを返す()
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                var sheetTransform = container.ActiveSheet.transform;

                Assert.That(SheetContainer.Of(sheetTransform), Is.SameAs(container));
                Assert.That(SheetContainer.Of((RectTransform)sheetTransform), Is.SameAs(container));
            }

            [Test]
            public void 同じコンテナ内でキャッシュを使わずに再検索する_所属するコンテナを返す()
            {
                var container = CreateContainer();
                var rectTransform = (RectTransform)new GameObject("Child", typeof(RectTransform)).transform;
                rectTransform.SetParent(container.transform, false);
                Assert.That(SheetContainer.Of(rectTransform, useCache: true), Is.SameAs(container));

                Assert.That(SheetContainer.Of(rectTransform, useCache: false), Is.SameAs(container));
                Assert.That(SheetContainer.Of(rectTransform, useCache: true), Is.SameAs(container));
            }

            [Test]
            public void 別のコンテナへ移動してキャッシュを使わずに再検索する_新しいコンテナを返す()
            {
                var originalContainer = CreateContainer();
                var newContainer = CreateContainer();
                var rectTransform = (RectTransform)new GameObject("Child", typeof(RectTransform)).transform;
                rectTransform.SetParent(originalContainer.transform, false);
                Assert.That(SheetContainer.Of(rectTransform, useCache: true), Is.SameAs(originalContainer));

                rectTransform.SetParent(newContainer.transform, false);

                Assert.That(SheetContainer.Of(rectTransform, useCache: false), Is.SameAs(newContainer));
                Assert.That(SheetContainer.Of(rectTransform, useCache: true), Is.SameAs(newContainer));
            }

            [Test]
            public void コンテナの外へ移動してキャッシュを使わずに再検索する_古いキャッシュを削除する()
            {
                var container = CreateContainer();
                var rectTransform = (RectTransform)new GameObject("Child", typeof(RectTransform)).transform;
                rectTransform.SetParent(container.transform, false);
                Assert.That(SheetContainer.Of(rectTransform, useCache: true), Is.SameAs(container));

                rectTransform.SetParent(_scene.Canvas.transform, false);

                Assert.That(SheetContainer.Of(rectTransform, useCache: false), Is.Null);
                Assert.That(SheetContainer.Of(rectTransform, useCache: true), Is.Null);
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
                await TransitionWaiter.WaitAsync(container.Register(resourceKey,
                    sheetId: resourceKey));
            }
        }

        private static Awaitable<string> RegisterWithInitializeCompletion(SheetContainer container, string resourceKey,
            string sheetId, Task initializeCompletion)
        {
            return container.Register(resourceKey, sheetId: sheetId, onLoad: loaded =>
                loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(new List<string>(), sheetId)
                {
                    InitializeCompletion = initializeCompletion
                }));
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

        // An unregistered sheet is not destroyed until the end of the frame, so a pending lifecycle event may resume before or after that.
        private static async Task WaitForResumeTimingAsync(RuntimeSheet unregisteredSheet, bool resumesAfterDestroy)
        {
            if (resumesAfterDestroy)
                await TransitionWaiter.WaitUntilAsync(() => unregisteredSheet == null,
                    "the unregistered sheet to be destroyed");
            else
                Assert.That(unregisteredSheet != null, Is.True, "The unregistered sheet has already been destroyed.");
        }

        private static async Task DestroyContainerAsync(SheetContainer container, bool destroysOnlyComponent = false)
        {
            Object.Destroy(destroysOnlyComponent ? (Object)container : container.gameObject);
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
            return AddAnimation<RecordingTransitionAnimation>(sheet, animations, null);
        }

        private static TAnimation AddAnimation<TAnimation>(RuntimeSheet sheet,
            List<SheetTransitionAnimationContainer.TransitionAnimation> animations, string partnerIdentifierRegex)
            where TAnimation : TransitionAnimationBehaviour
        {
            var animation = sheet.gameObject.AddComponent<TAnimation>();
            animations.Add(new SheetTransitionAnimationContainer.TransitionAnimation
            {
                PartnerSheetIdentifierRegex = partnerIdentifierRegex,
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
