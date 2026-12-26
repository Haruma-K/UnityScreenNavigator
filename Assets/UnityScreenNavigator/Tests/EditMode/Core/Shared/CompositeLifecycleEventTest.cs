#nullable enable

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class CompositeLifecycleEventTest
    {
        public sealed class RemoveItem
        {
            [TestCase(1)]
            [TestCase(3)]
            public void 同じリスナーが複数のpriorityにある_全priorityから削除して他のリスナーを残す(
                int remainingListenerPriority)
            {
                var lifecycleEvents = new CompositeLifecycleEvent<Action>();
                Action removedListener = () => Assert.Fail("The removed listener was executed.");
                var remainingListenerCalls = 0;
                lifecycleEvents.AddItem(removedListener, 1);
                lifecycleEvents.AddItem(removedListener, 2);
                lifecycleEvents.AddItem(removedListener, 3);
                lifecycleEvents.AddItem(() => remainingListenerCalls++, remainingListenerPriority);

                lifecycleEvents.RemoveItem(removedListener);

                Assert.That(lifecycleEvents.FindNextPriority(null), Is.EqualTo(remainingListenerPriority));
                Assert.That(lifecycleEvents.FindNextPriority(remainingListenerPriority), Is.Null);
                lifecycleEvents.ExecuteLifecycleEventsSequentially(listener => listener.Invoke());
                Assert.That(remainingListenerCalls, Is.EqualTo(1));
            }
        }

        public sealed class ExecuteAsyncLifecycleEventsSequentially
        {
            [Test]
            public async Task リスナーが未登録_即座に完了する()
            {
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();

                var executionAwaitable = lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke());

                Assert.That(executionAwaitable.IsCompleted, Is.True);
                await executionAwaitable;
            }

            [Test]
            public async Task 同じpriorityの途中のリスナーが同期的に例外を投げる_残りも開始し全員の完了を待ってから同じ例外を投げる()
            {
                var firstCompletionSource = new AwaitableCompletionSource();
                var expectedException = new InvalidOperationException("synchronous-failure");
                var isThirdStarted = false;
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                lifecycleEvents.AddItem(() => firstCompletionSource.Awaitable, 0);
                lifecycleEvents.AddItem(() => throw expectedException, 0);
                lifecycleEvents.AddItem(() =>
                {
                    isThirdStarted = true;
                    return AwaitableUtility.Completed();
                }, 0);

                var executionTask = lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke()).AsTask();

                await Task.Yield();
                Assert.That(isThirdStarted, Is.True);
                Assert.That(executionTask.IsCompleted, Is.False);

                firstCompletionSource.SetResult();
                Assert.That(await CatchExceptionAsync(executionTask), Is.SameAs(expectedException));
            }

            [Test]
            public async Task 同期と非同期の例外とキャンセルが混在する_通常例外だけをリスナー順に集約する()
            {
                var firstCompletionSource = new AwaitableCompletionSource();
                var canceledCompletionSource = new AwaitableCompletionSource();
                var fourthCompletionSource = new AwaitableCompletionSource();
                var firstException = new InvalidOperationException("first-asynchronous-failure");
                var secondException = new InvalidOperationException("second-synchronous-failure");
                var fourthException = new InvalidOperationException("fourth-asynchronous-failure");
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                lifecycleEvents.AddItem(() => firstCompletionSource.Awaitable, 0);
                lifecycleEvents.AddItem(() => throw secondException, 0);
                lifecycleEvents.AddItem(() => canceledCompletionSource.Awaitable, 0);
                lifecycleEvents.AddItem(() => fourthCompletionSource.Awaitable, 0);

                var executionTask = lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke()).AsTask();
                fourthCompletionSource.SetException(fourthException);
                canceledCompletionSource.SetCanceled();
                firstCompletionSource.SetException(firstException);

                var aggregateException = await CatchExceptionAsync(executionTask) as AggregateException;
                Assert.That(aggregateException?.InnerExceptions,
                    Is.EqualTo(new Exception[] { firstException, secondException, fourthException }));
            }

            [Test]
            public async Task リスナーがnullを返す_他のリスナーの完了を待ってからArgumentExceptionを投げる()
            {
                var pendingCompletionSource = new AwaitableCompletionSource();
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                lifecycleEvents.AddItem(() => null!, 0);
                lifecycleEvents.AddItem(() => pendingCompletionSource.Awaitable, 0);

                var executionTask = lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke()).AsTask();

                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                pendingCompletionSource.SetResult();
                Assert.That(await CatchExceptionAsync(executionTask), Is.TypeOf<ArgumentException>());
            }

            [Test]
            public async Task 複数のリスナーが同じAwaitableを返す_開始済みの処理の完了を待ってからArgumentExceptionを投げる()
            {
                var sharedCompletionSource = new AwaitableCompletionSource();
                var sharedAwaitable = sharedCompletionSource.Awaitable;
                var pendingCompletionSource = new AwaitableCompletionSource();
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                lifecycleEvents.AddItem(() => sharedAwaitable, 0);
                lifecycleEvents.AddItem(() => sharedAwaitable, 0);
                lifecycleEvents.AddItem(() => pendingCompletionSource.Awaitable, 0);

                var executionTask = lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke()).AsTask();

                pendingCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                sharedCompletionSource.SetResult();
                Assert.That(await CatchExceptionAsync(executionTask), Is.TypeOf<ArgumentException>());
            }

            [Test]
            public async Task 前のpriorityが失敗する_後のpriorityを実行しない()
            {
                var expectedException = new InvalidOperationException("earlier-priority-failure");
                var isLaterPriorityExecuted = false;
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                lifecycleEvents.AddItem(() => throw expectedException, 0);
                lifecycleEvents.AddItem(() =>
                {
                    isLaterPriorityExecuted = true;
                    return AwaitableUtility.Completed();
                }, 1);

                var executionTask = lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke()).AsTask();

                Assert.That(await CatchExceptionAsync(executionTask), Is.SameAs(expectedException));
                Assert.That(isLaterPriorityExecuted, Is.False);
            }

            [Test]
            public async Task 前のpriorityがキャンセルされる_後のpriorityを実行せずにOperationCanceledExceptionを投げる()
            {
                var canceledCompletionSource = new AwaitableCompletionSource();
                var isLaterPriorityExecuted = false;
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                lifecycleEvents.AddItem(() => canceledCompletionSource.Awaitable, 0);
                lifecycleEvents.AddItem(() =>
                {
                    isLaterPriorityExecuted = true;
                    return AwaitableUtility.Completed();
                }, 1);

                var executionTask = lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke()).AsTask();
                canceledCompletionSource.SetCanceled();

                // AsTask converts the cancellation to a TaskCanceledException, so derived types are also accepted.
                Assert.That(await CatchExceptionAsync(executionTask), Is.InstanceOf<OperationCanceledException>());
                Assert.That(isLaterPriorityExecuted, Is.False);
            }

            [Test]
            public async Task リスナーの開始中に同じpriorityのリスナーが増減する_開始時点のリスナーだけを実行する()
            {
                var executionLog = new List<string>();
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                Func<Awaitable> second = () => Record("second");
                Func<Awaitable> first = null!;
                first = () =>
                {
                    lifecycleEvents.RemoveItem(first);
                    lifecycleEvents.RemoveItem(second);
                    lifecycleEvents.AddItem(() => Record("added"), 0);
                    return Record("first");
                };
                lifecycleEvents.AddItem(first, 0);
                lifecycleEvents.AddItem(second, 0);

                await lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke());

                Assert.That(executionLog, Is.EqualTo(new[] { "first", "second" }));

                Awaitable Record(string listenerName)
                {
                    executionLog.Add(listenerName);
                    return AwaitableUtility.Completed();
                }
            }

            [Test]
            public async Task 完了待ちの間に実行中のpriorityのリスナーがすべて削除される_次のpriorityを実行する()
            {
                var completionSource = new AwaitableCompletionSource();
                var isLaterPriorityExecuted = false;
                Func<Awaitable> pendingListener = () => completionSource.Awaitable;
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                lifecycleEvents.AddItem(pendingListener, 0);
                lifecycleEvents.AddItem(() =>
                {
                    isLaterPriorityExecuted = true;
                    return AwaitableUtility.Completed();
                }, 1);

                var executionTask = lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke()).AsTask();
                lifecycleEvents.RemoveItem(pendingListener);
                completionSource.SetResult();
                await executionTask;

                Assert.That(isLaterPriorityExecuted, Is.True);
            }
        }

        public sealed class ExecuteCleanupLifecycleEvents
        {
            [Test]
            public async Task 前のpriorityが失敗する_後のpriorityの完了を待ってから同じ例外を投げる()
            {
                var expectedException = new InvalidOperationException("earlier-priority-failure");
                var laterCompletionSource = new AwaitableCompletionSource();
                var isLaterPriorityStarted = false;
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                lifecycleEvents.AddItem(() => throw expectedException, 0);
                lifecycleEvents.AddItem(() =>
                {
                    isLaterPriorityStarted = true;
                    return laterCompletionSource.Awaitable;
                }, 1);

                var cleanupTask = lifecycleEvents.ExecuteCleanupLifecycleEvents(x => x.Invoke()).AsTask();

                await Task.Yield();
                Assert.That(isLaterPriorityStarted, Is.True);
                Assert.That(cleanupTask.IsCompleted, Is.False);

                laterCompletionSource.SetResult();
                Assert.That(await CatchExceptionAsync(cleanupTask), Is.SameAs(expectedException));
            }

            [Test]
            public async Task 複数のpriorityで複数件が失敗する_すべての例外を実行順に集約する()
            {
                var firstException = new InvalidOperationException("priority-0-first-failure");
                var secondException = new InvalidOperationException("priority-0-second-failure");
                var laterException = new InvalidOperationException("priority-1-failure");
                var lifecycleEvents = new CompositeLifecycleEvent<Func<Awaitable>>();
                lifecycleEvents.AddItem(() => throw laterException, 1);
                lifecycleEvents.AddItem(() => throw firstException, 0);
                lifecycleEvents.AddItem(() => throw secondException, 0);

                var cleanupTask = lifecycleEvents.ExecuteCleanupLifecycleEvents(x => x.Invoke()).AsTask();

                var aggregateException = await CatchExceptionAsync(cleanupTask) as AggregateException;
                Assert.That(aggregateException?.InnerExceptions,
                    Is.EqualTo(new Exception[] { firstException, secondException, laterException }));
            }
        }

        public sealed class ExecuteSynchronousLifecycleEventsSequentially
        {
            [Test]
            public void priorityの順と異なる順で登録されている_priorityの昇順かつ登録順に実行する()
            {
                var executionLog = new List<string>();
                var lifecycleEvents = new CompositeLifecycleEvent<Action>();
                lifecycleEvents.AddItem(() => executionLog.Add("priority 1"), 1);
                lifecycleEvents.AddItem(() => executionLog.Add("priority 0 first"), 0);
                lifecycleEvents.AddItem(() => executionLog.Add("priority -1"), -1);
                lifecycleEvents.AddItem(() => executionLog.Add("priority 0 second"), 0);

                lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke());

                Assert.That(executionLog,
                    Is.EqualTo(new[] { "priority -1", "priority 0 first", "priority 0 second", "priority 1" }));
            }

            [Test]
            public void リスナーが例外を投げる_残りのリスナーを実行せずに同じ例外を投げる()
            {
                var expectedException = new InvalidOperationException("listener-failure");
                var executionLog = new List<string>();
                var lifecycleEvents = new CompositeLifecycleEvent<Action>();
                lifecycleEvents.AddItem(() => throw expectedException, 0);
                lifecycleEvents.AddItem(() => executionLog.Add("same priority"), 0);
                lifecycleEvents.AddItem(() => executionLog.Add("later priority"), 1);

                Assert.That(
                    () => lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke()),
                    Throws.Exception.SameAs(expectedException));
                Assert.That(executionLog, Is.Empty);
            }

            [Test]
            public void 実行中に同じpriorityのリスナーが増減する_開始時点のリスナーだけを実行する()
            {
                var executionLog = new List<string>();
                var lifecycleEvents = new CompositeLifecycleEvent<Action>();
                Action second = () => executionLog.Add("second");
                Action first = null!;
                first = () =>
                {
                    executionLog.Add("first");
                    lifecycleEvents.RemoveItem(first);
                    lifecycleEvents.RemoveItem(second);
                    lifecycleEvents.AddItem(() => executionLog.Add("added"), 0);
                };
                lifecycleEvents.AddItem(first, 0);
                lifecycleEvents.AddItem(second, 0);

                lifecycleEvents.ExecuteLifecycleEventsSequentially(x => x.Invoke());

                Assert.That(executionLog, Is.EqualTo(new[] { "first", "second" }));
            }
        }

        private static async Task<Exception?> CatchExceptionAsync(Task task)
        {
            try
            {
                await task;
                return null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }
    }
}
