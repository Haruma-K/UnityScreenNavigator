#nullable enable

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class LifecycleEventPipelineTest
    {
        public sealed class Add
        {
            [Test]
            public void イベントがnull_ArgumentNullExceptionを投げる()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();

                Assert.That(
                    () => pipeline.Add(null!),
                    Throws.ArgumentNullException);
            }

            [Test]
            public void すでに登録済みのイベントを追加する_InvalidOperationExceptionを投げる()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var lifecycleEvent = new StubLifecycleEvent("duplicate");
                pipeline.Add(lifecycleEvent, priority: 0);

                Assert.That(
                    () => pipeline.Add(lifecycleEvent, priority: 1),
                    Throws.InvalidOperationException);
                Assert.That(pipeline.Count, Is.EqualTo(1));
            }
        }

        public sealed class Remove
        {
            [Test]
            public void イベントがnull_ArgumentNullExceptionを投げる()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();

                Assert.That(
                    () => pipeline.Remove(null!),
                    Throws.ArgumentNullException);
            }

            [Test]
            public void 未登録のイベントを削除する_InvalidOperationExceptionを投げる()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var unregisteredEvent = new StubLifecycleEvent("unregistered");

                Assert.That(
                    () => pipeline.Remove(unregisteredEvent),
                    Throws.InvalidOperationException);
            }

            [Test]
            public void 登録済みのイベントを削除する_以降の実行対象から外れ再登録できる()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var firstEvent = new StubLifecycleEvent("first");
                var secondEvent = new StubLifecycleEvent("second");
                pipeline.Add(firstEvent, priority: 0);
                pipeline.Add(secondEvent, priority: 1);

                pipeline.Remove(firstEvent);

                var executedNames = new List<string>();
                pipeline.Execute(lifecycleEvent => executedNames.Add(lifecycleEvent.Name));

                Assert.That(pipeline.Count, Is.EqualTo(1));
                Assert.That(executedNames, Is.EqualTo(new[] { "second" }));

                pipeline.Add(firstEvent, priority: 2);
                executedNames.Clear();
                pipeline.Execute(lifecycleEvent => executedNames.Add(lifecycleEvent.Name));

                Assert.That(pipeline.Count, Is.EqualTo(2));
                Assert.That(executedNames, Is.EqualTo(new[] { "second", "first" }));
            }
        }

        public sealed class ExecuteAsync
        {
            [Test]
            public void コールバックがnull_ArgumentNullExceptionを投げる()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();

                Assert.That(
                    () => pipeline.ExecuteAsync(null!),
                    Throws.ArgumentNullException);
            }

            [Test]
            public async Task 登録イベントが空_コールバックを呼ばず完了する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var callbackCount = 0;

                await pipeline.ExecuteAsync(_ =>
                {
                    callbackCount++;
                    return CreateCompletedAwaitable();
                }).AsTask();

                Assert.That(callbackCount, Is.EqualTo(0));
            }

            [Test]
            public async Task 異なる優先度のイベントがある_優先度の昇順に直列実行する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var lowPriorityEvent = new StubLifecycleEvent("p-10");
                var defaultPriorityEvent = new StubLifecycleEvent("p0");
                var highPriorityEvent = new StubLifecycleEvent("p10");
                pipeline.Add(highPriorityEvent, priority: 10);
                pipeline.Add(lowPriorityEvent, priority: -10);
                pipeline.Add(defaultPriorityEvent);

                var startedNames = new List<string>();
                var lowCompletionSource = new AwaitableCompletionSource();
                var defaultCompletionSource = new AwaitableCompletionSource();
                var highCompletionSource = new AwaitableCompletionSource();

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    startedNames.Add(lifecycleEvent.Name);
                    return lifecycleEvent.Name switch
                    {
                        "p-10" => lowCompletionSource.Awaitable,
                        "p0" => defaultCompletionSource.Awaitable,
                        "p10" => highCompletionSource.Awaitable,
                        _ => throw new InvalidOperationException(),
                    };
                }).AsTask();

                Assert.That(startedNames, Is.EqualTo(new[] { "p-10" }));
                Assert.That(executionTask.IsCompleted, Is.False);

                lowCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(startedNames, Is.EqualTo(new[] { "p-10", "p0" }));
                Assert.That(executionTask.IsCompleted, Is.False);

                defaultCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(startedNames, Is.EqualTo(new[] { "p-10", "p0", "p10" }));
                Assert.That(executionTask.IsCompleted, Is.False);

                highCompletionSource.SetResult();
                await executionTask;
                Assert.That(executionTask.IsCompletedSuccessfully, Is.True);
            }

            [Test]
            public async Task 同じ優先度に複数イベントがある_登録順に起動して並列待機する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var firstSibling = new StubLifecycleEvent("p0-first");
                var secondSibling = new StubLifecycleEvent("p0-second");
                var nextPriorityEvent = new StubLifecycleEvent("p1");
                pipeline.Add(firstSibling, priority: 0);
                pipeline.Add(secondSibling, priority: 0);
                pipeline.Add(nextPriorityEvent, priority: 1);

                var startedNames = new List<string>();
                var firstCompletionSource = new AwaitableCompletionSource();
                var secondCompletionSource = new AwaitableCompletionSource();
                var nextCompletionSource = new AwaitableCompletionSource();

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    startedNames.Add(lifecycleEvent.Name);
                    return lifecycleEvent.Name switch
                    {
                        "p0-first" => firstCompletionSource.Awaitable,
                        "p0-second" => secondCompletionSource.Awaitable,
                        "p1" => nextCompletionSource.Awaitable,
                        _ => throw new InvalidOperationException(),
                    };
                }).AsTask();

                Assert.That(startedNames, Is.EqualTo(new[] { "p0-first", "p0-second" }));

                firstCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(startedNames, Is.EqualTo(new[] { "p0-first", "p0-second" }));

                secondCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(startedNames, Is.EqualTo(new[] { "p0-first", "p0-second", "p1" }));

                nextCompletionSource.SetResult();
                await executionTask;
            }

            [Test]
            public async Task ある優先度で例外が起きる_同優先度の完了を待ってから再スローし後続優先度を実行しない()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("failing"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("sibling"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("next"), priority: 1);

                var failingCompletionSource = new AwaitableCompletionSource();
                var siblingCompletionSource = new AwaitableCompletionSource();
                var expectedException = new InvalidOperationException("lifecycle-fault");
                var nextExecuted = false;

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    if (lifecycleEvent.Name == "next")
                        nextExecuted = true;

                    return lifecycleEvent.Name switch
                    {
                        "failing" => failingCompletionSource.Awaitable,
                        "sibling" => siblingCompletionSource.Awaitable,
                        _ => CreateCompletedAwaitable(),
                    };
                }).AsTask();

                failingCompletionSource.SetException(expectedException);
                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                siblingCompletionSource.SetResult();

                Exception? caughtException = null;
                try
                {
                    await executionTask;
                }
                catch (Exception exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
                Assert.That(nextExecuted, Is.False);
            }

            [Test]
            public async Task 同優先度で複数の例外が起きる_すべて完了してからAggregateExceptionを投げ後続優先度を実行しない()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("first-fault"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("second-fault"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("next"), priority: 1);

                var firstCompletionSource = new AwaitableCompletionSource();
                var secondCompletionSource = new AwaitableCompletionSource();
                var firstException = new InvalidOperationException("fault-1");
                var secondException = new ArgumentException("fault-2");
                var nextExecuted = false;

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    if (lifecycleEvent.Name == "next")
                        nextExecuted = true;

                    return lifecycleEvent.Name switch
                    {
                        "first-fault" => firstCompletionSource.Awaitable,
                        "second-fault" => secondCompletionSource.Awaitable,
                        _ => CreateCompletedAwaitable(),
                    };
                }).AsTask();

                firstCompletionSource.SetException(firstException);
                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                secondCompletionSource.SetException(secondException);

                AggregateException? caughtException = null;
                try
                {
                    await executionTask;
                }
                catch (AggregateException exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.Not.Null);
                Assert.That(caughtException!.InnerExceptions, Is.EquivalentTo(new Exception[] { firstException, secondException }));
                Assert.That(nextExecuted, Is.False);
            }

            [Test]
            public async Task ある優先度でキャンセルされる_同優先度の完了を待ってからOperationCanceledExceptionを再スローし後続優先度を実行しない()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("canceled"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("sibling"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("next"), priority: 1);

                var canceledCompletionSource = new AwaitableCompletionSource();
                var siblingCompletionSource = new AwaitableCompletionSource();
                var nextExecuted = false;

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    if (lifecycleEvent.Name == "next")
                        nextExecuted = true;

                    return lifecycleEvent.Name switch
                    {
                        "canceled" => canceledCompletionSource.Awaitable,
                        "sibling" => siblingCompletionSource.Awaitable,
                        _ => CreateCompletedAwaitable(),
                    };
                }).AsTask();

                canceledCompletionSource.SetCanceled();
                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                siblingCompletionSource.SetResult();

                Exception? caughtException = null;
                try
                {
                    await executionTask;
                }
                catch (Exception exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.InstanceOf<OperationCanceledException>());
                Assert.That(nextExecuted, Is.False);
            }

            [Test]
            public async Task コールバックが同期例外を投げる_同優先度の実行中イベントの完了を待ってから再スローする()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("in-flight"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("sync-throw"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("next"), priority: 1);

                var inFlightCompletionSource = new AwaitableCompletionSource();
                var expectedException = new InvalidOperationException("sync-callback-fault");
                var nextExecuted = false;

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    if (lifecycleEvent.Name == "next")
                        nextExecuted = true;

                    if (lifecycleEvent.Name == "sync-throw")
                        throw expectedException;

                    return inFlightCompletionSource.Awaitable;
                }).AsTask();

                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                inFlightCompletionSource.SetResult();

                Exception? caughtException = null;
                try
                {
                    await executionTask;
                }
                catch (Exception exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
                Assert.That(nextExecuted, Is.False);
            }

            [Test]
            public async Task コールバックがnullのAwaitableを返す_同優先度の完了を待ってからInvalidOperationExceptionを投げる()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("in-flight"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("returns-null"), priority: 0);

                var inFlightCompletionSource = new AwaitableCompletionSource();

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    if (lifecycleEvent.Name == "returns-null")
                        return null!;

                    return inFlightCompletionSource.Awaitable;
                }).AsTask();

                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                inFlightCompletionSource.SetResult();

                Exception? caughtException = null;
                try
                {
                    await executionTask;
                }
                catch (Exception exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.InstanceOf<InvalidOperationException>());
            }

            [Test]
            public async Task 実行中にイベントを追加または削除する_進行中の実行には影響せず次回実行に反映される()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var mutatingEvent = new StubLifecycleEvent("mutator");
                var removedEvent = new StubLifecycleEvent("to-remove");
                var addedEvent = new StubLifecycleEvent("added");
                pipeline.Add(mutatingEvent, priority: 0);
                pipeline.Add(removedEvent, priority: 1);

                var firstPassNames = new List<string>();
                await pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    firstPassNames.Add(lifecycleEvent.Name);
                    if (lifecycleEvent == mutatingEvent)
                    {
                        pipeline.Remove(removedEvent);
                        pipeline.Add(addedEvent, priority: 1);
                    }

                    return CreateCompletedAwaitable();
                }).AsTask();

                var secondPassNames = new List<string>();
                await pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    secondPassNames.Add(lifecycleEvent.Name);
                    return CreateCompletedAwaitable();
                }).AsTask();

                Assert.That(firstPassNames, Is.EqualTo(new[] { "mutator", "to-remove" }));
                Assert.That(secondPassNames, Is.EqualTo(new[] { "mutator", "added" }));
            }
        }

        public sealed class Execute
        {
            [Test]
            public void コールバックがnull_ArgumentNullExceptionを投げる()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();

                Assert.That(
                    () => pipeline.Execute(null!),
                    Throws.ArgumentNullException);
            }

            [Test]
            public void 登録イベントが空_コールバックを呼ばず完了する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var callbackCount = 0;

                pipeline.Execute(_ => callbackCount++);

                Assert.That(callbackCount, Is.EqualTo(0));
            }

            [Test]
            public void 異なる優先度と同優先度のイベントがある_優先度の昇順かつ同優先度内は登録順に実行する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("p10"), priority: 10);
                pipeline.Add(new StubLifecycleEvent("p0-first"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("p-5"), priority: -5);
                pipeline.Add(new StubLifecycleEvent("p0-second"), priority: 0);

                var executedNames = new List<string>();
                pipeline.Execute(lifecycleEvent => executedNames.Add(lifecycleEvent.Name));

                Assert.That(executedNames, Is.EqualTo(new[] { "p-5", "p0-first", "p0-second", "p10" }));
            }

            [Test]
            public void コールバックが例外を投げる_後続のイベントを実行せず例外を伝播する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("first"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("second"), priority: 1);

                var expectedException = new InvalidOperationException("sync-fault");
                var executedNames = new List<string>();

                var caughtException = Assert.Throws<InvalidOperationException>(() =>
                {
                    pipeline.Execute(lifecycleEvent =>
                    {
                        executedNames.Add(lifecycleEvent.Name);
                        if (lifecycleEvent.Name == "first")
                            throw expectedException;
                    });
                });

                Assert.That(caughtException, Is.SameAs(expectedException));
                Assert.That(executedNames, Is.EqualTo(new[] { "first" }));
            }

            [Test]
            public void 実行中にイベントを追加または削除する_進行中の実行には影響せず次回実行に反映される()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var mutatingEvent = new StubLifecycleEvent("mutator");
                var removedEvent = new StubLifecycleEvent("to-remove");
                var addedEvent = new StubLifecycleEvent("added");
                pipeline.Add(mutatingEvent, priority: 0);
                pipeline.Add(removedEvent, priority: 1);

                var firstPassNames = new List<string>();
                pipeline.Execute(lifecycleEvent =>
                {
                    firstPassNames.Add(lifecycleEvent.Name);
                    if (lifecycleEvent == mutatingEvent)
                    {
                        pipeline.Remove(removedEvent);
                        pipeline.Add(addedEvent, priority: 1);
                    }
                });

                var secondPassNames = new List<string>();
                pipeline.Execute(lifecycleEvent => secondPassNames.Add(lifecycleEvent.Name));

                Assert.That(firstPassNames, Is.EqualTo(new[] { "mutator", "to-remove" }));
                Assert.That(secondPassNames, Is.EqualTo(new[] { "mutator", "added" }));
            }
        }

        private static UnityEngine.Awaitable CreateCompletedAwaitable()
        {
            var completionSource = new AwaitableCompletionSource();
            completionSource.SetResult();
            return completionSource.Awaitable;
        }

        private sealed class StubLifecycleEvent
        {
            internal StubLifecycleEvent(string name)
            {
                Name = name;
            }

            internal string Name { get; }
        }
    }
}
