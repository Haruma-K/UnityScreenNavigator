using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using RuntimePage = UnityScreenNavigator.Page;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    public abstract class LoadedScreenOwnerTest
    {
        private const string ResourceKey = "screen";
        private GameObject _prefab;

        [SetUp]
        public void SetUp()
        {
            _prefab = new GameObject($"Screen {Guid.NewGuid()}");
        }

        [TearDown]
        public async Task TearDown()
        {
            foreach (var instance in FindInstantiatedObjects())
                Object.Destroy(instance);

            Object.Destroy(_prefab);
            await Awaitable.NextFrameAsync();
        }

        public sealed class InstantiateAndTrack : LoadedScreenOwnerTest
        {
            [Test]
            public async Task 型が一致しない_生成物を破棄してアセットを解放する()
            {
                var owner = new LoadedScreenOwner<RuntimePage>("page", _ => AwaitableUtility.Completed());
                var releases = 0;
                var assetHandle = new AssetHandle<GameObject>(_prefab, () => releases++);
                var wrongType = typeof(CanvasGroup);

                var exception = Assert.Throws<InvalidCastException>(
                    () => owner.InstantiateAndTrack(assetHandle, wrongType, ResourceKey));

                Assert.That(exception.Message, Is.EqualTo(
                    $"The component of type '{wrongType}' could not be obtained as a page from the resource '{ResourceKey}'."));
                Assert.That(releases, Is.EqualTo(1));
                await Awaitable.NextFrameAsync();
                Assert.That(FindInstantiatedObjects(), Is.Empty);
            }

            [Test]
            public async Task 所有開始の直前にキャンセルされる_生成物を破棄してアセットを解放する()
            {
                var owner = new LoadedScreenOwner<RuntimePage>("page", _ => AwaitableUtility.Completed());
                var releases = 0;
                var assetHandle = new AssetHandle<GameObject>(_prefab, () => releases++);
                var cancellation = new OperationCanceledException();
                RuntimePage screenBeforeTracking = null;
                var releasesDuringCallback = -1;

                var exception = Assert.Throws<OperationCanceledException>(() =>
                    owner.InstantiateAndTrack(assetHandle, typeof(RuntimePage), ResourceKey, () =>
                    {
                        screenBeforeTracking = FindInstantiatedObjects().Single().GetComponent<RuntimePage>();
                        owner.ReleaseAllAfterStartingCleanup();
                        releasesDuringCallback = releases;
                        throw cancellation;
                    }));

                Assert.That(exception, Is.SameAs(cancellation));
                Assert.That(screenBeforeTracking != null, Is.True);
                Assert.That(releasesDuringCallback, Is.Zero);
                Assert.That(releases, Is.EqualTo(1));
                await Awaitable.NextFrameAsync();
                Assert.That(FindInstantiatedObjects(), Is.Empty);
            }
        }

        public sealed class CleanupAndReleaseAsync : LoadedScreenOwnerTest
        {
            [Test]
            public async Task 初期化を開始した画面_Cleanupの完了を待ってから解放する()
            {
                var cleanupCompletion = new AwaitableCompletionSource();
                var cleanupCalls = 0;
                var releases = 0;
                var owner = new LoadedScreenOwner<RuntimePage>("page", _ =>
                {
                    cleanupCalls++;
                    return cleanupCompletion.Awaitable;
                });
                var page = InstantiatePage(owner, () => releases++);
                var pageObject = page.gameObject;
                owner.MarkInitializationStarted(page);

                var release = owner.CleanupAndReleaseAsync(new[] { page }, () => false);
                try
                {
                    await Awaitable.NextFrameAsync();
                    Assert.That(cleanupCalls, Is.EqualTo(1));
                    Assert.That(releases, Is.Zero);
                    Assert.That(pageObject != null, Is.True);
                }
                finally
                {
                    cleanupCompletion.SetResult();
                }

                await TransitionWaiter.WaitAsync(release);
                Assert.That(releases, Is.EqualTo(1));
                await TransitionWaiter.WaitUntilAsync(() => pageObject == null, "the page to be destroyed");
            }

            [Test]
            public async Task 初期化を開始していない画面_Cleanupを呼ばずに解放する()
            {
                var cleanupCalls = 0;
                var releases = 0;
                var owner = new LoadedScreenOwner<RuntimePage>("page", _ =>
                {
                    cleanupCalls++;
                    return AwaitableUtility.Completed();
                });
                var page = InstantiatePage(owner, () => releases++);
                var pageObject = page.gameObject;

                await owner.CleanupAndReleaseAsync(page, () => false);

                Assert.That(cleanupCalls, Is.Zero);
                Assert.That(releases, Is.EqualTo(1));
                await TransitionWaiter.WaitUntilAsync(() => pageObject == null, "the page to be destroyed");
            }

            [Test]
            public async Task Cleanupが失敗する_例外をログに出して画面を解放する()
            {
                var releases = 0;
                var owner = new LoadedScreenOwner<RuntimePage>("page",
                    _ => throw new InvalidOperationException("Cleanup failed."));
                var page = InstantiatePage(owner, () => releases++);
                var pageObject = page.gameObject;
                owner.MarkInitializationStarted(page);
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: Cleanup failed.");

                await owner.CleanupAndReleaseAsync(page, () => false);

                Assert.That(releases, Is.EqualTo(1));
                await TransitionWaiter.WaitUntilAsync(() => pageObject == null, "the page to be destroyed");
            }

            [Test]
            public async Task 通常のCleanup中に破棄される_Cleanupを再開せずアセットを一度だけ解放する()
            {
                var cleanupCompletion = new AwaitableCompletionSource();
                var cleanupCalls = 0;
                var releases = 0;
                var isDestroyed = false;
                var owner = new LoadedScreenOwner<RuntimePage>("page", _ =>
                {
                    cleanupCalls++;
                    return cleanupCalls == 1 ? cleanupCompletion.Awaitable : AwaitableUtility.Completed();
                });
                var page = InstantiatePage(owner, () => releases++);
                var pageObject = page.gameObject;
                owner.MarkInitializationStarted(page);

                var release = owner.CleanupAndReleaseAsync(page, () => isDestroyed);
                try
                {
                    Assert.That(cleanupCalls, Is.EqualTo(1));
                    isDestroyed = true;
                    WithCleanupOnDestroy(() => owner.ReleaseAllInHistoryOrder(new[] { page }));
                    Assert.That(releases, Is.EqualTo(1));
                }
                finally
                {
                    cleanupCompletion.SetException(new OperationCanceledException());
                }

                await TransitionWaiter.WaitAsync(release);
                Assert.That(cleanupCalls, Is.EqualTo(1));
                Assert.That(releases, Is.EqualTo(1));
                await TransitionWaiter.WaitUntilAsync(() => pageObject == null, "the page to be destroyed");
                LogAssert.NoUnexpectedReceived();
            }
        }

        public sealed class ReleaseAllInHistoryOrder : LoadedScreenOwnerTest
        {
            [Test]
            public void 履歴外にも所有画面がある_履歴の順に一枚ずつ後始末してから残りを解放する()
            {
                var releasedPages = new List<string>();
                var cleanupStarts = new List<(RuntimePage Page, int ReleasedCount)>();
                var owner = new LoadedScreenOwner<RuntimePage>("page", page =>
                {
                    cleanupStarts.Add((page, releasedPages.Count));
                    return AwaitableUtility.Completed();
                });
                var outsideHistory = InstantiatePage(owner, () => releasedPages.Add("outside history"));
                var top = InstantiatePage(owner, () => releasedPages.Add("top"));
                var bottom = InstantiatePage(owner, () => releasedPages.Add("bottom"));
                owner.MarkInitializationStarted(outsideHistory);
                owner.MarkInitializationStarted(top);
                owner.MarkInitializationStarted(bottom);

                WithCleanupOnDestroy(() => owner.ReleaseAllInHistoryOrder(new[] { bottom, top }));

                Assert.That(cleanupStarts, Is.EqualTo(new[] { (bottom, 0), (top, 1), (outsideHistory, 2) }));
                Assert.That(releasedPages, Is.EqualTo(new[] { "bottom", "top", "outside history" }));
            }
        }

        public sealed class ReleaseAllAfterStartingCleanup : LoadedScreenOwnerTest
        {
            [Test]
            public void 全件のCleanupを先に開始する_どのCleanupの開始時点でも解放が始まっていない()
            {
                var firstCleanup = new AwaitableCompletionSource();
                var releases = 0;
                var releasesAtCleanupStart = new List<int>();
                var owner = new LoadedScreenOwner<RuntimePage>("page", _ =>
                {
                    releasesAtCleanupStart.Add(releases);
                    return releasesAtCleanupStart.Count == 1 ? firstCleanup.Awaitable : AwaitableUtility.Completed();
                });
                var first = InstantiatePage(owner, () => releases++);
                var second = InstantiatePage(owner, () => releases++);
                owner.MarkInitializationStarted(first);
                owner.MarkInitializationStarted(second);

                try
                {
                    WithCleanupOnDestroy(owner.ReleaseAllAfterStartingCleanup);

                    Assert.That(releasesAtCleanupStart, Is.EqualTo(new[] { 0, 0 }));
                    Assert.That(releases, Is.EqualTo(2));
                }
                finally
                {
                    firstCleanup.SetResult();
                }
            }

            [Test]
            public async Task 全件のCleanupの開始中に所有画面が増える_新しい画面は今回の解放対象に含まれない()
            {
                var originalReleases = 0;
                var newReleases = 0;
                RuntimePage newPage = null;
                LoadedScreenOwner<RuntimePage> owner = null;
                owner = new("page", _ =>
                {
                    newPage = InstantiatePage(owner, () => newReleases++);
                    return AwaitableUtility.Completed();
                });
                var original = InstantiatePage(owner, () => originalReleases++);
                owner.MarkInitializationStarted(original);

                WithCleanupOnDestroy(owner.ReleaseAllAfterStartingCleanup);

                Assert.That(originalReleases, Is.EqualTo(1));
                Assert.That(newReleases, Is.Zero);
                await Awaitable.NextFrameAsync();
                Assert.That(newPage != null, Is.True);
                await owner.CleanupAndReleaseAsync(newPage, () => false);
                Assert.That(newReleases, Is.EqualTo(1));
            }
        }

        private RuntimePage InstantiatePage(LoadedScreenOwner<RuntimePage> owner, Action onDispose)
        {
            var assetHandle = new AssetHandle<GameObject>(_prefab, onDispose);
            return owner.InstantiateAndTrack(assetHandle, typeof(RuntimePage), ResourceKey);
        }

        private IEnumerable<GameObject> FindInstantiatedObjects()
        {
            var instanceName = _prefab.name + "(Clone)";
            return Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(transform => transform.name == instanceName)
                .Select(transform => transform.gameObject);
        }

        private static void WithCleanupOnDestroy(Action releaseAll)
        {
            var settings = UnityScreenNavigatorSettings.Instance;
            var previousCallCleanup = settings.CallCleanupWhenDestroy;
            try
            {
                settings.CallCleanupWhenDestroy = true;
                releaseAll();
            }
            finally
            {
                settings.CallCleanupWhenDestroy = previousCallCleanup;
            }
        }
    }
}
