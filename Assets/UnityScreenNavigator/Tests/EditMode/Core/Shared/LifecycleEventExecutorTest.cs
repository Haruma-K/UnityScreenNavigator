#nullable enable

using System;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class LifecycleEventExecutorTest
    {
        public sealed class ExecuteInParallelAndCollectExceptions
        {
            [Test]
            public async Task 同期と非同期の例外とキャンセルが混在する_すべての完了を待ってから元の例外をイベント順に返す()
            {
                var firstCompletionSource = new AwaitableCompletionSource();
                var canceledCompletionSource = new AwaitableCompletionSource();
                var firstException = new InvalidOperationException();
                var synchronousException = new ArgumentException();
                var cancellation = new OperationCanceledException();
                var lifecycleEvents = new Func<Awaitable>[]
                {
                    () => firstCompletionSource.Awaitable,
                    () => throw synchronousException,
                    () => canceledCompletionSource.Awaitable,
                };

                var executionTask = LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(
                    lifecycleEvents, lifecycleEvent => lifecycleEvent()).AsTask();

                canceledCompletionSource.SetException(cancellation);
                Assert.That(executionTask.IsCompleted, Is.False);

                firstCompletionSource.SetException(firstException);
                Assert.That(await executionTask,
                    Is.EqualTo(new Exception[] { firstException, synchronousException, cancellation }));
            }
        }
    }
}
