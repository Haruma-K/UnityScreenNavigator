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

        public sealed class PushAsync : PageContainerTest
        {
            [TestCase(1, 1, 2)]
            public async Task 画面以外の子がある_既存の子の順序を保って描画順に追加する(
                int nonScreenIndex, int renderingOrder, int expectedSiblingIndex)
            {
                var container = CreateContainer();
                RegisterPage("back").RenderingOrder = 0;
                RegisterPage("front").RenderingOrder = 5;
                RegisterPage("new-page").RenderingOrder = renderingOrder;
                await TransitionWaiter.WaitAsync(container.PushAsync("back", playAnimation: false, pageId: "back"));
                await TransitionWaiter.WaitAsync(container.PushAsync("front", playAnimation: false, pageId: "front"));
                var nonScreen = new GameObject("Non-screen child", typeof(RectTransform)).transform;
                nonScreen.SetParent(container.transform, false);
                nonScreen.SetSiblingIndex(nonScreenIndex);

                await TransitionWaiter.WaitAsync(container.PushAsync("new-page", playAnimation: false, pageId: "new-page"));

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

                var transition = container.PushAsync("home", playAnimation: false, pageId: "initial", onLoad: loadedPage =>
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
            public async Task ページのAwakeでコンテナを同期破棄する_onLoadを呼ばずにキャンセルする()
            {
                var container = CreateContainer();
                var prefab = _scene.CreatePrefab("home").AddComponent<DestroyContainerOnAwakePage>();
                prefab.gameObject.SetActive(true);
                prefab.ContainerToDestroy = container;
                var onLoadCallCount = 0;

                var push = container.PushAsync<DestroyContainerOnAwakePage>("home", playAnimation: false,
                    onLoad: _ => onLoadCallCount++).AsTask();
                await TransitionWaiter.WaitUntilAsync(() => push.IsCompleted, "the push to be canceled");

                Assert.That(push.IsCanceled, Is.True);
                Assert.That(onLoadCallCount, Is.Zero);
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
            }

            [Test]
            public async Task アニメーションの開始前に失敗する_新しいページを破棄して遷移前の状態に戻す()
            {
                const string failingEvent = "details.WillPushEnter";
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                var homeCanvasGroup = home.GetComponent<CanvasGroup>();
                homeCanvasGroup.alpha = 0.5f;
                var eventLog = new List<string>();
                home.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"));
                RegisterPage("details");
                GameObject detailsObject = null;

                LogAssert.Expect(LogType.Exception, $"InvalidOperationException: {failingEvent} failed.");
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.PushAsync("details",
                    playAnimation: true, pageId: "details", onLoad: loaded =>
                    {
                        detailsObject = loaded.page.gameObject;
                        loaded.page.AddLifecycleEvent(
                            new RecordingPageLifecycleEvent(eventLog, "details") { FailingEvent = failingEvent });
                    }));

                Assert.That(exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(exception.Message, Is.EqualTo($"{failingEvent} failed."));
                Assert.That(isInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(homeCanvasGroup.alpha, Is.EqualTo(0.5f));
                Assert.That(home.IsTransitioning, Is.False);
                Assert.That(home.TransitionAnimationType, Is.Null);
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                await TransitionWaiter.WaitUntilAsync(() => detailsObject == null, "the new page to be destroyed");
                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);

                await TransitionWaiter.WaitAsync(container.PushAsync("details", playAnimation: false,
                    pageId: "details"));
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home", "details" }));
            }

            [Test]
            public async Task 入場準備に失敗する_表示中のページの進捗を復元して通知する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                RegisterPage("details");
                var detailsListener = new RecordingPageLifecycleEvent(new List<string>(), "details")
                {
                    FailingEvent = "details.WillPushEnter"
                };
                float? lastNotifiedProgress = null;
                home.TransitionAnimationProgressChanged += progress => lastNotifiedProgress = progress;

                await TransitionWaiter.WaitForFailureAsync<InvalidOperationException>(() =>
                    container.PushAsync("details", playAnimation: true,
                        onLoad: loaded => loaded.page.AddLifecycleEvent(detailsListener)));

                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
                Assert.That(lastNotifiedProgress, Is.EqualTo(home.TransitionAnimationProgress));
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
                var push = container.PushAsync("home", playAnimation: false, onLoad: loaded =>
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

            [TestCase(false)]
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
                    var transition = container.PushAsync("home", playAnimation: false);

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
            public async Task 入退場アニメーションが失敗する_両方のページに最終状態を適用して両方の例外を返す()
            {
                const string failureMessage = "SetTime failed.";
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var home = container.Pages["home"];
                AddFailingAnimation(home, home.AnimationContainer.PushExitAnimations);
                RegisterPage("details");

                LogAssert.Expect(LogType.Exception, new Regex(failureMessage));
                var (exception, isInTransition) = await WaitForExceptionAsync(container, container.PushAsync("details",
                    playAnimation: true, pageId: "details", onLoad: loaded => AddFailingAnimation(
                        loaded.page, loaded.page.AnimationContainer.PushEnterAnimations)));

                Assert.That(exception, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception).InnerExceptions.Select(inner => inner.Message),
                    Is.EqualTo(new[] { failureMessage, failureMessage }));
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

                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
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
                    var push = container.PushAsync("home", playAnimation: false, onLoad: loaded =>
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
        }

        public sealed class PopAsync : PageContainerTest
        {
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
                Assert.That(popProgress, Has.Length.GreaterThanOrEqualTo(2));
                Assert.That(popProgress.First(), Is.Zero);
                Assert.That(popProgress, Is.Ordered);
                Assert.That(popProgress.Last(), Is.EqualTo(1f));
                Assert.That(notifications, Has.Count.EqualTo(notificationCountOnCompletion));
                Assert.That(notifications.All(notification => notification.isTransitioning), Is.True);

                async Awaitable PushThenPopAsync()
                {
                    await container.PushAsync("home", playAnimation: true, onLoad: loaded =>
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
                    var pop = container.PopAsync(playAnimation: true);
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
                await TransitionWaiter.WaitAsync(container.PushAsync("home", playAnimation: false,
                    pageId: "home"));
                await TransitionWaiter.WaitAsync(container.PushAsync("details", playAnimation: false,
                    pageId: "details"));
                var home = container.Pages["home"];
                var homeRect = (RectTransform)home.transform;
                homeRect.anchoredPosition = Vector2.left * 100f;
                var exitPageObject = container.Pages["details"].gameObject;
                var exitAnimation = exitPageObject.GetComponent<RecordingTransitionAnimation>();

                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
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
                await TransitionWaiter.WaitAsync(container.PushAsync("home", playAnimation: false,
                    pageId: "home"));
                await TransitionWaiter.WaitAsync(container.PushAsync("middle", playAnimation: false,
                    pageId: "middle"));
                await TransitionWaiter.WaitAsync(container.PushAsync("top", playAnimation: false,
                    pageId: "top"));
                var home = container.Pages["home"];
                var middlePage = container.Pages["middle"];
                var topPage = container.Pages["top"];
                var middleObject = middlePage.gameObject;
                var topObject = topPage.gameObject;
                var middleAnimation = middleObject.GetComponent<RecordingTransitionAnimation>();
                var topAnimation = topObject.GetComponent<RecordingTransitionAnimation>();
                var middleCanvasGroup = middleObject.GetComponent<CanvasGroup>();
                var topCanvasGroup = topObject.GetComponent<CanvasGroup>();
                var willPopExit = new TaskCompletionSource<bool>();
                var eventLog = new List<string>();
                middlePage.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "middle")
                {
                    WillPopExitCompletion = willPopExit.Task
                });
                float? middleProgressAtDidPopExit = null;
                middlePage.AddLifecycleEvent(onDidPopExit: () =>
                    middleProgressAtDidPopExit = middlePage.TransitionAnimationProgress);
                var topPopExitProgress = new List<float>();
                topPage.TransitionAnimationProgressChanged += progress =>
                {
                    if (topPage.TransitionAnimationType == PageTransitionAnimationType.PopExit)
                        topPopExitProgress.Add(progress);
                };
                (bool isInTransition, bool isMiddleActive, float middleAlpha, float topAlpha)? stateAtAnimationStart =
                    null;
                topAnimation.SetupPerformed += () => stateAtAnimationStart = (container.IsInTransition,
                    middleObject.activeInHierarchy, middleCanvasGroup.alpha, topCanvasGroup.alpha);

                var transition = container.PopAsync(playAnimation: true, popCount: 2).AsTask();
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
                Assert.That(middleProgressAtDidPopExit, Is.EqualTo(1f));
                Assert.That(topPopExitProgress.Count(progress => progress == 0f), Is.EqualTo(1));
                Assert.That(topPopExitProgress.Count(progress => progress == 1f), Is.EqualTo(1));
                Assert.That(topPopExitProgress.Count(progress => progress > 0f && progress < 1f),
                    Is.EqualTo(topAnimation.IntermediateTimeSampleCount));
                Assert.That(_scene.AssetLoader.ReleaseCount("top"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("middle"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.Zero);
                Assert.That(topAnimation.LastTime, Is.EqualTo(topAnimation.Duration));
                var enterAnimation = home.GetComponent<RecordingTransitionAnimation>();
                Assert.That(enterAnimation.LastTime, Is.EqualTo(enterAnimation.Duration));
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
            }

            [Test]
            public async Task 履歴が1枚で2枚戻ろうとする_履歴を変えず次の遷移を受け付ける()
            {
                const int popCount = 2;
                var container = CreateContainer();
                await PushPagesAsync(container, "home");

                await TransitionWaiter.WaitForFailureAsync<ArgumentOutOfRangeException>(
                    () => container.PopAsync(playAnimation: false, popCount: popCount));

                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.OrderedPageIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));

                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
                Assert.That(container.OrderedPageIds, Is.Empty);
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
                    pop = container.PopAsync(playAnimation: false).AsTask();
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
        }

        public sealed class CallbackReceiver : PageContainerTest
        {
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

                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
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
                await TransitionWaiter.WaitAsync(container.PushAsync("home", playAnimation: false,
                    pageId: "home",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"))));
                var home = container.Pages["home"];

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "home.Initialize", "BeforePush", "home.WillPushEnter", "home.WillPushEnterCompleted",
                    "home.DidPushEnter", "AfterPush"
                }));
                eventLog.Clear();

                await TransitionWaiter.WaitAsync(container.PushAsync("details", playAnimation: false,
                    pageId: "details",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details"))));
                Assert.That(receiver.PageIdsAtCallback, Is.EquivalentTo(new[] { "home" }));
                Assert.That(receiver.OrderedPageIdsAtCallback, Is.EqualTo(new[] { "home" }));
                Assert.That(receiver.IsInTransitionAtCallback, Is.True);
                var details = container.Pages["details"];
                var detailsObject = details.gameObject;

                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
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
        }

        public sealed class PreloadAsync : PageContainerTest
        {
            [Test]
            public async Task ロードに失敗する_例外を返し同じキーを再び先読みできる()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var loadException = new TimeoutException("Load failed.");

                LogAssert.Expect(LogType.Exception, "TimeoutException: Load failed.");
                _scene.AssetLoader.CompletesImmediately = false;
                var preload = container.PreloadAsync("home");
                _scene.AssetLoader.FailLoad("home", loadException);
                var (exception, _) = await WaitForExceptionAsync(container, preload);

                Assert.That(exception, Is.SameAs(loadException));
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);

                _scene.AssetLoader.CompletesImmediately = true;
                await TransitionWaiter.WaitAsync(container.PreloadAsync("home"));
                Assert.That(container.IsPreloaded("home"), Is.True);
            }
        }

        public sealed class OnDestroy : PageContainerTest
        {
            [Test]
            public async Task Cleanupがコンテナの破棄によりキャンセルされる_例外をログに出さずアセットを一度だけ解放する()
            {
                var container = CreateContainer();
                await PushPagesAsync(container, "home");
                var eventLog = new List<string>();
                var cleanup = new TaskCompletionSource<bool>();
                container.Pages["home"].AddLifecycleEvent(
                    new RecordingPageLifecycleEvent(eventLog, "home") { CleanupCompletion = cleanup.Task });
                await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: false));
                Assert.That(eventLog, Does.Contain("home.Cleanup"));

                await DestroyContainerAsync(container);
                cleanup.SetCanceled();
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                Assert.That(_scene.AssetLoader.ReleaseCount("home"), Is.EqualTo(1));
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
                LogAssert.NoUnexpectedReceived();
            }
        }

        private PageContainer CreateContainer(string containerName = null)
        {
            var nameField = typeof(PageContainer).GetField("_name", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(typeof(PageContainer).FullName, "_name");
            return _scene.CreateContainer<PageContainer>(container =>
            {
                nameField.SetValue(container, containerName ?? Guid.NewGuid().ToString());
                container.AssetLoader = _scene.AssetLoader;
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
                await TransitionWaiter.WaitAsync(container.PushAsync(resourceKey, playAnimation: false,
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

        private static void AddFailingAnimation(RuntimePage page,
            List<PageTransitionAnimationContainer.TransitionAnimation> animations)
        {
            animations.Add(new PageTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.MonoBehaviour,
                AnimationBehaviour = page.gameObject.AddComponent<FailingTransitionAnimation>()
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

    internal sealed class DestroyContainerOnAwakePage : RuntimePage
    {
        public PageContainer ContainerToDestroy;

        private void Awake()
        {
            if (ContainerToDestroy != null)
                Object.DestroyImmediate(ContainerToDestroy.gameObject);
        }
    }
}
