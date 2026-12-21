using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityScreenNavigator.Runtime.Core.Page;
using UnityScreenNavigator.Runtime.Core.Shared;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;
using Object = UnityEngine.Object;
using RuntimePage = UnityScreenNavigator.Runtime.Core.Page.Page;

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

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return _scene.Destroy();
        }

        public sealed class Push : PageContainerTest
        {
            [UnityTest]
            public IEnumerator 空のコンテナにIDを指定してアニメーションなしで同期ロードする_指定IDのページを初期化して表示する()
            {
                var container = CreateContainer();
                var prefab = RegisterPage("home");
                AddAnimation(prefab, prefab.AnimationContainer.PushEnterAnimations);
                _scene.AssetLoader.AsyncLoadDelayFrames = 8;
                var eventLog = new List<string>();
                var loadedPages = new List<(string pageId, RuntimePage page)>();

                yield return TransitionWaiter.Wait(container.Push("home", playAnimation: false, pageId: "initial",
                    loadAsync: false, onLoad: loadedPage =>
                    {
                        loadedPages.Add(loadedPage);
                        eventLog.Add("OnLoad");
                        loadedPage.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"));
                    }));

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "initial" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "initial" }));
                var page = container.Pages["initial"];
                Assert.That(page, Is.Not.SameAs(prefab));
                Assert.That(page.gameObject.activeInHierarchy, Is.True);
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

            [UnityTest]
            public IEnumerator 履歴のあるコンテナにIDを省略して非同期ロードする_ロードとアニメーションの完了後に新しいページを表示する()
            {
                var container = CreateContainer();
                var homePrefab = RegisterPage("home");
                AddAnimation(homePrefab, homePrefab.AnimationContainer.PushExitAnimations);
                yield return TransitionWaiter.Wait(container.Push("home", playAnimation: false));
                var homeId = container.OrderedPagesIds[0];
                var home = container.Pages[homeId];

                var detailsPrefab = RegisterPage("details");
                AddAnimation(detailsPrefab, detailsPrefab.AnimationContainer.PushEnterAnimations);
                _scene.AssetLoader.AsyncLoadDelayFrames = 8;
                var loadedPages = new List<(string pageId, RuntimePage page)>();

                var transition = container.Push("details", playAnimation: true, loadAsync: true, onLoad: loadedPages.Add);
                yield return null;
                yield return null;

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(loadedPages, Is.Empty);
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { homeId }));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);

                yield return TransitionWaiter.Wait(transition);

                Assert.That(_scene.AssetLoader.AsyncLoadCount("details"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.SyncLoadCount("details"), Is.Zero);
                Assert.That(loadedPages, Has.Count.EqualTo(1));
                var (detailsId, details) = loadedPages[0];
                Assert.That(detailsId, Is.Not.Null.And.Not.Empty);
                Assert.That(detailsId, Is.Not.EqualTo(homeId));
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

            [UnityTest]
            public IEnumerator 最上位ページがstack無効_次のページに置き換わり元の履歴を保持する()
            {
                var container = CreateContainer();
                yield return PushPages(container, "home");
                RegisterPage("loading");
                yield return TransitionWaiter.Wait(container.Push("loading", playAnimation: false, stack: false,
                    pageId: "loading"));
                var loadingPage = container.Pages["loading"];
                var loadingObject = loadingPage.gameObject;
                Assert.That(loadingObject.activeInHierarchy, Is.True);
                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home", "loading" }));

                yield return PushPages(container, "details");
                yield return TransitionWaiter.WaitUntil(() => loadingObject == null, "the unstacked page to be destroyed");

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home", "details" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home", "details" }));
                Assert.That(container.Pages["home"].gameObject.activeInHierarchy, Is.False);
                Assert.That(container.Pages["details"].gameObject.activeInHierarchy, Is.True);
                Assert.That(_scene.AssetLoader.ReleaseCount("loading"), Is.EqualTo(1));
            }

            [UnityTest]
            public IEnumerator ジェネリック版で型を指定したプレハブにPageがない_指定した型のページを表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");
                TestPage loadedPage = null;

                yield return TransitionWaiter.Wait(container.Push<TestPage>("home", playAnimation: false,
                    pageId: "home", onLoad: loaded => loadedPage = loaded.page));

                Assert.That(loadedPage, Is.Not.Null);
                Assert.That(container.Pages["home"], Is.SameAs(loadedPage));
                Assert.That(loadedPage.gameObject.activeInHierarchy, Is.True);
            }

            [UnityTest]
            public IEnumerator Type版で型を指定したプレハブにPageがない_指定した型のページを表示する()
            {
                var container = CreateContainer();
                _scene.CreatePrefab("home");

                yield return TransitionWaiter.Wait(container.Push(typeof(TestPage), "home", playAnimation: false,
                    pageId: "home"));

                Assert.That(container.Pages["home"], Is.TypeOf<TestPage>());
                Assert.That(container.Pages["home"].gameObject.activeInHierarchy, Is.True);
            }
        }

        public sealed class Pop : PageContainerTest
        {
            [UnityTest]
            public IEnumerator 履歴がありアニメーションなしで1枚戻る_最上位ページを破棄して直前のページを再表示する()
            {
                var container = CreateContainer();
                var homePrefab = RegisterPage("home");
                AddAnimation(homePrefab, homePrefab.AnimationContainer.PopEnterAnimations);
                var detailsPrefab = RegisterPage("details");
                AddAnimation(detailsPrefab, detailsPrefab.AnimationContainer.PopExitAnimations);
                yield return TransitionWaiter.Wait(container.Push("home", playAnimation: false, pageId: "home"));
                yield return TransitionWaiter.Wait(container.Push("details", playAnimation: false, pageId: "details"));
                var home = container.Pages["home"];
                var exitPageObject = container.Pages["details"].gameObject;
                var exitAnimation = exitPageObject.GetComponent<RecordingTransitionAnimation>();

                yield return TransitionWaiter.Wait(container.Pop(playAnimation: false));
                yield return TransitionWaiter.WaitUntil(() => exitPageObject == null, "the popped page to be destroyed");

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(container.Pages["home"], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(home.GetComponent<RecordingTransitionAnimation>().SetupCalled, Is.False);
                Assert.That(exitAnimation.SetupCalled, Is.False);
                Assert.That(_scene.AssetLoader.ReleaseCount("details"), Is.EqualTo(1));
            }

            [UnityTest]
            public IEnumerator アニメーションありで複数枚戻る_中間ページをスキップして戻り先を表示する()
            {
                var container = CreateContainer();
                var homePrefab = RegisterPage("home");
                AddAnimation(homePrefab, homePrefab.AnimationContainer.PopEnterAnimations);
                var middlePrefab = RegisterPage("middle");
                AddAnimation(middlePrefab, middlePrefab.AnimationContainer.PopExitAnimations);
                var topPrefab = RegisterPage("top");
                AddAnimation(topPrefab, topPrefab.AnimationContainer.PopExitAnimations);
                yield return TransitionWaiter.Wait(container.Push("home", playAnimation: false, pageId: "home"));
                yield return TransitionWaiter.Wait(container.Push("middle", playAnimation: false, pageId: "middle"));
                yield return TransitionWaiter.Wait(container.Push("top", playAnimation: false, pageId: "top"));
                var home = container.Pages["home"];
                var middleObject = container.Pages["middle"].gameObject;
                var topObject = container.Pages["top"].gameObject;
                var middleAnimation = middleObject.GetComponent<RecordingTransitionAnimation>();
                var topAnimation = topObject.GetComponent<RecordingTransitionAnimation>();

                var transition = container.Pop(playAnimation: true, popCount: 2);
                Assert.That(container.IsInTransition, Is.True);
                yield return TransitionWaiter.Wait(transition);
                Assert.That(container.IsInTransition, Is.False);
                yield return TransitionWaiter.WaitUntil(() => middleObject == null && topObject == null,
                    "both popped pages to be destroyed");

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home" }));
                Assert.That(container.Pages["home"], Is.SameAs(home));
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(middleAnimation.SetupCalled, Is.False);
                Assert.That(topAnimation.LastTime, Is.EqualTo(topAnimation.Duration));
                var enterAnimation = home.GetComponent<RecordingTransitionAnimation>();
                Assert.That(enterAnimation.LastTime, Is.EqualTo(enterAnimation.Duration));
                Assert.That(home.TransitionAnimationProgress, Is.EqualTo(1f));
            }

            [UnityTest]
            public IEnumerator 履歴内の戻り先IDを指定する_指定ページまで戻る()
            {
                var container = CreateContainer();
                yield return PushPages(container, "home", "destination", "middle", "top");
                var destination = container.Pages["destination"];
                var middleObject = container.Pages["middle"].gameObject;
                var topObject = container.Pages["top"].gameObject;

                yield return TransitionWaiter.Wait(container.Pop(playAnimation: false, destinationPageId: "destination"));
                yield return TransitionWaiter.WaitUntil(() => middleObject == null && topObject == null,
                    "the pages above the destination to be destroyed");

                Assert.That(container.OrderedPagesIds, Is.EqualTo(new[] { "home", "destination" }));
                Assert.That(container.Pages.Keys, Is.EquivalentTo(new[] { "home", "destination" }));
                Assert.That(container.Pages["destination"], Is.SameAs(destination));
                Assert.That(destination.gameObject.activeInHierarchy, Is.True);
                Assert.That(container.Pages["home"].gameObject.activeInHierarchy, Is.False);
            }

            [UnityTest]
            public IEnumerator 残りが1枚_ページを破棄して履歴が空になる()
            {
                var container = CreateContainer();
                yield return PushPages(container, "home");
                var exitPageObject = container.Pages["home"].gameObject;

                yield return TransitionWaiter.Wait(container.Pop(playAnimation: false));
                yield return TransitionWaiter.WaitUntil(() => exitPageObject == null, "the last page to be destroyed");

                Assert.That(container.OrderedPagesIds, Is.Empty);
                Assert.That(container.Pages, Is.Empty);
            }

            [UnityTest]
            public IEnumerator 存在しない戻り先IDを指定する_遷移を始めず例外を返す()
            {
                var container = CreateContainer();
                yield return PushPages(container, "home");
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
            [UnityTest]
            public IEnumerator 同じpriorityのWillPushEnterが複数フレームかかる_全員の完了後に次のpriorityと遷移を進める()
            {
                var container = CreateContainer();
                RegisterPage("home");
                var eventLog = new List<string>();
                var firstCompletion = new TaskCompletionSource<bool>();
                var secondCompletion = new TaskCompletionSource<bool>();

                var transition = container.Push("home", playAnimation: false, onLoad: loaded =>
                {
                    loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "later"), priority: 10);
                    loaded.page.AddLifecycleEvent(
                        new RecordingPageLifecycleEvent(eventLog, "first", firstCompletion.Task), priority: -10);
                    loaded.page.AddLifecycleEvent(
                        new RecordingPageLifecycleEvent(eventLog, "second", secondCompletion.Task), priority: -10);
                });

                yield return TransitionWaiter.WaitUntil(
                    () => eventLog.Contains("first.WillPushEnter") && eventLog.Contains("second.WillPushEnter"),
                    "both listeners with the lower priority to start");
                yield return null;
                yield return null;

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(eventLog, Does.Not.Contain("later.WillPushEnter"));
                Assert.That(eventLog, Does.Not.Contain("first.DidPushEnter"));

                firstCompletion.SetResult(true);
                yield return TransitionWaiter.WaitUntil(() => eventLog.Contains("first.WillPushEnterCompleted"),
                    "the first lifecycle listener to finish");
                yield return null;

                Assert.That(container.IsInTransition, Is.True);
                Assert.That(eventLog, Does.Not.Contain("later.WillPushEnter"));

                secondCompletion.SetResult(true);
                yield return TransitionWaiter.Wait(transition);

                Assert.That(eventLog, Does.Contain("second.WillPushEnterCompleted"));
                Assert.That(eventLog.IndexOf("later.WillPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("second.WillPushEnterCompleted")));
                Assert.That(eventLog.IndexOf("later.WillPushEnterCompleted"),
                    Is.GreaterThan(eventLog.IndexOf("later.WillPushEnter")));
                Assert.That(eventLog.IndexOf("later.DidPushEnter"),
                    Is.GreaterThan(eventLog.IndexOf("later.WillPushEnterCompleted")));
                Assert.That(container.IsInTransition, Is.False);
                Assert.That(container.Pages[container.OrderedPagesIds[0]].gameObject.activeInHierarchy, Is.True);
            }
        }

        public sealed class CallbackReceiver : PageContainerTest
        {
            [UnityTest]
            public IEnumerator 登録済みレシーバーがある_ライフサイクルの前後で入退場ページを通知する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                RegisterPage("details");
                var eventLog = new List<string>();
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingPageCallbackReceiver>();
                receiver.EventLog = eventLog;
                container.AddCallbackReceiver(receiver);
                yield return TransitionWaiter.Wait(container.Push("home", playAnimation: false, pageId: "home",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "home"))));
                var home = container.Pages["home"];

                Assert.That(eventLog, Is.EqualTo(new[]
                {
                    "home.Initialize", "BeforePush", "home.WillPushEnter", "home.WillPushEnterCompleted",
                    "home.DidPushEnter", "AfterPush"
                }));
                eventLog.Clear();

                yield return TransitionWaiter.Wait(container.Push("details", playAnimation: false, pageId: "details",
                    onLoad: loaded => loaded.page.AddLifecycleEvent(new RecordingPageLifecycleEvent(eventLog, "details"))));
                var details = container.Pages["details"];
                var detailsObject = details.gameObject;

                yield return TransitionWaiter.Wait(container.Pop(playAnimation: false));
                yield return TransitionWaiter.WaitUntil(() => detailsObject == null, "the details page to be destroyed");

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

            [UnityTest]
            public IEnumerator レシーバーの登録を解除した_後続の遷移を通知しない()
            {
                var container = CreateContainer();
                var receiver = _scene.Canvas.gameObject.AddComponent<RecordingPageCallbackReceiver>();
                container.AddCallbackReceiver(receiver);
                yield return PushPages(container, "home");
                Assert.That(receiver.Calls, Has.Count.EqualTo(2));
                receiver.Calls.Clear();

                container.RemoveCallbackReceiver(receiver);
                yield return PushPages(container, "details");
                var detailsObject = container.Pages["details"].gameObject;
                yield return TransitionWaiter.Wait(container.Pop(playAnimation: false));
                yield return TransitionWaiter.WaitUntil(() => detailsObject == null, "the details page to be destroyed");

                Assert.That(receiver.Calls, Is.Empty);
            }

            [UnityTest]
            public IEnumerator Awake前からレシーバーコンポーネントがある_明示登録なしで遷移を通知する()
            {
                var container = CreateContainer(configureBeforeAwake: pageContainer =>
                    pageContainer.gameObject.AddComponent<RecordingPageCallbackReceiver>());
                var receiver = container.GetComponent<RecordingPageCallbackReceiver>();

                yield return PushPages(container, "home");

                var home = container.Pages["home"];
                Assert.That(receiver.Calls, Is.EqualTo(new[]
                {
                    ("BeforePush", home, (RuntimePage)null), ("AfterPush", home, (RuntimePage)null)
                }));
            }
        }

        public sealed class Preload : PageContainerTest
        {
            [UnityTest]
            public IEnumerator 非同期ロードが複数フレームかかる_要求とロード完了を区別して取得できる()
            {
                var container = CreateContainer();
                RegisterPage("home");
                _scene.AssetLoader.AsyncLoadDelayFrames = 8;
                Assert.That(container.IsPreloadRequested("home"), Is.False);
                Assert.That(container.IsPreloaded("home"), Is.False);

                var preload = container.Preload("home", loadAsync: true);
                yield return null;
                yield return null;

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.False);
                yield return TransitionWaiter.Wait(preload);

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.Zero);
                container.ReleasePreloaded("home");
            }

            [UnityTest]
            public IEnumerator 同期ロードを指定する_ロード済みとして取得できる()
            {
                var container = CreateContainer();
                RegisterPage("home");

                yield return TransitionWaiter.Wait(container.Preload("home", loadAsync: false));

                Assert.That(container.IsPreloadRequested("home"), Is.True);
                Assert.That(container.IsPreloaded("home"), Is.True);
                Assert.That(container.Pages, Is.Empty);
                Assert.That(_scene.AssetLoader.SyncLoadCount("home"), Is.EqualTo(1));
                Assert.That(_scene.AssetLoader.AsyncLoadCount("home"), Is.Zero);
                container.ReleasePreloaded("home");
            }

            [UnityTest]
            public IEnumerator ロード済みのキーを再度要求する_既存のリソースを保持して失敗を返す()
            {
                var container = CreateContainer();
                RegisterPage("home");
                yield return TransitionWaiter.Wait(container.Preload("home", loadAsync: false));

                yield return TransitionWaiter.WaitForFailure<InvalidOperationException>(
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
            [UnityTest]
            public IEnumerator ロード済みのキーを指定する_リソースを解放して先読み状態を解除する()
            {
                var container = CreateContainer();
                RegisterPage("home");
                yield return TransitionWaiter.Wait(container.Preload("home", loadAsync: false));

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

        public sealed class Find : PageContainerTest
        {
            [UnityTest]
            public IEnumerator 名前付きコンテナが生存している_破棄されるまで名前で取得できる()
            {
                var containerName = Guid.NewGuid().ToString();
                var container = CreateContainer(containerName);
                var containerObject = container.gameObject;
                Assert.That(PageContainer.Find(containerName), Is.SameAs(container));
                Assert.That(PageContainer.Instances, Does.Contain(container));

                Object.Destroy(containerObject);
                yield return TransitionWaiter.WaitUntil(() => containerObject == null, "the container to be destroyed");

                Assert.That(PageContainer.Find(containerName), Is.Null);
                Assert.That(PageContainer.Instances.Exists(instance => ReferenceEquals(instance, container)), Is.False);
            }
        }

        public sealed class Of : PageContainerTest
        {
            [UnityTest]
            public IEnumerator 表示中のページのTransformを指定する_所属するコンテナを返す()
            {
                var container = CreateContainer();
                yield return PushPages(container, "home");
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

        private IEnumerator PushPages(PageContainer container, params string[] resourceKeys)
        {
            foreach (var resourceKey in resourceKeys)
            {
                RegisterPage(resourceKey);
                yield return TransitionWaiter.Wait(container.Push(resourceKey, playAnimation: false, pageId: resourceKey));
            }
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
