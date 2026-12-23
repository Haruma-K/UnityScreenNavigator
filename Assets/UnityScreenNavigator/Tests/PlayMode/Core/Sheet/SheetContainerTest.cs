using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityScreenNavigator.Runtime.Core.Shared;
using UnityScreenNavigator.Runtime.Core.Sheet;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;
using Object = UnityEngine.Object;
using RuntimeSheet = UnityScreenNavigator.Runtime.Core.Sheet.Sheet;
#if UNITY_ASSERTIONS
using TransitionGuardException = UnityEngine.Assertions.AssertionException;
#else
using TransitionGuardException = System.InvalidOperationException;
#endif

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

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return _scene.Destroy();
        }

        public sealed class Register : SheetContainerTest
        {
            [UnityTest]
            public IEnumerator IDを指定して同期ロードする_同じフレームで登録を通知し非表示で初期化する()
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
                });
                Assert.That(loadedSheets, Has.Count.EqualTo(1));
                yield return TransitionWaiter.Wait(registration);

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

            [UnityTest]
            public IEnumerator ジェネリック版でIDを省略する_非同期ロード完了後に指定型のシートを生成してIDを返す()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var loadedSheets = new List<(string sheetId, TestSheet sheet)>();

                var registration = container.Register<TestSheet>("home", onLoad: loadedSheets.Add);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(registration.Task.IsCompleted, Is.False);

                _scene.AssetLoader.CompleteAsyncLoad("home");
                yield return TransitionWaiter.Wait(registration);

                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.Zero);
                Assert.That(loadedSheets, Has.Count.EqualTo(1));
                var (sheetId, home) = loadedSheets[0];
                Assert.That(Guid.TryParse(sheetId, out _), Is.True);
                Assert.That(registration.Result, Is.EqualTo(sheetId));
                Assert.That(registration.Task.Result, Is.EqualTo(sheetId));
                Assert.That(container.Sheets[sheetId], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.False);
                Assert.That(home.EventLog, Is.EqualTo(new[] { "sheet.Initialize" }));
            }

            [UnityTest]
            public IEnumerator 異なるキーの登録を並行して始める_後から始めた登録だけ先に完了できる()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home").AddComponent<RuntimeSheet>().Identifier = "home";
                _scene.CreatePrefab("details").AddComponent<RuntimeSheet>().Identifier = "details";
                var loadedHome = new List<(string sheetId, RuntimeSheet sheet)>();
                var loadedDetails = new List<(string sheetId, RuntimeSheet sheet)>();

                var homeRegistration = container.Register("home", sheetId: "first", onLoad: loadedHome.Add);
                var detailsRegistration = container.Register("details", sheetId: "second", onLoad: loadedDetails.Add);
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.AsyncLoadCount("details"), Is.EqualTo(1));

                _scene.AssetLoader.CompleteAsyncLoad("details");
                yield return TransitionWaiter.Wait(detailsRegistration);

                Assert.That(homeRegistration.IsTerminated, Is.False);
                Assert.That(homeRegistration.Task.IsCompleted, Is.False);
                Assert.That(loadedHome, Is.Empty);
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "second" }));
                var details = container.Sheets["second"];
                Assert.That(details.Identifier, Is.EqualTo("details"));
                Assert.That(detailsRegistration.Result, Is.EqualTo("second"));
                Assert.That(loadedDetails, Is.EqualTo(new[] { ("second", details) }));

                _scene.AssetLoader.CompleteAsyncLoad("home");
                yield return TransitionWaiter.Wait(homeRegistration);

                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "first", "second" }));
                Assert.That(container.Sheets["second"], Is.SameAs(details));
                var home = container.Sheets["first"];
                Assert.That(home.Identifier, Is.EqualTo("home"));
                Assert.That(homeRegistration.Result, Is.EqualTo("first"));
                Assert.That(loadedHome, Is.EqualTo(new[] { ("first", home) }));
                Assert.That(loadedDetails, Has.Count.EqualTo(1));
            }

            [UnityTest]
            public IEnumerator Type版でプレハブにない型を指定する_指定型のシート自身にライフサイクルを通知する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");

                yield return TransitionWaiter.Wait(container.Register(typeof(TestSheet), "home",
                    sheetId: "initial", loadAsync: false));
                Assert.That(container.Sheets["initial"], Is.TypeOf<TestSheet>());
                var home = (TestSheet)container.Sheets["initial"];
                yield return TransitionWaiter.Wait(container.Show("initial", playAnimation: false));
                yield return TransitionWaiter.Wait(container.Hide(playAnimation: false));

                Assert.That(home.EventLog, Is.EqualTo(new[]
                {
                    "sheet.Initialize", "sheet.WillEnter", "sheet.DidEnter", "sheet.WillExit", "sheet.DidExit"
                }));
            }

            [UnityTest]
            public IEnumerator Initializeが未完了_シートを辞書に追加してから初期化の完了を待つ()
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
                    onLoad: loaded => loaded.sheet.AddLifecycleEvent(listener));
                yield return TransitionWaiter.WaitUntil(() => eventLog.Contains("home.Initialize"),
                    "Initialize to start");
                yield return null;
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Sheets["home"].gameObject.activeInHierarchy, Is.False);
                Assert.That(registration.IsTerminated, Is.False);
                Assert.That(registration.Task.IsCompleted, Is.False);

                initialize.SetResult(true);
                yield return TransitionWaiter.Wait(registration);
                Assert.That(registration.Result, Is.EqualTo("home"));
            }

            [UnityTest]
            public IEnumerator 非同期ロードに失敗する_シートを追加せず登録が未完了のまま残る()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var loadedSheets = new List<(string sheetId, RuntimeSheet sheet)>();
                var registration = container.Register("home", onLoad: loadedSheets.Add);

                // In v1 Unity logs the nested LoadSheet exception without completing the outer Register.
                LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: Load failed[.]"));
                _scene.AssetLoader.FailAsyncLoad("home", new InvalidOperationException("Load failed."));
                yield return null;
                yield return null;

                Assert.That(registration.Task.IsCompleted, Is.False);
                Assert.That(registration.IsTerminated, Is.False);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(loadedSheets, Is.Empty);
                Assert.That(container.Sheets, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.Empty);
            }

