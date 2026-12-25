using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;
using Object = UnityEngine.Object;
using RuntimePage = UnityScreenNavigator.Page;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Page
{
    public abstract class PageContainerTest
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

        public sealed class Push : PageContainerTest
        {
            private static readonly bool[] ControlAllContainers = { false, true };

            [Test]
            public async Task 空のコンテナにIDを指定してアニメーションなしで同期ロードする_指定IDのページを初期化して表示する()
            {
                var container = CreateContainer();
                var prefab = RegisterPage("home");
                AddAnimation(prefab, prefab.AnimationContainer.PushEnterAnimations);
                var eventLog = new List<string>();
                var loadedPages = new List<(string pageId, RuntimePage page)>();

                var transition = container.Push("home", playAnimation: false, pageId: "initial",
                    loadAsync: false, onLoad: loadedPage =>
                    {
                        loadedPages.Add(loadedPage);
                        eventLog.Add("OnLoad");
                        loadedPage.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"));
                    });
                Assert.That(loadedPages, Has.Count.EqualTo(1));
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "initial" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "initial" }));
                var page = container.Pages["initial"];
                Assert.That(page, Is.Not.SameAs(prefab));
                Assert.That(page.gameObject.activeInHierarchy, Is.True);
                Assert.That(page.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                var rect = (RectTransform)page.transform;
                Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(page.GetComponent<RecordingTransitionAnimation>().SetupCalled, Is.False);
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.Zero);
                Assert.That(loadedPages, Is.EqualTo(new[] { ("initial", page) }));
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "OnLoad", "home.Initialize", "home.WillPushEnter", "home.WillPushEnterCompleted", "home.DidPushEnter"
                }));
            }

            [Test]
            public async Task 履歴のあるコンテナにIDを省略して非同期ロードする_ロードとアニメーションの完了後に新しいページを表示する()
            {
                var container = CreateContainer();
                var homePrefab = RegisterPage("home");
                AddAnimation(homePrefab, homePrefab.AnimationContainer.PushExitAnimations);
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false, loadAsync: false));
                var homeId = container.OrderedPagesIds[0];
                var home = container.Pages[homeId];

                var detailsPrefab = RegisterPage("details");
                AddAnimation(detailsPrefab, detailsPrefab.AnimationContainer.PushEnterAnimations);
                var loadedPages = new List<(string pageId, RuntimePage page)>();

                (string[] history, bool isInTransition) stateOnCompletion = default;
                var transition = PushDetailsAsync().AsTask();

                async Awaitable PushDetailsAsync()
                {
                    await container.Push("details", playAnimation: true, loadAsync: true, onLoad: loadedPages.Add);
                    stateOnCompletion = (container.OrderedPagesIds.ToArray(), container.IsInTransition);
                }

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(loadedPages, Is.Empty);
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { homeId }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);

                _scene.AssetLoader.CompleteAsyncLoad("details");
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(_scene.AssetLoader.AsyncLoadCount("details"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.SyncLoadCount("details"), Is.Zero);
                Assert.That(loadedPages, Has.Count.EqualTo(1));
                var (detailsId, details) = loadedPages[0];
                Assert.That(detailsId, Is.Not.Null.And.Not.Empty);
                Assert.That(detailsId, Is.Not.EqualTo(homeId));
                Assert.That(stateOnCompletion.history, Is.EqualTo(new[] { homeId, detailsId }));
                Assert.That(stateOnCompletion.isInTransition, Is.False);
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { homeId, detailsId }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { homeId, detailsId }));
                Assert.That(container.Pages[homeId], Is.SameAs(home));
                Assert.That(container.Pages[detailsId], Is.SameAs(details));
                Assert.That(home.gameObject.activeInHierarchy, Is.False);
                Assert.That(details.gameObject.activeInHierarchy, Is.True);
                Assert.That(container.IsInTransition, Is.False);
                var enterAnimation = details.GetComponent<RecordingTransitionAnimation>();
                var exitAnimation = home.GetComponent<RecordingTransitionAnimation>();
                Assert.That(enterAnimation.LastTime, Is.EqualTo(enterAnimation.Duration));
                Assert.That(exitAnimation.LastTime, Is.EqualTo(exitAnimation.Duration));
                Assert.That(details.TransitionAnimationProgress, Is.EqualTo(1f));
            }

            [Test]
            public async Task 非同期ロードに失敗する_ページを追加しない()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var loadedPages = new List<(string pageId, RuntimePage page)>();
                var transition = container.Push("home", playAnimation: false, loadAsync: true, onLoad: loadedPages.Add)
                    .AsTask();
                var previousIgnore = LogAssert.ignoreFailingMessages;
                try
                {
                    // The container logs the load exception without completing Push.
                    LogAssert.ignoreFailingMessages = true;
                    _scene.AssetLoader.FailAsyncLoad("home", new InvalidOperationException("Load failed."));
                    await Awaitable.NextFrameAsync();
                    await Awaitable.NextFrameAsync();
                }
                finally
                {
                    LogAssert.ignoreFailingMessages = previousIgnore;
                }

                Assert.That(transition.Status, Is.Not.EqualTo(TaskStatus.RanToCompletion));
                Assert.That(loadedPages, Is.Empty);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(container.OrderedPagesIds, Is.Empty);
            }

            [Test]
            public async Task 遷移中_設定で指定した範囲の操作を完了まで禁止する(
                [ValueSource(nameof(ControlAllContainers))] bool controlAllContainers)
            {
                var container = CreateContainer();
                var other = CreateContainer();
                RegisterPage("home");
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = controlAllContainers;

                    var transition = container.Push("home", playAnimation: false, loadAsync: true);
                    Assert.That(container.Interactable, Is.False);
                    Assert.That(other.Interactable, Is.EqualTo(!controlAllContainers));

                    _scene.AssetLoader.CompleteAsyncLoad("home");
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
            public async Task 遷移中にPushとPopを要求する_どちらも拒否し元の遷移完了後に再び遷移できる()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("details");
                RegisterPage("extra");
                var transition = container.Push("details", playAnimation: false, pageId: "details", loadAsync: true);

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Push("extra", playAnimation: false, loadAsync: false));
                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Pop(playAnimation: false));

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));

                _scene.AssetLoader.CompleteAsyncLoad("details");
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(container.IsInTransition, Is.False);

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home" }));
            }

            [Test]
            public async Task リソースキーがnull_遷移を始めず拒否する()
            {
                var container = CreateContainer();

                await TransitionWaiter.WaitForFailureAsync<ArgumentNullException>(
                    () => container.Push(resourceKey: null, playAnimation: false));

                Assert.That(container.IsInTransition, Is.False);
            }

            [Test]
            public async Task 最上位ページがstack無効_次のページに置き換わり元の履歴を保持する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("loading");
                await TransitionWaiter.WaitAsync(container.Push("loading", playAnimation: false, stack: false,
                    pageId: "loading", loadAsync: false));
                var loadingPage = container.Pages["loading"];
                var loadingObject = loadingPage.gameObject;
                Assert.That(loadingObject.activeInHierarchy, Is.True);
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home", "loading" }));

                await PushPagesAsync(container, "details");
                await TransitionWaiter.WaitUntilAsync(() => loadingObject == null, "the unstacked page to be destroyed");

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home", "details" }));
                Assert.That(container.Pages["home"].gameObject.activeInHierarchy, Is.False);
                Assert.That(container.Pages["details"].gameObject.activeInHierarchy, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("loading"), Is.EqualTo(1));
            }

            [Test]
            public async Task ジェネリック版で型を指定したプレハブにPageがない_指定した型のページを表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                TestPage loadedPage = null;

                await TransitionWaiter.WaitAsync(container.Push<TestPage>("home", playAnimation: false,
                    pageId: "home", loadAsync: false, onLoad: loaded => loadedPage = loaded.page));

                Assert.That(loadedPage, Is.Not.Null);
                Assert.That(container.Pages["home"], Is.SameAs(loadedPage));
                Assert.That(loadedPage.gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task Type版で型を指定したプレハブにPageがない_指定した型のページを表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");

                await TransitionWaiter.WaitAsync(container.Push(typeof(TestPage), "home", playAnimation: false,
                    pageId: "home", loadAsync: false));

                Assert.That(container.Pages["home"], Is.TypeOf<TestPage>());
                Assert.That(container.Pages["home"].gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task 入退場アニメーションが失敗する_両方のページに最終状態を適用して遷移を完了する(
                [ValueSource(typeof(FailingTransitionAnimation), nameof(FailingTransitionAnimation.FailurePoints))]
                TransitionAnimationFailurePoint failurePoint)
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                AddFailingAnimation(home, home.AnimationContainer.PushExitAnimations, failurePoint);
                RegisterPage("details");

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failurePoint} failed.");
                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failurePoint} failed.");
                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: true,
                    pageId: "details", loadAsync: false, onLoad: loaded => AddFailingAnimation(loaded.page,
                        loaded.page.AnimationContainer.PushEnterAnimations, failurePoint)));

                var details = container.Pages["details"];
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

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home" }));
            }

            [Test]
            public async Task アニメーションの失敗後に進捗の通知先も例外を投げる_両方の例外をログに出して遷移を完了する()
            {
                var container = CreateContainer();
                RegisterPage("home");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Progress listener failed.");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Setup failed.");
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: true,
                    pageId: "home", loadAsync: false, onLoad: loaded =>
                    {
                        AddFailingAnimation(loaded.page, loaded.page.AnimationContainer.PushEnterAnimations,
                            TransitionAnimationFailurePoint.Setup);
                        loaded.page.TransitionAnimationProgressChanged += progress =>
                        {
                            if (progress == 1f)
                                throw new InvalidOperationException("Progress listener failed.");
                        };
                    }));

                Assert.That(container.Pages["home"].GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(container.IsInTransition, Is.False);
            }

            [Test]
            public async Task 入場アニメーションがコンテナの破棄後に失敗する_アニメーションの例外をログに出す()
            {
                var container = CreateContainer();
                RegisterPage("home");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Animation failed after destroy.");
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: true,
                    pageId: "home", loadAsync: false, onLoad: loaded =>
                    {
                        AddAnimation(loaded.page, loaded.page.AnimationContainer.PushEnterAnimations);
                        loaded.page.GetComponent<RecordingTransitionAnimation>().SetupPerformed += () =>
                        {
                            Object.DestroyImmediate(container.gameObject);
                            throw new InvalidOperationException("Animation failed after destroy.");
                        };
                    }));
            }
        }

        public sealed class Pop : PageContainerTest
        {
            private static readonly int[] InvalidPopCounts = { 0, 2 };

            [Test]
            public async Task 履歴がありアニメーションなしで1枚戻る_最上位ページを破棄して直前のページを再表示する()
            {
                var container = CreateContainer();
                var homePrefab = RegisterPage("home");
                AddAnimation(homePrefab, homePrefab.AnimationContainer.PopEnterAnimations);
                var detailsPrefab = RegisterPage("details");
                AddAnimation(detailsPrefab, detailsPrefab.AnimationContainer.PopExitAnimations);
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false,
                    pageId: "home", loadAsync: false));
                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false,
                    pageId: "details", loadAsync: false));
                var home = container.Pages["home"];
                var homeRect = (RectTransform)home.transform;
                homeRect.anchoredPosition = Vector2.left * 100f;
                var exitPageObject = container.Pages["details"].gameObject;
                var exitAnimation = exitPageObject.GetComponent<RecordingTransitionAnimation>();

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => exitPageObject == null, "the popped page to be destroyed");

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(container.Pages["home"], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(homeRect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(homeRect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(homeRect.offsetMin, Is.EqualTo(Vector2.zero));
                Assert.That(homeRect.offsetMax, Is.EqualTo(Vector2.zero));
                Assert.That(home.GetComponent<RecordingTransitionAnimation>().SetupCalled, Is.False);
                Assert.That(exitAnimation.SetupCalled, Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
            }

            [Test]
            public async Task アニメーションありで複数枚戻る_中間ページをスキップして戻り先を表示する()
            {
                var container = CreateContainer();
                var homePrefab = RegisterPage("home");
                AddAnimation(homePrefab, homePrefab.AnimationContainer.PopEnterAnimations);
                var middlePrefab = RegisterPage("middle");
                AddAnimation(middlePrefab, middlePrefab.AnimationContainer.PopExitAnimations);
                var topPrefab = RegisterPage("top");
                AddAnimation(topPrefab, topPrefab.AnimationContainer.PopExitAnimations);
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false,
                    pageId: "home", loadAsync: false));
                await TransitionWaiter.WaitAsync(container.Push("middle", playAnimation: false,
                    pageId: "middle", loadAsync: false));
                await TransitionWaiter.WaitAsync(container.Push("top", playAnimation: false,
                    pageId: "top", loadAsync: false));
                var home = container.Pages["home"];
                var middleObject = container.Pages["middle"].gameObject;
                var topObject = container.Pages["top"].gameObject;
                var middleAnimation = middleObject.GetComponent<RecordingTransitionAnimation>();
                var topAnimation = topObject.GetComponent<RecordingTransitionAnimation>();
                var eventLog = new List<string>();
                container.Pages["middle"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "middle"));

                var transition = container.Pop(playAnimation: true, popCount: 2);
                Assert.That(container.IsInTransition, Is.True);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(container.IsInTransition, Is.False);
                await TransitionWaiter.WaitUntilAsync(() => middleObject == null && topObject == null,
                    "both popped pages to be destroyed");

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(container.Pages["home"], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(middleAnimation.SetupCalled, Is.False);
                Assert.That(eventLog, Is.EqualTo(new[] { "middle.WillPopExit", "middle.DidPopExit", "middle.Cleanup" }));
                Assert.That(_scene.AssetLoader.ReleaseCount("top"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("middle"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);
                Assert.That(topAnimation.LastTime, Is.EqualTo(topAnimation.Duration));
                var enterAnimation = home.GetComponent<RecordingTransitionAnimation>();
                Assert.That(enterAnimation.LastTime, Is.EqualTo(enterAnimation.Duration));
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
            }

            [Test]
            public async Task 履歴内の戻り先IDを指定する_指定ページまで戻る()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home", "destination", "middle", "top");
                var destination = container.Pages["destination"];
                var middleObject = container.Pages["middle"].gameObject;
                var topObject = container.Pages["top"].gameObject;

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, destinationPageId: "destination"));
                await TransitionWaiter.WaitUntilAsync(() => middleObject == null && topObject == null,
                    "the pages above the destination to be destroyed");

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home", "destination" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home", "destination" }));
                Assert.That(container.Pages["destination"], Is.SameAs(destination));
                Assert.That(destination.gameObject.activeInHierarchy, Is.True);
                Assert.That(container.Pages["home"].gameObject.activeInHierarchy, Is.False);
            }

            [Test]
            public async Task 最後のページのCleanupが未完了_先に履歴が空になりCleanup完了後にページを破棄する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var exitPageObject = container.Pages["home"].gameObject;
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                container.Pages["home"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home")
                {
                    CleanupCompletion = cleanup.Task
                });

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("home.Cleanup"), "Cleanup to start");
                await Awaitable.NextFrameAsync();

                Assert.That(container.OrderedPagesIds, Is.Empty);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(exitPageObject != null, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => exitPageObject == null, "the last page to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 履歴が1枚で0枚または2枚戻ろうとする_履歴を変えず次の遷移を受け付ける(
                [ValueSource(nameof(InvalidPopCounts))] int popCount)
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");

                await TransitionWaiter.WaitForFailureAsync<ArgumentOutOfRangeException>(
                    () => container.Pop(playAnimation: false, popCount: popCount));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedPagesIds, Is.Empty);
            }

            [Test]
            public async Task 存在しない戻り先IDを指定する_遷移を始めず例外を返す()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];

                Assert.That(() => container.Pop(playAnimation: false, destinationPageId: "missing"),
                    Throws.Exception.With.Message.Contains("missing"));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
            }
        }

        public sealed class LifecycleEvents : PageContainerTest
        {
            [Test]
            public async Task Initializeが未完了_完了を待ってから入場を始める()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var eventLog = new List<string>();
                var initialize = new TaskCompletionSource<bool>();
                var listener = new RecordingPageLifecycleEvent(eventLog, "home")
                {
                    InitializeCompletion = initialize.Task
                };
                container.AddCallbackReceiver(onBeforePush: _ => eventLog.Add("BeforePush"));

                var transition = container.Push("home", playAnimation: false, loadAsync: false,
                    onLoad: loaded => loaded.page.AddLifecycleEvent(listener));
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("home.Initialize"), "Initialize to start");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[] { "home.Initialize" }));

                initialize.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(eventLog, Does.Contain("BeforePush"));
            }

            [Test]
            public async Task WillPushExitが未完了_WillPushEnterを並行して始めて退場準備の完了を待つ()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("details");
                var eventLog = new List<string>();
                var willPushExit = new TaskCompletionSource<bool>();
                container.Pages["home"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home")
                {
                    WillPushExitCompletion = willPushExit.Task
                });

                var transition = container.Push("details", playAnimation: false, loadAsync: false,
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details")))
                    .AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("home.WillPushExit"),
                    "WillPushExit to start");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "details.Initialize", "home.WillPushExit", "details.WillPushEnter", "details.WillPushEnterCompleted"
                }));
                Assert.That(transition.IsCompleted, Is.False);

                willPushExit.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(eventLog, Does.Contain("home.DidPushExit"));
            }

            [Test]
            public async Task WillPopExitが未完了_WillPopEnterを並行して始めて退場準備の完了を待つ()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home", "details");
                var eventLog = new List<string>();
                var willPopExit = new TaskCompletionSource<bool>();
                container.Pages["details"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details")
                {
                    WillPopExitCompletion = willPopExit.Task
                });
                container.Pages["home"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"));

                var transition = container.Pop(playAnimation: false).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("details.WillPopExit"),
                    "WillPopExit to start");
                await Awaitable.NextFrameAsync();
                Assert.That(eventLog, Is.EqualTo(new[] { "details.WillPopExit", "home.WillPopEnter" }));
                Assert.That(transition.IsCompleted, Is.False);

                willPopExit.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(eventLog, Does.Contain("details.DidPopExit"));
            }

            [Test]
            public async Task 同じpriorityのWillPushEnterが複数フレームかかる_全員の完了後に次のpriorityと遷移を進める()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                var eventLog = new List<string>();
                var firstCompletion = new TaskCompletionSource<bool>();
                var secondCompletion = new TaskCompletionSource<bool>();

                var transition = container.Push<TestPage>("home", playAnimation: false, loadAsync: false, onLoad: loaded =>
                {
                    loaded.page.EventLog = eventLog;
                    loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "later"), priority: 1);
                    loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "first")
                    {
                        WillPushEnterCompletion = firstCompletion.Task
                    }, priority: -1);
                    loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "second")
                    {
                        WillPushEnterCompletion = secondCompletion.Task
                    }, priority: -1);
                });

                await TransitionWaiter.WaitUntilAsync(
                    () => eventLog.Contains("first.WillPushEnter") && eventLog.Contains("second.WillPushEnter"),
                    "both listeners with the lower priority to start");
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(eventLog, Does.Not.Contain("later.WillPushEnter"));
                Assert.That(eventLog, Does.Not.Contain("first.DidPushEnter"));

                secondCompletion.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("second.WillPushEnterCompleted"),
                    "the second lifecycle listener to finish");
                await Awaitable.NextFrameAsync();

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(eventLog, Does.Not.Contain("page.WillPushEnter"));

                firstCompletion.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(eventLog, Does.Contain("page.Initialize"));
                Assert.That(eventLog, Does.Contain("first.WillPushEnterCompleted"));
                Assert.That(eventLog.IndexOf("page.WillPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("first.WillPushEnterCompleted")));
                Assert.That(eventLog.IndexOf("later.WillPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("page.WillPushEnter")));
                Assert.That(eventLog.IndexOf("later.WillPushEnterCompleted"),
                    Is.GreaterThan(eventLog.IndexOf("later.WillPushEnter")));
                Assert.That(eventLog.IndexOf("later.DidPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("later.WillPushEnterCompleted")));
                Assert.That(eventLog.IndexOf("page.DidPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("later.WillPushEnterCompleted")));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Pages[container.OrderedPagesIds[0]].gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task 同じイベントに複数の処理を登録する_並行して始めて完了を待つ()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var startedHandlers = new List<string>();
                var firstCompletion = new TaskCompletionSource<bool>();
                var secondCompletion = new TaskCompletionSource<bool>();
                var lifecycleEvent = new AnonymousPageLifecycleEvent();
                lifecycleEvent.OnWillPushEnter.Add(async () =>
                {
                    startedHandlers.Add("first");
                    await firstCompletion.Task;
                });
                lifecycleEvent.OnWillPushEnter.Add(async () =>
                {
                    startedHandlers.Add("second");
                    await secondCompletion.Task;
                });

                var transition = container.Push("home", playAnimation: false, loadAsync: false,
                    onLoad: loaded => loaded.page.AddLifecycleEvent(lifecycleEvent)).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => startedHandlers.Contains("first"),
                    "the first handler to start");
                await Awaitable.NextFrameAsync();
                Assert.That(startedHandlers, Is.EqualTo(new[] { "first", "second" }));
                Assert.That(transition.IsCompleted, Is.False);

                firstCompletion.SetResult(true);
                secondCompletion.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);
            }

            [Test]
            public async Task WillPushEnterが例外で失敗する_例外をログに出して遷移が未完了のまま残る()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var eventLog = new List<string>();
                var failingListener = new RecordingPageLifecycleEvent(eventLog, "failing")
                {
                    WillPushEnterCompletion =
                        Task.FromException(new InvalidOperationException("WillPushEnter failed."))
                };

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: WillPushEnter failed.");
                var transition = container.Push("home", playAnimation: false, loadAsync: false, onLoad: loaded =>
                {
                    loaded.page.AddLifecycleEvent(failingListener);
                    loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "later"), priority: 1);
                }).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("failing.WillPushEnter"),
                    "WillPushEnter to start");
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "failing.Initialize", "later.Initialize", "failing.WillPushEnter"
                }));
                Assert.That(transition.IsCompleted, Is.False);
                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.OrderedPagesIds, Is.Empty);
            }
        }

        public sealed class CallbackReceiver : PageContainerTest
        {
            [Test]
            public async Task 登録済みレシーバーがある_ライフサイクルの前後で入退場ページを通知する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                RegisterPage("details");
                var eventLog = new List<string>();
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingPageCallbackReceiver>();
                receiver.EventLog = eventLog;
                receiver.ObservedContainer = container;
                container.AddCallbackReceiver(receiver);
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false,
                    pageId: "home", loadAsync: false,
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"))));
                var home = container.Pages["home"];

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "home.Initialize", "BeforePush", "home.WillPushEnter", "home.WillPushEnterCompleted",
                    "home.DidPushEnter", "AfterPush"
                }));
                eventLog.Clear();

                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false,
                    pageId: "details", loadAsync: false,
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details"))));
                Assert.That(receiver.PageIdsAtCallback, Is.EquivalentTo(new[] { "home" }));
                Assert.That(receiver.OrderedPageIdsAtCallback, Is.EqualTo(new[] { "home" }));
                Assert.That(receiver.IsInTransitionAtCallback, Is.True);
                var details = container.Pages["details"];
                var detailsObject = details.gameObject;

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(receiver.PageIdsAtCallback, Is.EquivalentTo(new[] { "home", "details" }));
                Assert.That(receiver.OrderedPageIdsAtCallback, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(receiver.IsInTransitionAtCallback, Is.True);
                await TransitionWaiter.WaitUntilAsync(() => detailsObject == null, "the details page to be destroyed");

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
                    ("BeforePush", home, (RuntimePage)null),
                    ("AfterPush", home, (RuntimePage)null),
                    ("BeforePush", details, home),
                    ("AfterPush", details, home),
                    ("BeforePop", home, details),
                    ("AfterPop", home, details)
                }));
            }

            [Test]
            public async Task レシーバーの登録を解除した_後続の遷移を通知しない()
            {
                var container = CreateContainer();
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingPageCallbackReceiver>();
                container.AddCallbackReceiver(receiver);
                await PushPagesAsync(container, "home");
                Assert.That(receiver.Calls, Has.Count.EqualTo(2));
                receiver.Calls.Clear();

                container.RemoveCallbackReceiver(receiver);
                await PushPagesAsync(container, "details");
                var detailsObject = container.Pages["details"].gameObject;
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => detailsObject == null, "the details page to be destroyed");

                Assert.That(receiver.Calls, Is.Empty);
            }

            [Test]
            public async Task Awake前からレシーバーコンポーネントがある_明示登録なしで遷移を通知する()
            {
                var container = CreateContainer(configureBeforeAwake: pageContainer =>
                    pageContainer.gameObject.AddComponent<RecordingPageCallbackReceiver>());
                var receiver = container.GetComponent<RecordingPageCallbackReceiver>();

                await PushPagesAsync(container, "home");

                var home = container.Pages["home"];
                Assert.That(receiver.Calls, Is.EqualTo(new[]
                {
                    ("BeforePush", home, (RuntimePage)null), ("AfterPush", home, (RuntimePage)null)
                }));
            }
        }

        public sealed class Preload : PageContainerTest
        {
            [Test]
            public async Task 非同期ロードを要求する_要求とロード完了を区別して取得できる()
            {
                var container = CreateContainer();
                RegisterPage("home");
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);

                var preload = container.Preload("home", loadAsync: true).AsTask();

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.False);
                Assert.That(preload.IsCompleted, Is.False);

                _scene.AssetLoader.CompleteAsyncLoad("home");
                await TransitionWaiter.WaitAsync(preload);

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.Zero);
                container.ReleasePreloaded("home");
            }

            [Test]
            public async Task 非同期ロードに失敗する_要求済みで未ロードのまま失敗を返す()
            {
                var container = CreateContainer();
                RegisterPage("home");

                await TransitionWaiter.WaitForFailureAsync<TimeoutException>(() =>
                {
                    var preload = container.Preload("home", loadAsync: true);
                    _scene.AssetLoader.FailAsyncLoad("home", new TimeoutException());
                    return preload;
                });

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.False);
                container.ReleasePreloaded("home");
            }

            [Test]
            public async Task 同期ロードを指定する_ロード済みとして取得できる()
            {
                var container = CreateContainer();
                RegisterPage("home");

                await TransitionWaiter.WaitAsync(container.Preload("home", loadAsync: false));

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.Zero);
                container.ReleasePreloaded("home");
            }

            [Test]
            public async Task ロード済みのキーを再度要求する_既存のリソースを保持して失敗を返す()
            {
                var container = CreateContainer();
                RegisterPage("home");
                await TransitionWaiter.WaitAsync(container.Preload("home", loadAsync: false));

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Preload("home", loadAsync: false));

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);
                container.ReleasePreloaded("home");
            }
        }

        public sealed class ReleasePreloaded : PageContainerTest
        {
            [Test]
            public async Task ロード済みのキーを指定する_リソースを解放して先読み状態を解除する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                await TransitionWaiter.WaitAsync(container.Preload("home", loadAsync: false));

                container.ReleasePreloaded("home");

                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public void 未要求のキーを指定する_例外を投げる()
            {
                var container = CreateContainer();

                Assert.That(() => container.ReleasePreloaded("missing"), Throws.InvalidOperationException);
                Assert.That(_scene.AssetLoader.ReleaseCount("missing"), Is.Zero);
            }
        }

        public sealed class OnDestroy : PageContainerTest
        {
            [Test]
            public async Task 破棄時のCleanupが有効_保持している全ページを後始末してアセットを解放する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home", "details");
                var eventLog = new List<string>();
                container.Pages["home"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"));
                container.Pages["details"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details"));
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                try
                {
                    settings.CallCleanupWhenDestroy = true;
                    Object.Destroy(container.gameObject);
                    await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }

                Assert.That(eventLog, Is.EquivalentTo(new[] { "home.Cleanup", "details.Cleanup" }));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
            }
        }

        public sealed class Find : PageContainerTest
        {
            [Test]
            public async Task 名前付きコンテナが生存している_破棄されるまで名前で取得できる()
            {
                var containerName = Guid.NewGuid().ToString();
                var container = CreateContainer(containerName);
                var containerObject = container.gameObject;
                Assert.That(PageContainer.Find(containerName), Is.SameAs(container));
                Assert.That(PageContainer.Instances, Does.Contain(container));

                Object.Destroy(containerObject);
                await TransitionWaiter.WaitUntilAsync(() => containerObject == null, "the container to be destroyed");

                Assert.That(PageContainer.Find(containerName), Is.Null);
                Assert.That(PageContainer.Instances.Exists(instance => ReferenceEquals(instance, container)), Is.False);
            }
        }

        public sealed class Of : PageContainerTest
        {
            [Test]
            public async Task 表示中のページのTransformを指定する_所属するコンテナを返す()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var pageTransform = container.Pages["home"].transform;

                Assert.That(PageContainer.Of(pageTransform), Is.SameAs(container));
            }
        }

        private PageContainer CreateContainer(string containerName = null, Action<PageContainer> configureBeforeAwake = null)
        {
            var nameField = typeof(PageContainer).GetField("_name", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(typeof(PageContainer).FullName, "_name");
            return _scene.CreateContainer<PageContainer>(container =>
            {
                nameField.SetValue(container, containerName ?? Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
                configureBeforeAwake?.Invoke(container);
            });
        }

        private RuntimePage RegisterPage(string resourceKey)
        {
            return _scene.CreatePrefab(resourceKey).AddComponent<RuntimePage>();
        }

        private async Task PushPagesAsync(PageContainer container, params string[] resourceKeys)
        {
            foreach (var resourceKey in resourceKeys)
            {
                RegisterPage(resourceKey);
                await TransitionWaiter.WaitAsync(container.Push(resourceKey, playAnimation: false,
                    pageId: resourceKey, loadAsync: false));
            }
        }

        private static void AddFailingAnimation(RuntimePage page,
            List<PageTransitionAnimationContainer.TransitionAnimation> animations,
            TransitionAnimationFailurePoint failurePoint)
        {
            var animation = page.gameObject.AddComponent<FailingTransitionAnimation>();
            animation.FailurePoint = failurePoint;
            animations.Add(new PageTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.MonoBehaviour,
                AnimationBehaviour = animation
            });
        }

        private static void AddAnimation(RuntimePage prefab, List<PageTransitionAnimationContainer.TransitionAnimation> animations)
        {
            animations.Add(new PageTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.MonoBehaviour,
                AnimationBehaviour = prefab.gameObject.AddComponent<RecordingTransitionAnimation>()
            });
        }
    }
}
