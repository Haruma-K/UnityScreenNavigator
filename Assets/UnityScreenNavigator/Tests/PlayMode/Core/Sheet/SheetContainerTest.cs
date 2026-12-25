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

        public sealed class Register : SheetContainerTest
        {
            [Test]
            public async Task IDを指定して同期ロードする_同じフレームで登録を通知し非表示で初期化する()
            {
                var container = CreateContainer();
                var prefab = _scene.CreatePrefab("home").AddComponent<RuntimeSheet>();
                prefab.gameObject.SetActive(true);
                var eventLog = new List<string>();
                var loadedSheets = new List<(string sheetId, RuntimeSheet sheet)>();
                RuntimeSheet registeredAtLoad = null;

                var registration = container.Register("home", sheetId: "initial", loadAsync: false, onLoad: loaded =>
                {
                    loadedSheets.Add(loaded);
                    registeredAtLoad = container.Sheets[loaded.sheetId];
                    eventLog.Add("OnLoad");
                    loaded.sheet.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
                }).AsTask();
                Assert.That(loadedSheets, Has.Count.EqualTo(1));
                Assert.That(registration.IsCompleted, Is.False);
                await TransitionWaiter.WaitAsync(registration);

                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.Zero);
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
            public async Task ジェネリック版でIDを省略する_非同期ロード完了後に指定型のシートを生成してIDを返す()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var loadedSheets = new List<(string sheetId, TestSheet sheet)>();

                var registration = container.Register<TestSheet>("home", onLoad: loadedSheets.Add).AsTask();
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(registration.IsCompleted, Is.False);

                _scene.AssetLoader.CompleteAsyncLoad("home");
                await TransitionWaiter.WaitAsync(registration);

                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.Zero);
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

                var homeRegistration = container.Register("home", sheetId: "first", onLoad: loadedHome.Add).AsTask();
                var detailsRegistration = container.Register("details", sheetId: "second", onLoad: loadedDetails.Add)
                    .AsTask();
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.AsyncLoadCount("details"), Is.EqualTo(1));

                _scene.AssetLoader.CompleteAsyncLoad("details");
                await TransitionWaiter.WaitAsync(detailsRegistration);

                Assert.That(homeRegistration.IsCompleted, Is.False);
                Assert.That(loadedHome, Is.Empty);
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "second" }));
                var details = container.Sheets["second"];
                Assert.That(details.Identifier, Is.EqualTo("details"));
                Assert.That(detailsRegistration.Result, Is.EqualTo("second"));
                Assert.That(loadedDetails, Is.EqualTo(new[] { ("second", details) }));

                _scene.AssetLoader.CompleteAsyncLoad("home");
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
                    sheetId: "initial", loadAsync: false));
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

                var registration = container.Register("home", sheetId: "home", loadAsync: false,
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
            public async Task 非同期ロードに失敗する_シートを追加せず登録が未完了のまま残る()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var loadedSheets = new List<(string sheetId, RuntimeSheet sheet)>();
                var registration = container.Register("home", onLoad: loadedSheets.Add).AsTask();

                // As in v1, the container logs the load exception without completing Register.
                LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: Load failed[.]"));
                _scene.AssetLoader.FailAsyncLoad("home", new InvalidOperationException("Load failed."));
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                Assert.That(registration.IsCompleted, Is.False);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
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

                await TransitionWaiter.WaitAsync(container.Register("front", sheetId: "front", loadAsync: false));
                await TransitionWaiter.WaitAsync(container.Register("back", sheetId: "back", loadAsync: false));
                await TransitionWaiter.WaitAsync(container.Register("middle", sheetId: "middle", loadAsync: false));

                Assert.That(container.Sheets["back"].transform.GetSiblingIndex(), Is.Zero);
                Assert.That(container.Sheets["middle"].transform.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(container.Sheets["front"].transform.GetSiblingIndex(), Is.EqualTo(2));
            }
        }

        public sealed class Show : SheetContainerTest
        {
            private static readonly bool[] ControlAllContainers = { false, true };
            private static readonly SheetTransitionAnimationType[] FirstCompletedAnimations =
            {
                SheetTransitionAnimationType.Enter, SheetTransitionAnimationType.Exit
            };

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
                    sheetId: "home", loadAsync: false));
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
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.Zero);
                Assert.That(_scene.AssetLoader.SyncLoadCount("details"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.AsyncLoadCount("details"), Is.Zero);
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

                // Progress<T> posts playback updates, even when the animation finishes in one frame.
                await Awaitable.NextFrameAsync();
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
            public async Task 入退場アニメーションが失敗する_両方のシートに最終状態を適用して遷移を完了する(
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

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failurePoint} failed.");
                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failurePoint} failed.");
                await TransitionWaiter.WaitAsync(container.Show("details", playAnimation: true));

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
                Assert.That(container.IsInTransition, Is.False);

                await TransitionWaiter.WaitAsync(container.Show("home", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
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
                    sheetId: "details", loadAsync: false));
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
                    Assert.That(container.Interactable, Is.False);
                    Assert.That(other.Interactable, Is.EqualTo(!controlAllContainers));

                    willEnter.SetResult(true);
                    await TransitionWaiter.WaitAsync(transition);
                    Assert.That(container.Interactable, Is.True);
                    Assert.That(other.Interactable, Is.True);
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

                await TransitionWaiter.WaitForFailureAsync<KeyNotFoundException>(
                    () => container.Show("missing", playAnimation: false));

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
            public async Task 同じキーで複数登録する_最後に登録したシートへ切り替える()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("profile");
                var first = container.Register("profile", loadAsync: false).AsTask();
                await TransitionWaiter.WaitAsync(first);
                var second = container.Register("profile", loadAsync: false).AsTask();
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
                Assert.That(_scene.AssetLoader.SyncLoadCount("profile"), Is.EqualTo(2));
            }

            [Test]
            public async Task 非表示にしたシートのキーを指定する_相手なしで入場アニメーションを再生して再表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "initial", loadAsync: false));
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
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.Zero);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

            [Test]
            public async Task 未登録のキーを指定する_遷移を始めず例外を返す()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                await TransitionWaiter.WaitAsync(container.Register("home", sheetId: "initial", loadAsync: false));

                await TransitionWaiter.WaitForFailureAsync<KeyNotFoundException>(
                    () => container.ShowByResourceKey("initial", playAnimation: false));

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
        }

        public sealed class Hide : SheetContainerTest
        {
            private static readonly bool[] AnimationSettings = { false, true };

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
            public async Task 表示中と非表示のシートがある_登録情報を残したまま後始末の完了を待たずに全シートを解放する()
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
                    Assert.That(home != null && details != null, Is.True);
                    await TransitionWaiter.WaitUntilAsync(() => homeObject == null && detailsObject == null,
                        "both unregistered sheet GameObjects to be destroyed");

                    Assert.That(home == null && details == null, Is.True);
                    Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "home", "details" }));
                    Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                    Assert.That(container.ActiveSheet, Is.SameAs(home));
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                    cleanup.SetResult(true);
                    // OnDestroy calls UnregisterAll again and would access the destroyed GameObjects.
                    ((IDictionary<string, RuntimeSheet>)container.Sheets).Clear();
                }
            }
        }

        public sealed class OnDestroy : SheetContainerTest
        {
            private static readonly bool[] CleanupSettings = { false, true };

            [Test]
            public async Task シートを保持している_設定に従って後始末し全アセットを解放する(
                [ValueSource(nameof(CleanupSettings))] bool callCleanup)
            {
                var container = CreateContainer();
                await RegisterSheetsAsync(container, "home");
                _scene.CreatePrefab("details");
                await TransitionWaiter.WaitAsync(container.Register<TestSheet>("details",
                    sheetId: "details", loadAsync: false));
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
        }

        public sealed class Find : SheetContainerTest
        {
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
                Assert.That(SheetContainer.Instances.Exists(instance => ReferenceEquals(instance, container)),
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
                    sheetId: resourceKey, loadAsync: false));
            }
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
    }
}