#if UNITY_ASSERTIONS
            [UnityTest]
            public IEnumerator リソースキーがnull_ロード前に登録を拒否する()
            {
                var container = CreateContainer();

                yield return TransitionWaiter.WaitForFailure<UnityEngine.Assertions.AssertionException>(
                    () => container.Register(resourceKey: null));

                Assert.That(container.Sheets, Is.Empty);
                Assert.That(container.IsInTransition, Is.False);
            }
#endif

            [UnityTest]
            public IEnumerator 描画順を指定する_RenderingOrderの昇順で同じ値は登録順に並べる()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("front").AddComponent<RuntimeSheet>().RenderingOrder = 10;
                _scene.CreatePrefab("back").AddComponent<RuntimeSheet>().RenderingOrder = -1;
                _scene.CreatePrefab("middle").AddComponent<RuntimeSheet>().RenderingOrder = -1;

                yield return TransitionWaiter.Wait(container.Register("front", sheetId: "front", loadAsync: false));
                yield return TransitionWaiter.Wait(container.Register("back", sheetId: "back", loadAsync: false));
                yield return TransitionWaiter.Wait(container.Register("middle", sheetId: "middle", loadAsync: false));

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

            [UnityTest]
            public IEnumerator 最初のシートをアニメーションなしで表示する_指定したシートだけが画面全体に表示される()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home", "details");
                var home = container.Sheets["home"];
                var enterAnimation = AddAnimation(home, home.AnimationContainer.EnterAnimations);
                var rect = (RectTransform)home.transform;
                rect.anchoredPosition = Vector2.left * 100f;

                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));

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

            [UnityTest]
            public IEnumerator 別のシートから元のシートに戻る_初期化済みのインスタンスを再表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                yield return TransitionWaiter.Wait(container.Register<TestSheet>("home",
                    sheetId: "home", loadAsync: false));
                yield return RegisterSheets(container, "details");
                var home = (TestSheet)container.Sheets["home"];
                var details = container.Sheets["details"];
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
                yield return TransitionWaiter.Wait(container.Show("details", playAnimation: false));
                Assert.That(home.gameObject.activeInHierarchy, Is.False);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.Zero);

                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));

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

            [UnityTest]
            public IEnumerator 切り替え先に応じたアニメーションがある_入退場を並行再生して両方の完了後に通知する(
                [ValueSource(nameof(FirstCompletedAnimations))] SheetTransitionAnimationType firstCompleted)
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home", "details");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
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

                var transition = container.Show("details", playAnimation: true);
                yield return TransitionWaiter.WaitUntil(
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
                yield return TransitionWaiter.WaitUntil(() => firstSheet.TransitionAnimationProgress == 1f,
                    "the first sheet to finish playback");
                yield return null;

                Assert.That(animationLog, Is.EqualTo(new[]
                {
                    "Exit.Setup", "Enter.Setup", $"{firstCompleted}.Completed"
                }));
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsTerminated, Is.False);
                Assert.That(transition.Task.IsCompleted, Is.False);

                secondAnimation.CompleteOnNextUpdate();
                yield return TransitionWaiter.Wait(transition);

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
                yield return null;
                Assert.That(exitProgress.First(), Is.Zero);
                Assert.That(exitProgress.Last(), Is.EqualTo(1f));
                Assert.That(enterProgress.Count, Is.GreaterThan(2));
                Assert.That(enterProgress.First(), Is.Zero);
                Assert.That(enterProgress.Last(), Is.EqualTo(1f));
            }

            [UnityTest]
            public IEnumerator 個別のアニメーションがない_設定の入退場アニメーションを適用する()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home", "details");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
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
                    yield return TransitionWaiter.Wait(container.Show("details", playAnimation: true));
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

            [UnityTest]
            public IEnumerator WillExitが未完了_WillEnterを並行して始めて退場準備の完了後に表示を切り替える()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home", "details");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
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

                var transition = container.Show("details", playAnimation: false);
                (string activeId, bool inTransition, bool taskCompleted) stateOnTerminate = default;
                transition.OnTerminate += () => stateOnTerminate =
                    (container.ActiveSheetId, container.IsInTransition, transition.Task.IsCompleted);
                yield return TransitionWaiter.WaitUntil(() => eventLog.Contains("details.WillEnterCompleted"),
                    "WillEnter to finish while WillExit is pending");
                yield return null;

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "home.WillExit", "details.WillEnter", "details.WillEnterCompleted"
                }));
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsTerminated, Is.False);
                Assert.That(transition.Task.IsCompleted, Is.False);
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
                yield return TransitionWaiter.Wait(transition);

                Assert.That(stateOnTerminate, Is.EqualTo(("details", false, false)));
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

            [UnityTest]
            public IEnumerator WillEnterが未完了_入場準備が終わるまで退場も入場も始めない()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home", "details");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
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

                var transition = container.Show("details", playAnimation: true);
                yield return TransitionWaiter.WaitUntil(() => eventLog.Contains("details.WillEnter"),
                    "WillEnter to start");
                yield return null;

                Assert.That(eventLog, Is.EqualTo(new[] { "home.WillExit", "details.WillEnter" }));
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.Zero);
                Assert.That(exit.SetupCalled, Is.False);
                Assert.That(enter.SetupCalled, Is.False);
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsTerminated, Is.False);

                willEnter.SetResult(true);
                yield return TransitionWaiter.Wait(transition);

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

            [UnityTest]
            public IEnumerator 同じpriorityのWillEnterが登録と逆順に完了する_全員の完了後に次のpriorityと表示を進める()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home");
                _scene.CreatePrefab("details");
                yield return TransitionWaiter.Wait(container.Register<TestSheet>("details",
                    sheetId: "details", loadAsync: false));
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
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

                var transition = container.Show("details", playAnimation: false);
                yield return TransitionWaiter.WaitUntil(
                    () => eventLog.Contains("first.WillEnter") && eventLog.Contains("second.WillEnter"),
                    "both listeners with the lower priority to start");

                secondCompletion.SetResult(true);
                yield return TransitionWaiter.WaitUntil(() => eventLog.Contains("second.WillEnterCompleted"),
                    "the second lifecycle listener to finish");
                yield return null;
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "first.WillEnter", "second.WillEnter", "second.WillEnterCompleted"
                }));
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(transition.IsTerminated, Is.False);

                eventLog.Clear();
                firstCompletion.SetResult(true);
                yield return TransitionWaiter.Wait(transition);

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

            [UnityTest]
            public IEnumerator 遷移中_設定で指定した範囲の操作を完了まで禁止する(
                [ValueSource(nameof(ControlAllContainers))] bool controlAllContainers)
            {
                var container = CreateContainer();
                var other = CreateContainer();
                yield return RegisterSheets(container, "home");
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
                    yield return TransitionWaiter.Wait(transition);
                    Assert.That(container.Interactable, Is.True);
                    Assert.That(other.Interactable, Is.True);
                }
                finally
                {
                    settings.EnableInteractionInTransition = previousEnableInteraction;
                    settings.ControlInteractionsOfAllContainers = previousControlAll;
                }
            }

            [UnityTest]
            public IEnumerator 遷移中_ShowとHideを拒否しRegisterは受け付ける()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home", "details");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
                var willEnter = HoldWillEnter(container.Sheets["details"]);

                var transition = container.Show("details", playAnimation: false);
                yield return RegisterSheets(container, "extra");
                yield return TransitionWaiter.WaitForFailure<TransitionGuardException>(
                    () => container.Show("extra", playAnimation: false));
                yield return TransitionWaiter.WaitForFailure<TransitionGuardException>(
                    () => container.Hide(playAnimation: false));

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "home", "details", "extra" }));

                willEnter.SetResult(true);
                yield return TransitionWaiter.Wait(transition);
                Assert.That(container.ActiveSheetId, Is.EqualTo("details"));
                yield return TransitionWaiter.Wait(container.Show("extra", playAnimation: false));
                Assert.That(container.ActiveSheetId, Is.EqualTo("extra"));
            }

            [UnityTest]
            public IEnumerator 未登録のIDを指定する_遷移を始めず表示中のシートを維持する()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));

                yield return TransitionWaiter.WaitForFailure<KeyNotFoundException>(
                    () => container.Show("missing", playAnimation: false));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheet, Is.SameAs(container.Sheets["home"]));
                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.True);
            }

            [UnityTest]
