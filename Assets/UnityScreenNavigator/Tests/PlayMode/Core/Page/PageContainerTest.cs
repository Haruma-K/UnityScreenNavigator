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

            private static readonly string[] EventsBeforeCommit =
            {
                "OnLoad", "details.Initialize", "BeforePush", "details.WillPushEnter", "home.WillPushExit"
            };

            private static readonly string[] EventsAfterCommit =
            {
                "loading.DidPushExit", "details.DidPushEnter", "AfterPush"
            };

            [TestCase(0, 5, 3)]
            [TestCase(1, 1, 2)]
            [TestCase(2, 10, 3)]
            [TestCase(2, 1, 1)]
            public async Task 画面以外の子がある_既存の子の順序を保って描画順に追加する(
                int nonScreenIndex, int renderingOrder, int expectedSiblingIndex)
            {
                var container = CreateContainer();
                RegisterPage("back").RenderingOrder = 0;
                RegisterPage("front").RenderingOrder = 5;
                RegisterPage("new-page").RenderingOrder = renderingOrder;
                await TransitionWaiter.WaitAsync(container.Push("back", playAnimation: false, pageId: "back"));
                await TransitionWaiter.WaitAsync(container.Push("front", playAnimation: false, pageId: "front"));
                var nonScreen = new GameObject("Non-screen child", typeof(RectTransform)).transform;
                nonScreen.SetParent(container.transform, false);
                nonScreen.SetSiblingIndex(nonScreenIndex);

                await TransitionWaiter.WaitAsync(container.Push("new-page", playAnimation: false, pageId: "new-page"));

                var expectedChildren = new List<Transform>
                {
                    container.Pages["back"].transform, container.Pages["front"].transform
                };
                expectedChildren.Insert(nonScreenIndex, nonScreen);
                expectedChildren.Insert(expectedSiblingIndex, container.Pages["new-page"].transform);
                Assert.That(container.transform.Cast<Transform>().Select(child => child.gameObject),
                    Is.EqualTo(expectedChildren.Select(child => child.gameObject)));
            }

            [Test]
            public async Task 空のコンテナにIDを指定してアニメーションなしで遷移する_指定IDのページを初期化して表示する()
            {
                var container = CreateContainer();
                var prefab = RegisterPage("home");
                AddAnimation(prefab, prefab.AnimationContainer.PushEnterAnimations);
                var eventLog = new List<string>();
                var loadedPages = new List<(string pageId, RuntimePage page)>();

                var transition = container.Push("home", playAnimation: false, pageId: "initial", onLoad: loadedPage =>
                {
                    loadedPages.Add(loadedPage);
                    eventLog.Add("OnLoad");
                    loadedPage.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"));
                });
                Assert.That(loadedPages, Has.Count.EqualTo(1));
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "initial" }));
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
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                Assert.That(loadedPages, Is.EqualTo(new[] { ("initial", page) }));
                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "OnLoad", "home.Initialize", "home.WillPushEnter", "home.WillPushEnterCompleted", "home.DidPushEnter"
                }));
            }

            [Test]
            public async Task 履歴のあるコンテナにIDを省略して遷移する_ロードとアニメーションの完了後に新しいページを表示する()
            {
                var container = CreateContainer();
                var homePrefab = RegisterPage("home");
                AddAnimation(homePrefab, homePrefab.AnimationContainer.PushExitAnimations);
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false));
                var homeId = container.OrderedPageIds[0];
                var home = container.Pages[homeId];

                var detailsPrefab = RegisterPage("details");
                AddAnimation(detailsPrefab, detailsPrefab.AnimationContainer.PushEnterAnimations);
                var loadedPages = new List<(string pageId, RuntimePage page)>();

                (string[] history, bool isInTransition) stateOnCompletion = default;
                var transition = PushDetailsAsync().AsTask();

                async Awaitable PushDetailsAsync()
                {
                    _scene.AssetLoader.CompletesImmediately = false;
                    await container.Push("details", playAnimation: true, onLoad: loadedPages.Add);
                    stateOnCompletion = (container.OrderedPageIds.ToArray(), container.IsInTransition);
                }

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(loadedPages, Is.Empty);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { homeId }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);

                _scene.AssetLoader.CompleteLoad("details");
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(_scene.AssetLoader.LoadCount("details"), Is.EqualTo(1));
                Assert.That(loadedPages, Has.Count.EqualTo(1));
                var (detailsId, details) = loadedPages[0];
                Assert.That(detailsId, Is.Not.Null.And.Not.Empty);
                Assert.That(detailsId, Is.Not.EqualTo(homeId));
                Assert.That(stateOnCompletion.history, Is.EqualTo(new[] { homeId, detailsId }));
                Assert.That(stateOnCompletion.isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { homeId, detailsId }));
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
            public async Task 再生時間が0以下のアニメーションで遷移する_ページを最終状態で表示する(
                [Values(0f, -1f)] float duration)
            {
                var container = CreateContainer();
                var prefab = RegisterPage("home");
                var animation = SimpleTransitionAnimationObject.CreateInstance(duration: duration, afterAlpha: 0.5f);
                prefab.AnimationContainer.PushEnterAnimations.Add(new PageTransitionAnimationContainer.TransitionAnimation
                {
                    AssetType = AnimationAssetType.ScriptableObject,
                    AnimationObject = animation
                });

                try
                {
                    await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: true, pageId: "home"));

                    var page = container.Pages["home"];
                    Assert.That(page.gameObject.activeInHierarchy, Is.True);
                    Assert.That(page.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                    Assert.That(page.TransitionAnimationProgress, Is.EqualTo(1f));
                    Assert.That(page.IsTransitioning, Is.False);
                }
                finally
                {
                    Object.Destroy(animation);
                }
            }

            [Test]
            public async Task ロードに失敗する_例外を返し再び遷移できる()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("details");
                var loadedPages = new List<(string pageId, RuntimePage page)>();
                var loadException = new TimeoutException("Load failed.");

                LogAssert.Expect(LogType.Exception, "TimeoutException: Load failed.");
                _scene.AssetLoader.CompletesImmediately = false;
                var transition = container.Push("details", playAnimation: false, onLoad: loadedPages.Add);
                _scene.AssetLoader.FailLoad("details", loadException);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.SameAs(loadException));
                Assert.That(isInTransition, Is.False);
                Assert.That(loadedPages, Is.Empty);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(container.Pages["home"].gameObject.activeInHierarchy, Is.True);

                _scene.AssetLoader.CompletesImmediately = true;
                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false,
                    pageId: "details"));
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task ページでない型を指定する_生成したオブジェクトを残さずアセットを解放する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");

                await TransitionWaiter.WaitForFailureAsync<InvalidCastException>(
                    () => container.Push(typeof(CanvasGroup), "home", playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => Object
                    .FindObjectsByType<CanvasGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .All(canvasGroup => canvasGroup.name != "home(Clone)"), "the instantiated object to be destroyed");

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 履歴にあるページのIDを指定する_既存のページを保持したまま拒否する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];

                await TransitionWaiter.WaitForFailureAsync<ArgumentException>(
                    () => container.Push("home", playAnimation: false, pageId: "home"));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Pages["home"], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => home == null, "the existing page to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task アニメーションの開始前に失敗する_新しいページを破棄して遷移前の状態に戻す(
                [ValueSource(nameof(EventsBeforeCommit))] string failingEvent)
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                var homeCanvasGroup = home.GetComponent<CanvasGroup>();
                var homeRect = (RectTransform)home.transform;
                homeCanvasGroup.alpha = 0.5f;
                homeRect.anchoredPosition = Vector2.left * 100f;
                homeRect.localScale = Vector3.one * 2f;
                var eventLog = new List<string>();
                var homeListener = new RecordingPageLifecycleEvent(eventLog, "home") { FailingEvent = failingEvent };
                home.AddLifecycleEvent(homeListener);
                var receiver = AddRecordingReceiver(container, eventLog, failingEvent);
                RegisterPage("details");
                GameObject detailsObject = null;

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("details",
                    playAnimation: true, pageId: "details", onLoad: loaded =>
                    {
                        detailsObject = loaded.page.gameObject;
                        loaded.page.AddLifecycleEvent(
                            new RecordingPageLifecycleEvent(eventLog, "details") { FailingEvent = failingEvent });
                        if (failingEvent == "OnLoad")
                            throw new InvalidOperationException("OnLoad failed.");
                    }));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(homeCanvasGroup.alpha, Is.EqualTo(0.5f));
                Assert.That(homeRect.anchoredPosition, Is.EqualTo(Vector2.left * 100f));
                Assert.That(homeRect.localScale, Is.EqualTo(Vector3.one * 2f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                await TransitionWaiter.WaitUntilAsync(() => detailsObject == null, "the new page to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);

                homeListener.FailingEvent = null;
                receiver.FailingEvent = null;
                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false,
                    pageId: "details"));
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task 退場ページの複数の処理と入場ページの処理が失敗する_すべての例外を入れ子にせずまとめて返す()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("details");
                var eventLog = new List<string>();
                foreach (var listenerName in new[] { "first", "second" })
                    container.Pages["home"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, listenerName)
                    {
                        FailingEvent = $"{listenerName}.WillPushExit"
                    });

                LogAssert.Expect(LogType.Exception, new Regex("failed."));
                var (exception, _) = await WaitForExceptionAsync(container, container.Push("details",
                    playAnimation: false, onLoad: loaded => loaded.page.AddLifecycleEvent(
                        new RecordingPageLifecycleEvent(eventLog, "details") { FailingEvent = "details.WillPushEnter" })));

                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EquivalentTo(new[]
                    {
                        "first.WillPushExit failed.", "second.WillPushExit failed.", "details.WillPushEnter failed."
                    }));
            }

            [Test]
            public async Task 初期化を始めたページの遷移が失敗する_非表示にして例外を返しCleanupの完了後に破棄する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                GameObject homeObject = null;

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: home.WillPushEnter failed.");
                await WaitForExceptionAsync(container, container.Push("home", playAnimation: false,
                    onLoad: loaded =>
                    {
                        homeObject = loaded.page.gameObject;
                        loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home")
                        {
                            FailingEvent = "home.WillPushEnter",
                            CleanupCompletion = cleanup.Task
                        });
                    }));

                Assert.That(eventLog, Is.EqualTo(new[] { "home.Initialize", "home.WillPushEnter", "home.Cleanup" }));
                Assert.That(homeObject.activeSelf, Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);

                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the new page to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task WillPushEnterがキャンセルされる_Cleanupの完了を待たず入場ページの遷移を終える()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var willPushEnter = new AwaitableCompletionSource();
                var cleanup = new AwaitableCompletionSource();
                var cleanupStarted = false;
                RuntimePage page = null;
                var push = container.Push("home", playAnimation: false, onLoad: loaded =>
                {
                    page = loaded.page;
                    page.AddLifecycleEvent(onWillPushEnter: () => willPushEnter.Awaitable,
                        onCleanup: () =>
                        {
                            cleanupStarted = true;
                            return cleanup.Awaitable;
                        });
                }).AsTask();

                try
                {
                    LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                    willPushEnter.SetCanceled();
                    await TransitionWaiter.WaitUntilAsync(() => push.IsCompleted, "the push to be canceled");

                    Assert.That(push.IsCanceled, Is.True);
                    Assert.That(cleanupStarted, Is.True);
                    Assert.That(container.Pages, Is.Empty);
                    Assert.That(container.IsInTransition, Is.False);
                    Assert.That(page.IsTransitioning, Is.False);
                    Assert.That(page.TransitionAnimationType, Is.Null);
                }
                finally
                {
                    cleanup.SetResult();
                }
            }

            [Test]
            public async Task 失敗したページのCleanupも失敗する_Cleanupの例外はログに出し元の例外を返して破棄する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var eventLog = new List<string>();
                GameObject homeObject = null;

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: cleanup.Cleanup failed.");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: enter.WillPushEnter failed.");
                var (exception, _) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: false, onLoad: loaded =>
                    {
                        homeObject = loaded.page.gameObject;
                        loaded.page.AddLifecycleEvent(
                            new RecordingPageLifecycleEvent(eventLog, "enter") { FailingEvent = "enter.WillPushEnter" });
                        loaded.page.AddLifecycleEvent(
                            new RecordingPageLifecycleEvent(eventLog, "cleanup") { FailingEvent = "cleanup.Cleanup" });
                    }));

                Assert.That(exception.Message, Is.EqualTo("enter.WillPushEnter failed."));
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the new page to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task WillPushEnterの待機中に新しいページが破棄される_遷移前の状態に戻して例外を返す()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                RegisterPage("details");
                RuntimePage details = null;
                var willPushEnter = new TaskCompletionSource<bool>();
                var transition = container.Push("details", playAnimation: false, onLoad: loaded =>
                {
                    details = loaded.page;
                    details.AddLifecycleEvent(new RecordingPageLifecycleEvent(new List<string>(), "details")
                    {
                        WillPushEnterCompletion = willPushEnter.Task
                    });
                });

                Object.DestroyImmediate(details.gameObject);
                LogAssert.Expect(LogType.Exception, new Regex(nameof(InvalidOperationException)));
                willPushEnter.SetResult(true);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "details" }));
            }

            [Test]
            public async Task WillPushEnterの待機中にPageコンポーネントだけが破棄される_生成したGameObjectも破棄する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var willPushEnter = new AwaitableCompletionSource();
                RuntimePage page = null;
                var transition = container.Push("home", playAnimation: false, onLoad: loaded =>
                {
                    page = loaded.page;
                    page.AddLifecycleEvent(onWillPushEnter: () => willPushEnter.Awaitable);
                });
                var pageObject = page.gameObject;

                Object.DestroyImmediate(page);
                LogAssert.Expect(LogType.Exception, new Regex(nameof(InvalidOperationException)));
                willPushEnter.SetResult();
                var (exception, _) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                await TransitionWaiter.WaitUntilAsync(() => pageObject == null, "the page GameObject to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 初期化前のonLoadが失敗する_Cleanupを呼ばずに破棄する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var eventLog = new List<string>();

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: OnLoad failed.");
                await WaitForExceptionAsync(container, container.Push("home", playAnimation: false,
                    onLoad: loaded =>
                    {
                        loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"));
                        throw new InvalidOperationException("OnLoad failed.");
                    }));

                Assert.That(eventLog, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 先読み済みのページの遷移が失敗する_先読みしたアセットを保持する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(() => container.Push("home",
                    playAnimation: false, onLoad: _ => throw new InvalidOperationException()));

                // Push loads its own handle even if the resource is preloaded, so only that handle is released.
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(2));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                Assert.That(container.IsPreloaded("home"), Is.True);

                container.ReleasePreloaded("home");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(2));
            }

            [Test]
            public async Task アニメーションの終了後に失敗する_新しいページへの遷移を確定して例外を返す(
                [ValueSource(nameof(EventsAfterCommit))] string failingEvent)
            {
                var container = CreateContainer();
                RegisterPage("loading");
                await TransitionWaiter.WaitAsync(container.Push("loading", playAnimation: false, stack: false,
                    pageId: "loading"));
                var loadingObject = container.Pages["loading"].gameObject;
                var eventLog = new List<string>();
                container.Pages["loading"].AddLifecycleEvent(
                    new RecordingPageLifecycleEvent(eventLog, "loading") { FailingEvent = failingEvent });
                AddRecordingReceiver(container, eventLog, failingEvent);
                container.AddCallbackReceiver(onAfterPush: _ => eventLog.Add("NextReceiver.AfterPush"));
                RegisterPage("details");

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("details",
                    playAnimation: false, pageId: "details",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(
                        new RecordingPageLifecycleEvent(eventLog, "details") { FailingEvent = failingEvent })));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "details" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "details" }));
                var details = container.Pages["details"];
                Assert.That(details.gameObject.activeInHierarchy, Is.True);
                Assert.That(details.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(details.IsTransitioning, Is.False);
                Assert.That(details.TransitionAnimationType, Is.Null);
                await TransitionWaiter.WaitUntilAsync(() => loadingObject == null, "the unstacked page to be destroyed");
                Assert.That(eventLog.SkipWhile(loggedEvent => loggedEvent != "loading.DidPushExit"), Is.EqualTo(new[]
                {
                    "loading.DidPushExit", "details.DidPushEnter", "AfterPush", "NextReceiver.AfterPush", "loading.Cleanup"
                }));
                Assert.That(_scene.AssetLoader.ReleaseCount("loading"), Is.EqualTo(1));
            }

            [Test]
            public async Task stack無効のページのCleanupが失敗する_例外をログに出してページを破棄する()
            {
                var container = CreateContainer();
                RegisterPage("loading");
                await TransitionWaiter.WaitAsync(container.Push("loading", playAnimation: false, stack: false,
                    pageId: "loading"));
                var loadingObject = container.Pages["loading"].gameObject;
                container.Pages["loading"].AddLifecycleEvent(
                    new RecordingPageLifecycleEvent(new List<string>(), "loading") { FailingEvent = "loading.Cleanup" });

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: loading.Cleanup failed.");
                await PushPagesAsync(container, "details");
                await TransitionWaiter.WaitUntilAsync(() => loadingObject == null, "the unstacked page to be destroyed");

                Assert.That(_scene.AssetLoader.ReleaseCount("loading"), Is.EqualTo(1));
            }

            [Test]
            public async Task Cleanupを待つページと同じIDを指定する_新しいページを保持して古いページだけを破棄する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var oldPageObject = container.Pages["home"].gameObject;
                var cleanup = new TaskCompletionSource<bool>();
                container.Pages["home"].AddLifecycleEvent(
                    new RecordingPageLifecycleEvent(new List<string>(), "home") { CleanupCompletion = cleanup.Task });
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));

                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false,
                    pageId: "home"));
                cleanup.SetResult(true);
                await TransitionWaiter.WaitUntilAsync(() => oldPageObject == null, "the old page to be destroyed");

                Assert.That(container.Pages["home"].gameObject.activeInHierarchy, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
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

                    _scene.AssetLoader.CompletesImmediately = false;
                    var transition = container.Push("home", playAnimation: false);
                    Assert.That(container.GetComponent<CanvasGroup>().interactable, Is.False);
                    Assert.That(other.GetComponent<CanvasGroup>().interactable, Is.EqualTo(!controlAllContainers));

                    _scene.AssetLoader.CompleteLoad("home");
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
                RegisterPage("home");
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousEnableInteraction = settings.EnableInteractionInTransition;
                var previousControlAll = settings.ControlInteractionsOfAllContainers;
                try
                {
                    settings.EnableInteractionInTransition = false;
                    settings.ControlInteractionsOfAllContainers = false;
                    _scene.AssetLoader.CompletesImmediately = false;
                    var transition = container.Push("home", playAnimation: false);

                    Assert.That(container.Interactable, Is.EqualTo(!interactable));
                    Assert.That(canvasGroup.interactable, Is.False);
                    container.Interactable = interactable;
                    Assert.That(container.Interactable, Is.EqualTo(interactable));
                    Assert.That(canvasGroup.interactable, Is.False);

                    _scene.AssetLoader.CompleteLoad("home");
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
            public async Task 遷移中にPushとPopを要求する_どちらも拒否し元の遷移完了後に再び遷移できる()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("details");
                RegisterPage("extra");
                _scene.AssetLoader.CompletesImmediately = false;
                var transition = container.Push("details", playAnimation: false, pageId: "details");

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Push("extra", playAnimation: false));
                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Pop(playAnimation: false));

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));

                _scene.AssetLoader.CompleteLoad("details");
                await TransitionWaiter.WaitAsync(transition);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(container.IsInTransition, Is.False);

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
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
                    pageId: "loading"));
                var loadingPage = container.Pages["loading"];
                var loadingObject = loadingPage.gameObject;
                Assert.That(loadingObject.activeInHierarchy, Is.True);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "loading" }));

                await PushPagesAsync(container, "details");
                await TransitionWaiter.WaitUntilAsync(() => loadingObject == null, "the unstacked page to be destroyed");

                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "details" }));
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
                    pageId: "home", onLoad: loaded => loadedPage = loaded.page));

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
                    pageId: "home"));

                Assert.That(container.Pages["home"], Is.TypeOf<TestPage>());
                Assert.That(container.Pages["home"].gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task 入退場アニメーションが失敗する_両方のページに最終状態を適用して両方の例外を返す(
                [ValueSource(typeof(FailingTransitionAnimation), nameof(FailingTransitionAnimation.FailurePoints))]
                TransitionAnimationFailurePoint failurePoint)
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                AddFailingAnimation(home, home.AnimationContainer.PushExitAnimations, failurePoint);
                RegisterPage("details");

                LogAssert.Expect(LogType.Exception, new Regex($"{failurePoint} failed."));
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("details",
                    playAnimation: true, pageId: "details", onLoad: loaded => AddFailingAnimation(
                        loaded.page, loaded.page.AnimationContainer.PushEnterAnimations, failurePoint)));

                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EqualTo(new[] { $"{failurePoint} failed.", $"{failurePoint} failed." }));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "details" }));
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

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
            }

            [Test]
            public async Task 入場アニメーションの再生中に進捗の通知先が例外を投げる_遷移を確定して通知先の例外を返す()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var listenerException = new InvalidOperationException("Playback progress listener failed.");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Playback progress listener failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: true, pageId: "home", onLoad: loaded =>
                    {
                        var page = loaded.page;
                        AddAnimation(page, page.AnimationContainer.PushEnterAnimations);
                        var enterAnimation = page.GetComponent<RecordingTransitionAnimation>();
                        enterAnimation.SetupPerformed += () =>
                        {
                            page.GetComponent<CanvasGroup>().alpha = 0.5f;
                            page.transform.localScale = Vector3.one * 0.5f;
                        };
                        page.TransitionAnimationProgressChanged += progress =>
                        {
                            if (enterAnimation.SetupCalled && progress == 0f)
                                throw listenerException;
                        };
                    }));

                Assert.That(exception, Is.SameAs(listenerException));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                var displayedPage = container.Pages["home"];
                Assert.That(displayedPage.GetComponent<RecordingTransitionAnimation>().LastTime, Is.Zero);
                Assert.That(displayedPage.gameObject.activeInHierarchy, Is.True);
                Assert.That(displayedPage.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(displayedPage.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(displayedPage.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(displayedPage.IsTransitioning, Is.False);
            }

            [Test]
            public async Task アニメーションの失敗後に進捗の通知先も例外を投げる_遷移を確定してアニメーションの例外を返す()
            {
                var container = CreateContainer();
                RegisterPage("home");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Progress listener failed.");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Setup failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: true, pageId: "home", onLoad: loaded =>
                    {
                        AddFailingAnimation(loaded.page, loaded.page.AnimationContainer.PushEnterAnimations,
                            TransitionAnimationFailurePoint.Setup);
                        loaded.page.TransitionAnimationProgressChanged += progress =>
                        {
                            if (progress == 1f)
                                throw new InvalidOperationException("Progress listener failed.");
                        };
                    }));

                Assert.That(exception.Message, Is.EqualTo("Setup failed."));
                Assert.That(container.Pages["home"].GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(isInTransition, Is.False);
            }

            [Test]
            public async Task 入場アニメーションがコンテナの破棄後に失敗する_アセットを一度だけ解放しアニメーションの例外を含むキャンセルを返す()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var eventLog = new List<string>();

                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Push("home",
                    playAnimation: true, pageId: "home", onLoad: loaded =>
                    {
                        loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"));
                        AddAnimation(loaded.page, loaded.page.AnimationContainer.PushEnterAnimations);
                        loaded.page.GetComponent<RecordingTransitionAnimation>().SetupPerformed += () =>
                        {
                            Object.DestroyImmediate(container.gameObject);
                            throw new InvalidOperationException("Animation failed after destroy.");
                        };
                    }));

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException?.Message, Is.EqualTo("Animation failed after destroy."));
                Assert.That(isInTransition, Is.False);
                Assert.That(eventLog, Does.Not.Contain("home.DidPushEnter"));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 入退場アニメーションの再生中にコンテナを破棄する_両方の例外を1つのキャンセルにまとめて返す()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                AddFailingAnimation(home, home.AnimationContainer.PushExitAnimations,
                    TransitionAnimationFailurePoint.SetTime);
                RegisterPage("details");
                RuntimePage details = null;
                var transition = container.Push("details", playAnimation: true, onLoad: loaded =>
                {
                    details = loaded.page;
                    AddFailingAnimation(details, details.AnimationContainer.PushEnterAnimations,
                        TransitionAnimationFailurePoint.SetTime);
                });

                await DestroyContainerDuringAnimationAsync(container, details);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception.InnerException).InnerExceptions, Has.Count.EqualTo(2));
                Assert.That(isInTransition, Is.False);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task DidPushEnterで最初のページが破棄される_履歴とアセットを残さない()
            {
                var container = CreateContainer();
                RegisterPage("home");

                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false, pageId: "home",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(
                        onDidPushEnter: () => Object.DestroyImmediate(loaded.page.gameObject))));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.Empty);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 履歴がありDidPushEnterで入場ページが破棄される_履歴の最上位ページを再表示する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                RegisterPage("details");

                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false, pageId: "details",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(
                        onDidPushEnter: () => Object.DestroyImmediate(loaded.page.gameObject))));

                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
            }

            [Test]
            public async Task Push中に複数の履歴ページが破棄される_Popで生存しているページに戻る()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "root", "first", "second");
                RegisterPage("top");

                await TransitionWaiter.WaitAsync(container.Push("top", playAnimation: false, pageId: "top",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(onWillPushEnter: () =>
                    {
                        Object.DestroyImmediate(container.Pages["first"].gameObject);
                        Object.DestroyImmediate(container.Pages["second"].gameObject);
                        return AwaitableUtility.Completed();
                    })));

                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "root", "top" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "root", "top" }));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "first", "second" }));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.Pages["root"].gameObject.activeInHierarchy, Is.True);
            }

            [Test]
            public async Task 退場ページの破棄後にWillPushEnterが失敗する_残ったページを再表示する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "root", "home");
                RegisterPage("details");
                const string failureMessage = "details.WillPushEnter failed.";

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failureMessage}");
                var (exception, _) = await WaitForExceptionAsync(container, container.Push("details",
                    playAnimation: false, onLoad: loaded => loaded.page.AddLifecycleEvent(onWillPushEnter: () =>
                    {
                        Object.DestroyImmediate(container.Pages["home"].gameObject);
                        throw new InvalidOperationException(failureMessage);
                    })));

                Assert.That(exception.Message, Is.EqualTo(failureMessage));
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "root" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "root" }));
                Assert.That(container.Pages["root"].gameObject.activeInHierarchy, Is.True);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task DidPushExitで入場ページが破棄される_DidPushEnterを呼ばずに遷移を終える()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("details");
                RuntimePage details = null;
                GameObject notifiedPageObject = null;
                container.Pages["home"].AddLifecycleEvent(
                    onDidPushExit: () => Object.DestroyImmediate(details.gameObject));

                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false, onLoad: loaded =>
                {
                    details = loaded.page;
                    details.AddLifecycleEvent(onDidPushEnter: () => notifiedPageObject = details.gameObject);
                }));

                Assert.That(notifiedPageObject, Is.Null);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
            }

            [Test]
            public async Task WillPushEnterの待機中に退場ページを破棄する_相手の指定がないアニメーションで入場する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var homeObject = container.Pages["home"].gameObject;
                var detailsPrefab = RegisterPage("details");
                var enterAnimations = detailsPrefab.AnimationContainer.PushEnterAnimations;
                AddAnimation(detailsPrefab, enterAnimations);
                enterAnimations[0].PartnerPageIdentifierRegex = "^home$";
                AddAnimation(detailsPrefab, enterAnimations);
                var eventLog = new List<string>();
                var willPushEnter = new TaskCompletionSource<bool>();

                var transition = container.Push("details", playAnimation: true, pageId: "details",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details")
                    {
                        WillPushEnterCompletion = willPushEnter.Task
                    }));
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("details.WillPushEnter"),
                    "WillPushEnter to start");
                Object.Destroy(homeObject);
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the exit page to be destroyed");
                willPushEnter.SetResult(true);
                await TransitionWaiter.WaitAsync(transition);

                var details = container.Pages["details"];
                var animation = (RecordingTransitionAnimation)details.AnimationContainer.PushEnterAnimations[1]
                    .AnimationBehaviour;
                Assert.That(animation.LastTime, Is.EqualTo(animation.Duration));
                Assert.That(eventLog, Does.Contain("details.DidPushEnter"));
            }

            [Test]
            public async Task ロード中にコンテナを破棄する_ロードをキャンセルしてページを生成しない()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var loadedPages = new List<(string pageId, RuntimePage page)>();
                _scene.AssetLoader.CompletesImmediately = false;
                var transition = container.Push("home", playAnimation: false, onLoad: loadedPages.Add);

                await DestroyContainerAsync(container);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(isInTransition, Is.False);
                Assert.That(loadedPages, Is.Empty);
                Assert.That(_scene.AssetLoader.PendingLoadCount("home"), Is.Zero);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task コンテナ破棄のキャンセル通知中にロードが失敗する_ロード例外を含むキャンセルを返す()
            {
                var container = CreateContainer();
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.CompletesDuringCancellation = true;
                var transition = container.Push("missing", playAnimation: false);

                await DestroyContainerAsync(container);
                var (exception, _) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.TypeOf<InvalidOperationException>()
                    .With.Message.EqualTo("No GameObject prefab registered for 'missing'."));
            }

            [Test]
            public async Task キャンセルに応じないロード中にコンテナを破棄する_完了を待たず終了し遅れて届いたアセットを解放する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var loadedPages = new List<(string pageId, RuntimePage page)>();
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                var transition = container.Push("home", playAnimation: false, onLoad: loadedPages.Add);

                await DestroyContainerAsync(container);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);
                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(isInTransition, Is.False);

                _scene.AssetLoader.CompleteLoad("home");
                Assert.That(loadedPages, Is.Empty);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task ロード中にコンテナを破棄する_キャンセルを受けた呼び出し元は破棄されたコンテナを取得できない()
            {
                var containerName = Guid.NewGuid().ToString();
                var container = CreateContainer(containerName);
                RegisterPage("home");
                _scene.AssetLoader.CompletesImmediately = false;
                var foundContainer = container;
                var instancesContainDestroyedContainer = true;
                var transition = FindContainerAfterCancellationAsync();

                await DestroyContainerAsync(container);
                await TransitionWaiter.WaitAsync(transition);

                Assert.That(ReferenceEquals(foundContainer, null), Is.True);
                Assert.That(instancesContainDestroyedContainer, Is.False);

                async Awaitable FindContainerAfterCancellationAsync()
                {
                    try
                    {
                        await container.Push("home", playAnimation: false);
                    }
                    catch (OperationCanceledException)
                    {
                        foundContainer = PageContainer.Find(containerName);
                        instancesContainDestroyedContainer =
                            PageContainer.Instances.Any(instance => ReferenceEquals(instance, container));
                    }
                }
            }

            [Test]
            public async Task WillPushEnterの待機中にコンテナを破棄する_待機の完了を待たず全アセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("details");
                var eventLog = new List<string>();
                var willPushEnter = new TaskCompletionSource<bool>();
                var transition = container.Push("details", playAnimation: false,
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details")
                    {
                        WillPushEnterCompletion = willPushEnter.Task
                    }));

                await DestroyContainerAsync(container);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));

                willPushEnter.SetResult(true);
                var (exception, _) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(eventLog, Does.Not.Contain("details.DidPushEnter"));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task WillPushEnterの待機中にコンテナを破棄する_Cleanup後に次の優先度の入場準備を始めない()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var willPushEnter = new AwaitableCompletionSource();
                var eventLog = new List<string>();
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                settings.CallCleanupWhenDestroy = true;
                try
                {
                    var push = container.Push("home", playAnimation: false, onLoad: loaded =>
                    {
                        loaded.page.AddLifecycleEvent(onWillPushEnter: () => willPushEnter.Awaitable);
                        loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"), priority: 1);
                    }).AsTask();

                    await DestroyContainerAsync(container);
                    willPushEnter.SetResult();
                    await TransitionWaiter.WaitUntilAsync(() => push.IsCompleted, "the push to be canceled");

                    Assert.That(push.IsCanceled, Is.True);
                    Assert.That(eventLog, Is.EqualTo(new[] { "home.Initialize", "home.Cleanup" }));
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }
            }

            [Test]
            public async Task WillPushEnterの待機中にコンテナのコンポーネントだけを破棄する_入場ページを残さずキャンセルを返す()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("details");
                var containerTransform = container.transform;
                var eventLog = new List<string>();
                var willPushEnter = new TaskCompletionSource<bool>();
                var transition = container.Push("details", playAnimation: false,
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details")
                    {
                        WillPushEnterCompletion = willPushEnter.Task
                    }));
                await TransitionWaiter.WaitUntilAsync(() => eventLog.Contains("details.WillPushEnter"),
                    "WillPushEnter to start");
                Object.Destroy(container);
                await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");
                await TransitionWaiter.WaitUntilAsync(() => containerTransform.childCount == 0,
                    "all the pages to be destroyed");

                willPushEnter.SetResult(true);
                var (exception, _) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Null);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
            }
        }

        public sealed class Pop : PageContainerTest
        {
            [Test]
            public async Task Push中に退場ページを破棄する_直前の生存ページに戻る()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "root", "middle");
                RegisterPage("top");
                var middle = container.Pages["middle"];
                var willPushEnter = new AwaitableCompletionSource();
                var push = container.Push("top", playAnimation: false, pageId: "top",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(onWillPushEnter: () => willPushEnter.Awaitable));
                Object.Destroy(middle.gameObject);
                await TransitionWaiter.WaitUntilAsync(() => middle == null, "the middle page to be destroyed");
                willPushEnter.SetResult();
                await TransitionWaiter.WaitAsync(push);

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));

                Assert.That(container.Pages["root"].gameObject.activeInHierarchy, Is.True);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "root" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "root" }));
                Assert.That(_scene.AssetLoader.ReleaseCount("middle"), Is.EqualTo(1));
            }

            private static readonly int[] InvalidPopCounts = { 0, 2 };

            private static readonly string[] PopEvents =
            {
                "BeforePop", "top.WillPopExit", "home.WillPopEnter", "top.DidPopExit", "home.DidPopEnter", "AfterPop"
            };

            private static readonly int[] SingleAndMultiplePopCounts = { 1, 2 };

            [Test]
            public async Task アニメーション付きのPush直後にPopする_Popの進捗だけを順に通知する()
            {
                var container = CreateContainer();
                var prefab = RegisterPage("home");
                AddAnimation(prefab, prefab.AnimationContainer.PushEnterAnimations);
                AddAnimation(prefab, prefab.AnimationContainer.PopExitAnimations);
                var willPopExit = new TaskCompletionSource<bool>();
                var notifications = new List<(PageTransitionAnimationType? type, bool isTransitioning, float progress)>();
                float[] progressBeforePlayback = null;

                await TransitionWaiter.WaitAsync(PushThenPopAsync());

                var notificationCountOnCompletion = notifications.Count;
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                var popProgress = notifications.Where(notification => notification.type == PageTransitionAnimationType.PopExit)
                    .Select(notification => notification.progress)
                    .ToArray();
                Assert.That(progressBeforePlayback, Is.EqualTo(new[] { 0f }));
                Assert.That(popProgress, Has.Length.GreaterThan(2));
                Assert.That(popProgress.First(), Is.Zero);
                Assert.That(popProgress, Is.Ordered);
                Assert.That(popProgress.Last(), Is.EqualTo(1f));
                Assert.That(notifications, Has.Count.EqualTo(notificationCountOnCompletion));
                Assert.That(notifications.All(notification => notification.isTransitioning), Is.True);

                async Awaitable PushThenPopAsync()
                {
                    await container.Push("home", playAnimation: true, onLoad: loaded =>
                    {
                        var page = loaded.page;
                        page.AddLifecycleEvent(new RecordingPageLifecycleEvent(new List<string>(), "home")
                        {
                            WillPopExitCompletion = willPopExit.Task
                        });
                        page.TransitionAnimationProgressChanged += progress => notifications.Add(
                            (page.TransitionAnimationType, page.IsTransitioning, progress));
                    });
                    var notificationCountBeforePop = notifications.Count;
                    var pop = container.Pop(playAnimation: true);
                    await Awaitable.NextFrameAsync();
                    await Awaitable.NextFrameAsync();
                    progressBeforePlayback = notifications.Skip(notificationCountBeforePop)
                        .Select(notification => notification.progress)
                        .ToArray();
                    willPopExit.SetResult(true);
                    await pop;
                }
            }

            [Test]
            public async Task 履歴がありアニメーションなしで1枚戻る_最上位ページを破棄して直前のページを再表示する()
            {
                var container = CreateContainer();
                var homePrefab = RegisterPage("home");
                AddAnimation(homePrefab, homePrefab.AnimationContainer.PopEnterAnimations);
                var detailsPrefab = RegisterPage("details");
                AddAnimation(detailsPrefab, detailsPrefab.AnimationContainer.PopExitAnimations);
                await TransitionWaiter.WaitAsync(container.Push("home", playAnimation: false,
                    pageId: "home"));
                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false,
                    pageId: "details"));
                var home = container.Pages["home"];
                var homeRect = (RectTransform)home.transform;
                homeRect.anchoredPosition = Vector2.left * 100f;
                var exitPageObject = container.Pages["details"].gameObject;
                var exitAnimation = exitPageObject.GetComponent<RecordingTransitionAnimation>();

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => exitPageObject == null, "the popped page to be destroyed");

                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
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
                    pageId: "home"));
                await TransitionWaiter.WaitAsync(container.Push("middle", playAnimation: false,
                    pageId: "middle"));
                await TransitionWaiter.WaitAsync(container.Push("top", playAnimation: false,
                    pageId: "top"));
                var home = container.Pages["home"];
                var middleObject = container.Pages["middle"].gameObject;
                var topObject = container.Pages["top"].gameObject;
                var middleAnimation = middleObject.GetComponent<RecordingTransitionAnimation>();
                var topAnimation = topObject.GetComponent<RecordingTransitionAnimation>();
                var middleCanvasGroup = middleObject.GetComponent<CanvasGroup>();
                var topCanvasGroup = topObject.GetComponent<CanvasGroup>();
                var willPopExit = new TaskCompletionSource<bool>();
                var eventLog = new List<string>();
                container.Pages["middle"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "middle")
                {
                    WillPopExitCompletion = willPopExit.Task
                });
                (bool isInTransition, bool isMiddleActive, float middleAlpha, float topAlpha)? stateAtAnimationStart =
                    null;
                topAnimation.SetupPerformed += () => stateAtAnimationStart = (container.IsInTransition,
                    middleObject.activeInHierarchy, middleCanvasGroup.alpha, topCanvasGroup.alpha);

                var transition = container.Pop(playAnimation: true, popCount: 2).AsTask();
                try
                {
                    Assert.That(container.IsInTransition, Is.True);
                    Assert.That(eventLog, Is.EqualTo(new[] { "middle.WillPopExit" }));
                    Assert.That(middleObject.activeInHierarchy, Is.True);
                    Assert.That(middleCanvasGroup.alpha, Is.Zero);
                    Assert.That(topCanvasGroup.alpha, Is.EqualTo(1f));
                    Assert.That(topAnimation.SetupCalled, Is.False);
                }
                finally
                {
                    willPopExit.SetResult(true);
                }

                await TransitionWaiter.WaitAsync(transition);
                Assert.That(stateAtAnimationStart, Is.EqualTo((true, true, 0f, 1f)));
                Assert.That(container.IsInTransition, Is.False);
                await TransitionWaiter.WaitUntilAsync(() => middleObject == null && topObject == null,
                    "both popped pages to be destroyed");

                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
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

                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "destination" }));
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

                Assert.That(container.OrderedPageIds, Is.Empty);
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
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(container.OrderedPageIds, Is.Empty);
            }

            [TestCase("missing", "The page with id 'missing' is not found.")]
            [TestCase("top", "The page with id 'top' is already the top page.")]
            public async Task 無効な戻り先IDを指定する_遷移を始めずAwaitable経由で例外を返す(
                string destinationPageId, string expectedMessage)
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home", "top");
                var top = container.Pages["top"];

                LogAssert.Expect(LogType.Exception, new Regex("^ArgumentException: " + Regex.Escape(expectedMessage)));
                var transition = container.Pop(playAnimation: false, destinationPageId: destinationPageId);
                Assert.That(container.IsInTransition, Is.False);

                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.TypeOf<ArgumentException>());
                Assert.That(((ArgumentException)exception).ParamName, Is.EqualTo("destinationPageId"));
                Assert.That(exception.Message, Does.StartWith(expectedMessage));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "top" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home", "top" }));
                Assert.That(top.gameObject.activeInHierarchy, Is.True);

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, destinationPageId: "home"));
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
            }

            [Test]
            public async Task いずれかの段階で失敗する_残りの段階を実行して戻り先への遷移を確定し例外を返す(
                [ValueSource(nameof(PopEvents))] string failingEvent,
                [ValueSource(nameof(SingleAndMultiplePopCounts))] int popCount)
            {
                var container = CreateContainer();
                var exitPageIds = popCount == 1 ? new[] { "top" } : new[] { "middle", "top" };
                await PushPagesAsync(container, "home");
                await PushPagesAsync(container, exitPageIds);
                var home = container.Pages["home"];
                var exitPageObjects = exitPageIds.Select(pageId => container.Pages[pageId].gameObject).ToArray();
                var eventLog = new List<string>();
                foreach (var (pageId, page) in container.Pages)
                    page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, pageId) { FailingEvent = failingEvent });
                AddRecordingReceiver(container, eventLog, failingEvent);
                container.AddCallbackReceiver(onAfterPop: _ => eventLog.Add("NextReceiver.AfterPop"));

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container,
                    container.Pop(playAnimation: false, popCount: popCount));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                await TransitionWaiter.WaitUntilAsync(() => exitPageObjects.All(exitPageObject => exitPageObject == null),
                    "all the popped pages to be destroyed");
                var expectedEvents = new[]
                    {
                        "BeforePop", "home.WillPopEnter", "home.DidPopEnter", "AfterPop", "NextReceiver.AfterPop"
                    }
                    .Concat(exitPageIds.SelectMany(pageId =>
                        new[] { $"{pageId}.WillPopExit", $"{pageId}.DidPopExit", $"{pageId}.Cleanup" }));
                Assert.That(eventLog, Is.EquivalentTo(expectedEvents));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(exitPageIds));

                await PushPagesAsync(container, "next");
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "next" }));
            }

            [Test]
            public async Task 入退場アニメーションが失敗する_戻り先に最終状態を適用して両方の例外を返す(
                [ValueSource(typeof(FailingTransitionAnimation), nameof(FailingTransitionAnimation.FailurePoints))]
                TransitionAnimationFailurePoint failurePoint)
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home", "details");
                var home = container.Pages["home"];
                AddFailingAnimation(home, home.AnimationContainer.PopEnterAnimations, failurePoint);
                var details = container.Pages["details"];
                AddFailingAnimation(details, details.AnimationContainer.PopExitAnimations, failurePoint);

                LogAssert.Expect(LogType.Exception, new Regex($"{failurePoint} failed."));
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.Pop(playAnimation: true));

                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EqualTo(new[] { $"{failurePoint} failed.", $"{failurePoint} failed." }));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(((RectTransform)home.transform).localScale, Is.EqualTo(Vector3.one));
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(home.IsTransitioning, Is.False);
                await TransitionWaiter.WaitUntilAsync(() => details == null, "the popped page to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
            }

            [Test]
            public async Task 複数枚戻り1枚目のCleanupが失敗する_例外をログに出して残りのページも後始末する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home", "middle", "top");
                var middleObject = container.Pages["middle"].gameObject;
                var topObject = container.Pages["top"].gameObject;
                var eventLog = new List<string>();
                container.Pages["top"].AddLifecycleEvent(
                    new RecordingPageLifecycleEvent(eventLog, "top") { FailingEvent = "top.Cleanup" });
                container.Pages["middle"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "middle"));

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: top.Cleanup failed.");
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, popCount: 2));
                await TransitionWaiter.WaitUntilAsync(() => middleObject == null && topObject == null,
                    "both popped pages to be destroyed");

                Assert.That(eventLog, Does.Contain("middle.Cleanup"));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "middle", "top" }));
            }

            [Test]
            public async Task コンテナの生存中にCleanupがキャンセルされる_例外をログに出す()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var page = container.Pages["home"];
                var pageObject = page.gameObject;
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                page.AddLifecycleEvent(
                    new RecordingPageLifecycleEvent(eventLog, "home") { CleanupCompletion = cleanup.Task });
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                Assert.That(eventLog, Does.Contain("home.Cleanup"));

                LogAssert.Expect(LogType.Exception,
                    new Regex($"^({nameof(OperationCanceledException)}|{nameof(TaskCanceledException)}):"));
                cleanup.SetCanceled();
                await TransitionWaiter.WaitUntilAsync(() => pageObject == null, "the popped page to be destroyed");
            }

            [Test]
            public async Task コンテナ破棄時のCleanupからPopする_退場処理を始めずキャンセルする()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingPageCallbackReceiver>();
                container.AddCallbackReceiver(receiver);
                Task pop = null;
                var eventLog = new List<string>();
                var page = container.Pages["home"];
                page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"));
                page.AddLifecycleEvent(onCleanup: () =>
                {
                    pop = container.Pop(playAnimation: false).AsTask();
                    return AwaitableUtility.Completed();
                });
                var settings = UnityScreenNavigatorSettings.Instance;
                var previousCallCleanup = settings.CallCleanupWhenDestroy;
                settings.CallCleanupWhenDestroy = true;
                try
                {
                    Object.Destroy(container);
                    await TransitionWaiter.WaitUntilAsync(() => container == null && pop?.IsCompleted == true,
                        "the container to be destroyed and the pop to finish");

                    Assert.That(pop.IsCanceled, Is.True);
                    Assert.That(receiver.Calls, Is.Empty);
                    Assert.That(eventLog, Is.EqualTo(new[] { "home.Cleanup" }));
                }
                finally
                {
                    settings.CallCleanupWhenDestroy = previousCallCleanup;
                }
            }

            [Test]
            public async Task WillPopExitの待機中にコンテナを破棄する_全アセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home", "details");
                var eventLog = new List<string>();
                var willPopExit = new TaskCompletionSource<bool>();
                container.Pages["details"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details")
                {
                    WillPopExitCompletion = willPopExit.Task
                });
                var transition = container.Pop(playAnimation: false);
                await DestroyContainerAsync(container);

                willPopExit.SetResult(true);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(isInTransition, Is.False);
                Assert.That(eventLog, Does.Not.Contain("details.DidPopExit"));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 退場アニメーションの再生中にコンテナを破棄する_アニメーションの例外を含むキャンセルを返す()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                AddFailingAnimation(home, home.AnimationContainer.PopExitAnimations,
                    TransitionAnimationFailurePoint.SetTime);
                var transition = container.Pop(playAnimation: true);

                await DestroyContainerDuringAnimationAsync(container, home);
                var (exception, isInTransition) = await WaitForExceptionAsync(container, transition);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(exception.InnerException, Is.Not.Null.And.Not.TypeOf<AggregateException>());
                Assert.That(isInTransition, Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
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

                var transition = container.Push("home", playAnimation: false,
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

                var transition = container.Push("details", playAnimation: false,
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

                var transition = container.Push<TestPage>("home", playAnimation: false, onLoad: loaded =>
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
                Assert.That(container.Pages[container.OrderedPageIds[0]].gameObject.activeInHierarchy, Is.True);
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

                var transition = container.Push("home", playAnimation: false,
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
        }

        public sealed class CallbackReceiver : PageContainerTest
        {
            [Test]
            public async Task 非アクティブなページの初期化が失敗する_ページ指定のレシーバーを解除する()
            {
                var container = CreateContainer();
                RegisterPage("home").gameObject.SetActive(false);
                GameObject pageObject = null;

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(() =>
                    container.Push("home", playAnimation: false, onLoad: loaded =>
                    {
                        pageObject = loaded.page.gameObject;
                        container.AddCallbackReceiver(loaded.page);
                        loaded.page.AddLifecycleEvent(initialize: () => throw new InvalidOperationException());
                    }));
                await TransitionWaiter.WaitUntilAsync(() => pageObject == null, "the failed page to be destroyed");

                var receiversField = typeof(PageContainer)
                    .GetField("_callbackReceivers", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new MissingFieldException(typeof(PageContainer).FullName, "_callbackReceivers");
                var receivers = (List<IPageContainerCallbackReceiver>)receiversField.GetValue(container);
                Assert.That(receivers, Is.Empty);
            }

            [Test]
            public async Task 初期化の待機中に非アクティブなページが破棄され初期化が失敗する_ページ指定のレシーバーを解除する()
            {
                var container = CreateContainer();
                RegisterPage("home").gameObject.SetActive(false);
                var initialize = new AwaitableCompletionSource();
                var initializeStarted = false;
                GameObject pageObject = null;
                var transition = container.Push("home", playAnimation: false, onLoad: loaded =>
                {
                    pageObject = loaded.page.gameObject;
                    container.AddCallbackReceiver(loaded.page);
                    loaded.page.AddLifecycleEvent(initialize: () =>
                    {
                        initializeStarted = true;
                        return initialize.Awaitable;
                    });
                }).AsTask();

                await TransitionWaiter.WaitUntilAsync(() => initializeStarted, "initialization to start");
                var receiversField = typeof(PageContainer)
                    .GetField("_callbackReceivers", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new MissingFieldException(typeof(PageContainer).FullName, "_callbackReceivers");
                var receivers = (List<IPageContainerCallbackReceiver>)receiversField.GetValue(container);
                Assert.That(receivers, Has.Count.EqualTo(1));
                Object.Destroy(pageObject);
                await TransitionWaiter.WaitUntilAsync(() => pageObject == null, "the inactive page to be destroyed");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Initialize failed.");
                var initializeException = new InvalidOperationException("Initialize failed.");
                initialize.SetException(initializeException);
                await TransitionWaiter.WaitUntilAsync(() => transition.IsCompleted, "the push to fail");

                Assert.That(transition.Exception?.GetBaseException(), Is.SameAs(initializeException));
                Assert.That(receivers, Is.Empty);
            }

            [Test]
            public async Task ページ指定で登録したレシーバーの対象ページを破棄する_レシーバーが外れる()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                var homeObject = home.gameObject;
                var callbackReceiversField = typeof(PageContainer)
                    .GetField("_callbackReceivers", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new MissingFieldException(typeof(PageContainer).FullName, "_callbackReceivers");
                var callbackReceivers = (List<IPageContainerCallbackReceiver>)callbackReceiversField.GetValue(container);
                container.AddCallbackReceiver(home);
                Assert.That(callbackReceivers, Has.Count.EqualTo(1));

                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
                await TransitionWaiter.WaitUntilAsync(() => homeObject == null, "the page to be destroyed");

                Assert.That(callbackReceivers, Is.Empty);
            }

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
                    pageId: "home",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"))));
                var home = container.Pages["home"];

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "home.Initialize", "BeforePush", "home.WillPushEnter", "home.WillPushEnterCompleted",
                    "home.DidPushEnter", "AfterPush"
                }));
                eventLog.Clear();

                await TransitionWaiter.WaitAsync(container.Push("details", playAnimation: false,
                    pageId: "details",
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
            private static readonly bool[] LoadResults = { true, false };

            [Test]
            public async Task ロードを要求する_要求とロード完了を区別して取得できる()
            {
                var container = CreateContainer();
                RegisterPage("home");
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);

                _scene.AssetLoader.CompletesImmediately = false;
                var preload = container.Preload("home").AsTask();

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.False);
                Assert.That(preload.IsCompleted, Is.False);

                _scene.AssetLoader.CompleteLoad("home");
                await TransitionWaiter.WaitAsync(preload);

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                container.ReleasePreloaded("home");
            }

            [Test]
            public async Task ロードに失敗する_例外を返し同じキーを再び先読みできる()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var loadException = new TimeoutException("Load failed.");

                LogAssert.Expect(LogType.Exception, "TimeoutException: Load failed.");
                _scene.AssetLoader.CompletesImmediately = false;
                var preload = container.Preload("home");
                _scene.AssetLoader.FailLoad("home", loadException);
                var (exception, _) = await WaitForExceptionAsync(container, preload);

                Assert.That(exception, Is.SameAs(loadException));
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);

                _scene.AssetLoader.CompletesImmediately = true;
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                Assert.That(container.IsPreloaded("home"), Is.True);
            }

            [Test]
            public async Task 解放した先読みのロードが同じキーの再要求後に終わる_再要求した先読みを保持する(
                [ValueSource(nameof(LoadResults))] bool loadSucceeds)
            {
                var container = CreateContainer();
                RegisterPage("home");
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var releasedPreload = container.Preload("home");
                container.ReleasePreloaded("home");
                var latestPreload = container.Preload("home").AsTask();

                if (loadSucceeds)
                    _scene.AssetLoader.CompleteLoad("home");
                else
                    _scene.AssetLoader.FailLoad("home", new TimeoutException());
                var (exception, _) = await WaitForExceptionAsync(container, releasedPreload);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.False);
                Assert.That(latestPreload.IsCompleted, Is.False);
                // The failed load returns no handle, so there is nothing to release.
                var expectedReleaseCount = Convert.ToInt32(loadSucceeds);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(expectedReleaseCount));

                _scene.AssetLoader.CompleteLoad("home");
                await TransitionWaiter.WaitAsync(latestPreload);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(expectedReleaseCount));
            }

            [Test]
            public async Task ロード中にコンテナを破棄する_ロードをキャンセルして先読みを終了する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                _scene.AssetLoader.CompletesImmediately = false;
                var preload = container.Preload("home");

                await DestroyContainerAsync(container);
                var (exception, _) = await WaitForExceptionAsync(container, preload);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(_scene.AssetLoader.PendingLoadCount("home"), Is.Zero);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task キャンセルに応じないロード中にコンテナを破棄する_完了を待たず終了し遅れて届いたアセットを解放する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                var preload = container.Preload("home");

                await DestroyContainerAsync(container);
                var (exception, _) = await WaitForExceptionAsync(container, preload);
                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());

                _scene.AssetLoader.CompleteLoad("home");
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            // Unity does not call OnDestroy of a container that has never been active, so the load is not canceled there.
            [Test]
            public async Task 一度もアクティブになっていないコンテナをロード中に破棄する_届いたアセットを解放してキャンセルを返す()
            {
                var containerObject = new GameObject("PageContainer", typeof(RectTransform));
                containerObject.SetActive(false);
                var container = containerObject.AddComponent<PageContainer>();
                container.AssetLoader = _scene.AssetLoader;
                RegisterPage("home");
                _scene.AssetLoader.CompletesImmediately = false;
                var preload = container.Preload("home").AsTask();

                await DestroyContainerAsync(container);
                _scene.AssetLoader.CompleteLoad("home");
                await TransitionWaiter.WaitUntilAsync(() => preload.IsCompleted, "the preload to be canceled");

                Assert.That(preload.IsCanceled, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task コンテナが破棄済み_ロードを始めずキャンセルを返す()
            {
                var container = CreateContainer();
                RegisterPage("home");
                await DestroyContainerAsync(container);

                var (exception, _) = await WaitForExceptionAsync(container, container.Preload("home"));

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.Zero);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task ロードがすぐに完了する_ロード済みとして取得できる()
            {
                var container = CreateContainer();
                RegisterPage("home");

                await TransitionWaiter.WaitAsync(container.Preload("home"));

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                container.ReleasePreloaded("home");
            }

            [Test]
            public async Task ロード済みのキーを再度要求する_既存のリソースを保持して失敗を返す()
            {
                var container = CreateContainer();
                RegisterPage("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(
                    () => container.Preload("home"));

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(_scene.AssetLoader.LoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);
                container.ReleasePreloaded("home");
            }
        }

        public sealed class ReleasePreloaded : PageContainerTest
        {
            [Test]
            public async Task ロード済みのキーを指定する_リソースを解放して同じキーを再び先読みできる()
            {
                var container = CreateContainer();
                RegisterPage("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));

                container.ReleasePreloaded("home");

                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));

                await TransitionWaiter.WaitAsync(container.Preload("home"));
                Assert.That(container.IsPreloaded("home"), Is.True);
            }

            [Test]
            public async Task 解放済みのキーを指定する_二重に解放せず例外を投げる()
            {
                var container = CreateContainer();
                RegisterPage("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                container.ReleasePreloaded("home");

                Assert.That(() => container.ReleasePreloaded("home"), Throws.InvalidOperationException);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task ロード中のキーを指定する_ロードをキャンセルして先読みを終了する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                _scene.AssetLoader.CompletesImmediately = false;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var preload = container.Preload("home");

                container.ReleasePreloaded("home");
                var (exception, _) = await WaitForExceptionAsync(container, preload);

                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(_scene.AssetLoader.PendingLoadCount("home"), Is.Zero);
            }

            [Test]
            public async Task キャンセル通知中にロードが成功する_先読みをキャンセルしてアセットを一度だけ解放する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.CompletesDuringCancellation = true;
                var preload = container.Preload("home");
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));

                container.ReleasePreloaded("home");

                var (exception, _) = await WaitForExceptionAsync(container, preload);
                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task キャンセルに応じないロード中のキーを指定する_完了を待たず終了し遅れて届いたアセットを解放する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                _scene.AssetLoader.CompletesImmediately = false;
                _scene.AssetLoader.IgnoresCancellation = true;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var preload = container.Preload("home");

                container.ReleasePreloaded("home");
                var (exception, _) = await WaitForExceptionAsync(container, preload);
                Assert.That(exception, Is.InstanceOf<OperationCanceledException>());

                _scene.AssetLoader.CompleteLoad("home");
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task キャンセルを受けた呼び出し元がすぐに同じキーを先読みする_新しい先読みを保持する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                _scene.AssetLoader.CompletesImmediately = false;
                LogAssert.Expect(LogType.Exception, new Regex(nameof(OperationCanceledException)));
                var preload = PreloadAgainAfterCancellationAsync();

                _scene.AssetLoader.CompletesImmediately = true;
                container.ReleasePreloaded("home");
                await TransitionWaiter.WaitAsync(preload);

                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);

                async Awaitable PreloadAgainAfterCancellationAsync()
                {
                    try
                    {
                        await container.Preload("home");
                    }
                    catch (OperationCanceledException)
                    {
                        await container.Preload("home");
                    }
                }
            }

            [Test]
            public async Task 先読み後にAssetLoaderを差し替えた_先読みに使ったAssetLoaderで解放する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                container.AssetLoader = new FakeAssetLoader();

                container.ReleasePreloaded("home");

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
            public async Task 破棄時のCleanupが有効_履歴の順に全ページを後始末してアセットを解放する()
            {
                var container = CreateContainer();
                // Remove the first loaded page so that the order of loading does not simply match the order of the history.
                RegisterPage("loading");
                await TransitionWaiter.WaitAsync(container.Push("loading", playAnimation: false, stack: false));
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

                Assert.That(eventLog, Is.EqualTo(new[] { "home.Cleanup", "details.Cleanup" }));
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EqualTo(new[] { "loading", "home", "details" }));
            }

            [Test]
            public async Task 複数枚戻った後のCleanupを待っている_残りのページも後始末して全アセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home", "middle", "top");
                var middleObject = container.Pages["middle"].gameObject;
                var topObject = container.Pages["top"].gameObject;
                var eventLog = new List<string>();
                var topCleanup = new TaskCompletionSource<bool>();
                container.Pages["top"].AddLifecycleEvent(
                    new RecordingPageLifecycleEvent(eventLog, "top") { CleanupCompletion = topCleanup.Task });
                container.Pages["middle"].AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "middle"));
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false, popCount: 2));
                eventLog.Clear();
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

                topCleanup.SetResult(true);
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                // Cleanup of the top page has already started before the container is destroyed.
                Assert.That(eventLog, Is.EqualTo(new[] { "middle.Cleanup" }));
                Assert.That(middleObject == null && topObject == null, Is.True);
                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "middle", "top" }));
            }

            [Test]
            public async Task Cleanupがコンテナの破棄によりキャンセルされる_例外をログに出さずアセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                container.Pages["home"].AddLifecycleEvent(
                    new RecordingPageLifecycleEvent(eventLog, "home") { CleanupCompletion = cleanup.Task });
                await TransitionWaiter.WaitAsync(container.Pop(playAnimation: false));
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
                await PushPagesAsync(container, "home");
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
                await PushPagesAsync(container, "home", "details");

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Release failed.");
                await DestroyContainerAsync(container);

                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task 先読み後にAssetLoaderを差し替えた_先読みに使ったAssetLoaderで解放する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                container.AssetLoader = new FakeAssetLoader();

                await DestroyContainerAsync(container);

                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task 先読みしたアセットの解放に失敗する_例外をログに出して残りの後始末も完了する()
            {
                var container = CreateContainer();
                container.AssetLoader = new AssetLoaderFailingInFirstRelease(_scene.AssetLoader);
                RegisterPage("home");
                RegisterPage("details");
                await TransitionWaiter.WaitAsync(container.Preload("home"));
                await TransitionWaiter.WaitAsync(container.Preload("details"));

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Release failed.");
                await DestroyContainerAsync(container);

                Assert.That(_scene.AssetLoader.ReleasedKeys, Is.EquivalentTo(new[] { "home", "details" }));
                Assert.That(PageContainer.Instances.Any(instance => ReferenceEquals(instance, container)), Is.False);
            }

            [Test]
            public async Task ページのCleanupで先読みを解放する_破棄時に二重に解放しない()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                RegisterPage("details");
                await TransitionWaiter.WaitAsync(container.Preload("details"));
                container.Pages["home"].AddLifecycleEvent(onCleanup: () =>
                {
                    container.ReleasePreloaded("details");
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

                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }
        }

        public sealed class Find : PageContainerTest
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

                Assert.That(PageContainer.Find(containerName), Is.SameAs(originalContainer));
            }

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
                Assert.That(PageContainer.Instances.Any(instance => ReferenceEquals(instance, container)), Is.False);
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

            [Test]
            public void 同じコンテナ内でキャッシュを使わずに再検索する_所属するコンテナを返す()
            {
                var container = CreateContainer();
                var rectTransform = (RectTransform)new GameObject("Child", typeof(RectTransform)).transform;
                rectTransform.SetParent(container.transform, false);
                Assert.That(PageContainer.Of(rectTransform, useCache: true), Is.SameAs(container));

                Assert.That(PageContainer.Of(rectTransform, useCache: false), Is.SameAs(container));
                Assert.That(PageContainer.Of(rectTransform, useCache: true), Is.SameAs(container));
            }

            [Test]
            public void 別のコンテナへ移動してキャッシュを使わずに再検索する_新しいコンテナを返す()
            {
                var originalContainer = CreateContainer();
                var newContainer = CreateContainer();
                var rectTransform = (RectTransform)new GameObject("Child", typeof(RectTransform)).transform;
                rectTransform.SetParent(originalContainer.transform, false);
                Assert.That(PageContainer.Of(rectTransform, useCache: true), Is.SameAs(originalContainer));

                rectTransform.SetParent(newContainer.transform, false);

                Assert.That(PageContainer.Of(rectTransform, useCache: false), Is.SameAs(newContainer));
                Assert.That(PageContainer.Of(rectTransform, useCache: true), Is.SameAs(newContainer));
            }

            [Test]
            public void コンテナの外へ移動してキャッシュを使わずに再検索する_古いキャッシュを削除する()
            {
                var container = CreateContainer();
                var rectTransform = (RectTransform)new GameObject("Child", typeof(RectTransform)).transform;
                rectTransform.SetParent(container.transform, false);
                Assert.That(PageContainer.Of(rectTransform, useCache: true), Is.SameAs(container));

                rectTransform.SetParent(_scene.Canvas.transform, false);

                Assert.That(PageContainer.Of(rectTransform, useCache: false), Is.Null);
                Assert.That(PageContainer.Of(rectTransform, useCache: true), Is.Null);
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
                    pageId: resourceKey));
            }
        }

        // Returns whether the container is in transition at the moment when the caller receives the exception.
        private static async Task<(Exception exception, bool isInTransition)> WaitForExceptionAsync(
            PageContainer container, Awaitable transition)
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

        private static async Task DestroyContainerAsync(PageContainer container)
        {
            Object.Destroy(container.gameObject);
            await TransitionWaiter.WaitUntilAsync(() => container == null, "the container to be destroyed");
        }

        // The page must play FailingTransitionAnimation, which changes the scale on every playback update.
        // Destroy immediately so that the next update accesses the destroyed page.
        private static async Task DestroyContainerDuringAnimationAsync(PageContainer container, RuntimePage page)
        {
            await TransitionWaiter.WaitUntilAsync(() => page.transform.localScale != Vector3.one,
                "the animation to start changing the page");
            Object.DestroyImmediate(container.gameObject);
        }

        private RecordingPageCallbackReceiver AddRecordingReceiver(PageContainer container, List<string> eventLog,
            string failingEvent)
        {
            var receiver = _scene.Canvas.gameObject.AddComponent<RecordingPageCallbackReceiver>();
            receiver.EventLog = eventLog;
            receiver.FailingEvent = failingEvent;
            container.AddCallbackReceiver(receiver);
            return receiver;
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