#if UNITY_ASSERTIONS
            public IEnumerator 表示中のIDを指定する_再表示を拒否する()
#else
            public IEnumerator アサーション無効で表示中のIDを指定する_IDを維持したままシートが非アクティブになる()
#endif
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));

#if UNITY_ASSERTIONS
                yield return TransitionWaiter.WaitForFailure<UnityEngine.Assertions.AssertionException>(
                    () => container.Show("home", playAnimation: false));
                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.True);
#else
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.False);
#endif
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
            }

            private static TaskCompletionSource<bool> HoldWillEnter(RuntimeSheet sheet)
            {
                var willEnter = new TaskCompletionSource<bool>();
#if USN_USE_ASYNC_METHODS
                sheet.AddLifecycleEvent(onWillEnter: () => willEnter.Task);
#else
                sheet.AddLifecycleEvent(onWillEnter: () => new WaitUntil(() => willEnter.Task.IsCompleted));
#endif
                return willEnter;
            }
        }

        public sealed class ShowByResourceKey : SheetContainerTest
        {
            [UnityTest]
            public IEnumerator 同じキーで複数登録する_最後に登録したシートへ切り替える()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("profile");
                var first = container.Register("profile", loadAsync: false);
                yield return TransitionWaiter.Wait(first);
                var second = container.Register("profile", loadAsync: false);
                yield return TransitionWaiter.Wait(second);
                var firstId = (string)first.Result;
                var secondId = (string)second.Result;
                Assert.That(secondId, Is.Not.EqualTo(firstId));
                yield return TransitionWaiter.Wait(container.Show(firstId, playAnimation: false));
                var outgoing = container.Sheets[firstId];
                var incoming = container.Sheets[secondId];
                var enter = AddAnimation(incoming, incoming.AnimationContainer.EnterAnimations);

                yield return TransitionWaiter.Wait(container.ShowByResourceKey("profile", playAnimation: false));

                Assert.That(container.ActiveSheetId, Is.EqualTo(secondId));
                Assert.That(container.ActiveSheet, Is.SameAs(incoming));
                Assert.That(container.Sheets[firstId], Is.SameAs(outgoing));
                Assert.That(outgoing.gameObject.activeInHierarchy, Is.False);
                Assert.That(incoming.gameObject.activeInHierarchy, Is.True);
                Assert.That(enter.SetupCalled, Is.False);
                Assert.That(_scene.AssetLoader.SyncLoadCount("profile"), Is.EqualTo(2));
            }

            [UnityTest]
            public IEnumerator 非表示にしたシートのキーを指定する_相手なしで入場アニメーションを再生して再表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                yield return TransitionWaiter.Wait(container.Register("home", sheetId: "initial", loadAsync: false));
                var home = container.Sheets["initial"];
                yield return TransitionWaiter.Wait(container.Show("initial", playAnimation: false));
                yield return TransitionWaiter.Wait(container.Hide(playAnimation: false));
                var enter = AddAnimation(home, home.AnimationContainer.EnterAnimations);

                yield return TransitionWaiter.Wait(container.ShowByResourceKey("home", playAnimation: true));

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

            [UnityTest]
            public IEnumerator 未登録のキーを指定する_遷移を始めず例外を返す()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                yield return TransitionWaiter.Wait(container.Register("home", sheetId: "initial", loadAsync: false));

                yield return TransitionWaiter.WaitForFailure<KeyNotFoundException>(
                    () => container.ShowByResourceKey("initial", playAnimation: false));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.Null);
            }

#if UNITY_ASSERTIONS
            [UnityTest]
            public IEnumerator 表示中のキーを指定する_再表示の失敗をログに出して処理が未完了のまま残る()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));

                // ShowRoutine runs as a nested iterator when the caller supplies a resource key.
                LogAssert.Expect(LogType.Exception,
                    new Regex("Cannot transition because the sheet is already active[.]"));
                var transition = container.ShowByResourceKey("home", playAnimation: false);
                yield return null;
                yield return null;

                Assert.That(transition.IsTerminated, Is.False);
                Assert.That(transition.Task.IsCompleted, Is.False);
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                Assert.That(container.ActiveSheet.gameObject.activeInHierarchy, Is.True);
            }
#endif
        }

        public sealed class Hide : SheetContainerTest
        {
            private static readonly bool[] AnimationSettings = { false, true };

            [UnityTest]
            public IEnumerator WillExitが未完了_退場準備を待って設定に従って非表示にし登録を維持する(
                [ValueSource(nameof(AnimationSettings))] bool playAnimation)
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var exit = AddAnimation(home, home.AnimationContainer.ExitAnimations);
                var eventLog = new List<string>();
                var willExit = new TaskCompletionSource<bool>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home")
                {
                    WillExitCompletion = willExit.Task
                });

                var transition = container.Hide(playAnimation);
                yield return TransitionWaiter.WaitUntil(() => eventLog.Contains("home.WillExit"), "WillExit to start");
                yield return null;

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.ActiveSheet, Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(home.TransitionAnimationType, Is.EqualTo(SheetTransitionAnimationType.Exit));
                Assert.That(exit.SetupCalled, Is.False);
                Assert.That(transition.IsTerminated, Is.False);

                willExit.SetResult(true);
                yield return TransitionWaiter.Wait(transition);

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

            [UnityTest]
#if UNITY_ASSERTIONS
            public IEnumerator 表示中のシートがない_遷移を始めず非表示を拒否する()
#else
            public IEnumerator アサーション無効で表示中のシートがない_遷移開始後に失敗して遷移中のまま残る()
#endif
            {
                var container = CreateContainer();

#if UNITY_ASSERTIONS
                yield return TransitionWaiter.WaitForFailure<UnityEngine.Assertions.AssertionException>(
                    () => container.Hide(playAnimation: false));
                Assert.That(container.IsInTransition, Is.False);
#else
                yield return TransitionWaiter.WaitForFailure<ArgumentNullException>(
                    () => container.Hide(playAnimation: false));
                Assert.That(container.IsInTransition, Is.True);
#endif
                Assert.That(container.ActiveSheetId, Is.Null);
            }
        }

        public sealed class CallbackReceiver : SheetContainerTest
        {
            [UnityTest]
            public IEnumerator 表示を切り替えて非表示にする_入退場の前後でアクティブシートの更新前に通知する()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home", "details");
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingSheetCallbackReceiver>();
                receiver.ObservedContainer = container;
                container.AddCallbackReceiver(receiver);
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(receiver.EventLog, "home"));
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(receiver.EventLog, "details"));

                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
                yield return TransitionWaiter.Wait(container.Show("details", playAnimation: false));
                yield return TransitionWaiter.Wait(container.Hide(playAnimation: false));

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

            [UnityTest]
            public IEnumerator Awake前に追加したレシーバー_自動登録され解除後は通知を受けない()
            {
                var container = CreateContainer(configureBeforeAwake: sheetContainer =>
                    sheetContainer.gameObject.AddComponent<RecordingSheetCallbackReceiver>());
                var receiver = container.GetComponent<RecordingSheetCallbackReceiver>();
                yield return RegisterSheets(container, "home");

                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                Assert.That(receiver.Calls, Is.EqualTo(new[]
                {
                    ("BeforeShow", home, (RuntimeSheet)null), ("AfterShow", home, (RuntimeSheet)null)
                }));

                container.RemoveCallbackReceiver(receiver);
                receiver.Calls.Clear();
                yield return TransitionWaiter.Wait(container.Hide(playAnimation: false));
                Assert.That(receiver.Calls, Is.Empty);
            }
        }

        public sealed class UnregisterAll : SheetContainerTest
        {
            [UnityTest]
            public IEnumerator 表示中と非表示のシートがある_登録情報を残したまま後始末の完了を待たずに全シートを解放する()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home", "details");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
                var home = container.Sheets["home"];
                var details = container.Sheets["details"];
                var homeObject = home.gameObject;
                var detailsObject = details.gameObject;
                var eventLog = new List<string>();
                home.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "home"));
                details.AddLifecycleEvent(new RecordingSheetLifecycleEvent(eventLog, "details"));
#if USN_USE_ASYNC_METHODS
                var cleanup = new TaskCompletionSource<bool>();
                var releasesAtCleanup = -1;
                details.AddLifecycleEvent(onCleanup: () =>
                {
                    releasesAtCleanup = _scene.AssetLoader.ReleasedKeys.Count;
                    return cleanup.Task;
                });
#endif
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    container.UnregisterAll();

#if USN_USE_ASYNC_METHODS
                    Assert.That(eventLog, Is.EquivalentTo(new[] { "home.Cleanup", "details.Cleanup" }));
                    Assert.That(releasesAtCleanup, Is.Zero);
#else
                    // In v1 BeforeReleaseAndForget never advances the cleanup iterator.
                    Assert.That(eventLog, Is.Empty);
#endif
                    Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                    Assert.That(home != null && details != null, Is.True);
                    yield return TransitionWaiter.WaitUntil(() => homeObject == null && detailsObject == null,
                        "both unregistered sheet GameObjects to be destroyed");

                    Assert.That(home == null && details == null, Is.True);
                    Assert.That(container.Sheets.Keys, Is.EquivalentTo(new[] { "home", "details" }));
                    Assert.That(container.ActiveSheetId, Is.EqualTo("home"));
                    Assert.That(container.ActiveSheet, Is.SameAs(home));
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
#if USN_USE_ASYNC_METHODS
                    cleanup.SetResult(true);
#endif
                    // OnDestroy calls UnregisterAll again and would access the destroyed GameObjects.
                    ((IDictionary<string, RuntimeSheet>)container.Sheets).Clear();
                }
            }
        }

        public sealed class OnDestroy : SheetContainerTest
        {
            private static readonly bool[] CleanupSettings = { false, true };

            [UnityTest]
            public IEnumerator シートを保持している_設定に従って後始末し全アセットを解放する(
                [ValueSource(nameof(CleanupSettings))] bool callCleanup)
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home");
                _scene.CreatePrefab("details");
                yield return TransitionWaiter.Wait(container.Register<TestSheet>("details",
                    sheetId: "details", loadAsync: false));
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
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
                    yield return TransitionWaiter.WaitUntil(() => container == null, "the container to be destroyed");
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

#if USN_USE_ASYNC_METHODS
                var expectedEvents = callCleanup ? new[] { "home.Cleanup", "sheet.Cleanup" } : Array.Empty<string>();
                Assert.That(eventLog, Is.EquivalentTo(expectedEvents));
#else
                Assert.That(eventLog, Is.Empty);
#endif
                Assert.That(home == null && details == null, Is.True);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
            }
        }

        public sealed class Find : SheetContainerTest
        {
            [UnityTest]
            public IEnumerator 名前付きコンテナが生存している_破棄されるまで名前で取得できる()
            {
                var containerName = Guid.NewGuid().ToString();
                var container = CreateContainer(containerName);
                Assert.That(SheetContainer.Find(containerName), Is.SameAs(container));
                Assert.That(SheetContainer.Instances, Does.Contain(container));

                Object.Destroy(container.gameObject);
                yield return TransitionWaiter.WaitUntil(() => container == null, "the container to be destroyed");

                Assert.That(SheetContainer.Find(containerName), Is.Null);
                Assert.That(SheetContainer.Instances.Exists(instance => ReferenceEquals(instance, container)),
                    Is.False);
            }
        }

        public sealed class Of : SheetContainerTest
        {
            [UnityTest]
            public IEnumerator 表示中のシートのTransformを指定する_所属するコンテナを返す()
            {
                var container = CreateContainer();
                yield return RegisterSheets(container, "home");
                yield return TransitionWaiter.Wait(container.Show("home", playAnimation: false));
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

        private IEnumerator RegisterSheets(SheetContainer container, params string[] resourceKeys)
        {
            foreach (var resourceKey in resourceKeys)
            {
                _scene.CreatePrefab(resourceKey);
                yield return TransitionWaiter.Wait(container.Register(resourceKey,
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
