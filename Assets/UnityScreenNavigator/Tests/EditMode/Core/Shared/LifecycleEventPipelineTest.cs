#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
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

            [Test]
            public void 削除済みのイベントを再追加する_新しい優先度で実行される()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                var removedEvent = new StubLifecycleEvent("removed");
                pipeline.Add(removedEvent, priority: 0);
                pipeline.Add(new StubLifecycleEvent("registered"), priority: 1);
                pipeline.Remove(removedEvent);

                pipeline.Add(removedEvent, priority: 2);

                var executedNames = new List<string>();
                pipeline.Execute(lifecycleEvent => executedNames.Add(lifecycleEvent.Name));

                Assert.That(pipeline.Count, Is.EqualTo(2));
                Assert.That(executedNames, Is.EqualTo(new[] { "registered", "removed" }));
            }

            [Test]
            public void 破棄済みのUnityオブジェクトを追加する_ArgumentExceptionを投げる()
            {
                var pipeline = new LifecycleEventPipeline<StubScriptableLifecycleEvent>();
                var lifecycleEvent = ScriptableObject.CreateInstance<StubScriptableLifecycleEvent>();
                try
                {
                    UnityEngine.Object.DestroyImmediate(lifecycleEvent);

                    Assert.That(() => pipeline.Add(lifecycleEvent), Throws.ArgumentException);
                    Assert.That(pipeline.Count, Is.Zero);
                }
                finally
                {
                    if (lifecycleEvent != null)
                        UnityEngine.Object.DestroyImmediate(lifecycleEvent);
                }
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
            public void 登録済みのイベントを削除する_以降の実行対象から外れる()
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
            }

            [Test]
            public void Equalsで等しい別イベントを削除する_指定した参照だけが外れる()
            {
                var pipeline = new LifecycleEventPipeline<AlwaysEqualLifecycleEvent>();
                var firstEvent = new AlwaysEqualLifecycleEvent();
                var secondEvent = new AlwaysEqualLifecycleEvent();
                pipeline.Add(firstEvent);
                pipeline.Add(secondEvent);

                pipeline.Remove(secondEvent);

                var executedEvents = new List<AlwaysEqualLifecycleEvent>();
                pipeline.Execute(executedEvents.Add);

                Assert.That(pipeline.Count, Is.EqualTo(1));
                Assert.That(executedEvents, Has.Count.EqualTo(1));
                Assert.That(executedEvents[0], Is.SameAs(firstEvent));
            }

            [Test]
            public void 登録後にハッシュコードが変わる_参照が一致するイベントを削除できる()
            {
                var pipeline = new LifecycleEventPipeline<MutableHashLifecycleEvent>();
                var lifecycleEvent = new MutableHashLifecycleEvent { HashCode = 1 };
                pipeline.Add(lifecycleEvent);
                lifecycleEvent.HashCode = 2;

                pipeline.Remove(lifecycleEvent);

                var executedEvents = new List<MutableHashLifecycleEvent>();
                pipeline.Execute(executedEvents.Add);

                Assert.That(pipeline.Count, Is.Zero);
                Assert.That(executedEvents, Is.Empty);
            }

            [Test]
            public void 登録後にUnityオブジェクトが破棄される_参照が一致するイベントを削除できる()
            {
                var pipeline = new LifecycleEventPipeline<StubScriptableLifecycleEvent>();
                var lifecycleEvent = ScriptableObject.CreateInstance<StubScriptableLifecycleEvent>();
                try
                {
                    pipeline.Add(lifecycleEvent);
                    UnityEngine.Object.DestroyImmediate(lifecycleEvent);

                    pipeline.Remove(lifecycleEvent);

                    var executedEvents = new List<StubScriptableLifecycleEvent>();
                    pipeline.Execute(executedEvents.Add);

                    Assert.That(pipeline.Count, Is.Zero);
                    Assert.That(executedEvents, Is.Empty);
                }
                finally
                {
                    if (lifecycleEvent != null)
                        UnityEngine.Object.DestroyImmediate(lifecycleEvent);
                }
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
                var lowPriorityEventCompletionSource = new AwaitableCompletionSource();
                var defaultPriorityEventCompletionSource = new AwaitableCompletionSource();
                var highPriorityEventCompletionSource = new AwaitableCompletionSource();

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    startedNames.Add(lifecycleEvent.Name);
                    return lifecycleEvent.Name switch
                    {
                        "p-10" => lowPriorityEventCompletionSource.Awaitable,
                        "p0" => defaultPriorityEventCompletionSource.Awaitable,
                        "p10" => highPriorityEventCompletionSource.Awaitable,
                        _ => throw new InvalidOperationException(),
                    };
                }).AsTask();

                Assert.That(startedNames, Is.EqualTo(new[] { "p-10" }));
                Assert.That(executionTask.IsCompleted, Is.False);

                lowPriorityEventCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(startedNames, Is.EqualTo(new[] { "p-10", "p0" }));
                Assert.That(executionTask.IsCompleted, Is.False);

                defaultPriorityEventCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(startedNames, Is.EqualTo(new[] { "p-10", "p0", "p10" }));
                Assert.That(executionTask.IsCompleted, Is.False);

                highPriorityEventCompletionSource.SetResult();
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
            public async Task ある優先度で例外が起きる_同優先度の完了後に例外を伝播する()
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
            public async Task 同優先度で複数の例外が起きる_全件の完了後に失敗を集約する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("first-fault"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("sync-canceled"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("sync-fault"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("second-fault"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("next"), priority: 1);

                var firstCompletionSource = new AwaitableCompletionSource();
                var secondCompletionSource = new AwaitableCompletionSource();
                var firstException = new InvalidOperationException("fault-1");
                var synchronousException = new NotSupportedException("sync-fault");
                var secondException = new ArgumentException("fault-2");
                var nextExecuted = false;

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    if (lifecycleEvent.Name == "next")
                        nextExecuted = true;

                    return lifecycleEvent.Name switch
                    {
                        "first-fault" => firstCompletionSource.Awaitable,
                        "sync-canceled" => throw new OperationCanceledException(),
                        "sync-fault" => throw synchronousException,
                        "second-fault" => secondCompletionSource.Awaitable,
                        _ => CreateCompletedAwaitable(),
                    };
                }).AsTask();

                firstCompletionSource.SetException(firstException);
                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                secondCompletionSource.SetException(new AggregateException(secondException));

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
                Assert.That(caughtException!.InnerExceptions,
                    Is.EquivalentTo(new Exception[] { firstException, synchronousException, secondException }));
                Assert.That(nextExecuted, Is.False);
            }

            [Test]
            public async Task ある優先度でキャンセルされる_同優先度の完了後にキャンセルを伝播する()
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

            [TestCase(true)]
            [TestCase(false)]
            public async Task 同期と非同期でキャンセルされる_最初のキャンセルを直接awaitに伝播する(
                bool firstEventCancelsSynchronously)
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("first"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("second"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("next"), priority: 1);

                using var firstCancellationSource = new CancellationTokenSource();
                firstCancellationSource.Cancel();
                var firstCancellation = new OperationCanceledException(firstCancellationSource.Token);
                var secondCancellation = new OperationCanceledException(new CancellationToken(canceled: true));
                var synchronousCancellation = firstEventCancelsSynchronously ? firstCancellation : secondCancellation;
                var asynchronousCancellation = firstEventCancelsSynchronously ? secondCancellation : firstCancellation;
                var synchronousEventName = firstEventCancelsSynchronously ? "first" : "second";
                var asynchronousEventCompletionSource = new AwaitableCompletionSource();
                var startedNames = new List<string>();

                var cancellationTask = AwaitPipelineCancellationAsync();
                Assert.That(cancellationTask.IsCompleted, Is.False);

                asynchronousEventCompletionSource.SetException(asynchronousCancellation);
                var propagatedCancellation = await cancellationTask;

                Assert.That(propagatedCancellation, Is.SameAs(firstCancellation));
                Assert.That(propagatedCancellation!.CancellationToken, Is.EqualTo(firstCancellationSource.Token));
                Assert.That(startedNames, Is.EqualTo(new[] { "first", "second" }));

                async Task<OperationCanceledException?> AwaitPipelineCancellationAsync()
                {
                    try
                    {
                        await pipeline.ExecuteAsync(lifecycleEvent =>
                        {
                            startedNames.Add(lifecycleEvent.Name);
                            if (lifecycleEvent.Name == synchronousEventName)
                                throw synchronousCancellation;

                            return lifecycleEvent.Name == "next"
                                ? CreateCompletedAwaitable()
                                : asynchronousEventCompletionSource.Awaitable;
                        });

                        return null;
                    }
                    catch (OperationCanceledException exception)
                    {
                        return exception;
                    }
                }
            }

            [Test]
            public async Task コールバックが同期例外を投げる_同優先度の完了後に例外を伝播する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("before"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("sync-throw"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("after"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("next"), priority: 1);

                var beforeEventCompletionSource = new AwaitableCompletionSource();
                var afterEventCompletionSource = new AwaitableCompletionSource();
                var expectedException = new InvalidOperationException("sync-callback-fault");
                var startedNames = new List<string>();

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    startedNames.Add(lifecycleEvent.Name);
                    return lifecycleEvent.Name switch
                    {
                        "before" => beforeEventCompletionSource.Awaitable,
                        "sync-throw" => throw expectedException,
                        "after" => afterEventCompletionSource.Awaitable,
                        _ => CreateCompletedAwaitable(),
                    };
                }).AsTask();

                Assert.That(startedNames, Is.EqualTo(new[] { "before", "sync-throw", "after" }));
                Assert.That(executionTask.IsCompleted, Is.False);

                beforeEventCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                afterEventCompletionSource.SetResult();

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
                Assert.That(startedNames, Does.Not.Contain("next"));
            }

            [Test]
            public async Task コールバックがnullを返す_同優先度の完了後に失敗する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("before"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("returns-null"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("after"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("next"), priority: 1);

                var beforeEventCompletionSource = new AwaitableCompletionSource();
                var afterEventCompletionSource = new AwaitableCompletionSource();
                var startedNames = new List<string>();

                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    startedNames.Add(lifecycleEvent.Name);
                    return lifecycleEvent.Name switch
                    {
                        "before" => beforeEventCompletionSource.Awaitable,
                        "returns-null" => null!,
                        "after" => afterEventCompletionSource.Awaitable,
                        _ => CreateCompletedAwaitable(),
                    };
                }).AsTask();

                Assert.That(startedNames, Is.EqualTo(new[] { "before", "returns-null", "after" }));
                Assert.That(executionTask.IsCompleted, Is.False);

                beforeEventCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(executionTask.IsCompleted, Is.False);

                afterEventCompletionSource.SetResult();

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
                Assert.That(startedNames, Does.Not.Contain("next"));
            }

            [Test]
            public async Task 同じ未完了Awaitableが返る_共有Awaitableの完了後に失敗する()
            {
                var pipeline = new LifecycleEventPipeline<StubLifecycleEvent>();
                pipeline.Add(new StubLifecycleEvent("first"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("duplicate"), priority: 0);
                pipeline.Add(new StubLifecycleEvent("next"), priority: 1);

                var sharedEventCompletionSource = new AwaitableCompletionSource();
                var sharedAwaitable = sharedEventCompletionSource.Awaitable;
                var startedNames = new List<string>();
                var executionTask = pipeline.ExecuteAsync(lifecycleEvent =>
                {
                    startedNames.Add(lifecycleEvent.Name);
                    return lifecycleEvent.Name == "next"
                        ? CreateCompletedAwaitable()
                        : sharedAwaitable;
                }).AsTask();

                Assert.That(startedNames, Is.EqualTo(new[] { "first", "duplicate" }));
                Assert.That(executionTask.IsCompleted, Is.False);

                sharedEventCompletionSource.SetResult();

                var completedTask = await Task.WhenAny(executionTask, Task.Delay(TimeSpan.FromSeconds(3)));
                Assert.That(completedTask, Is.SameAs(executionTask), "The pipeline did not finish after the shared Awaitable completed.");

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
                Assert.That(startedNames, Does.Not.Contain("next"));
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

        private sealed class AlwaysEqualLifecycleEvent
        {
            public override bool Equals(object? obj) => true;

            public override int GetHashCode() => 0;
        }

        private sealed class MutableHashLifecycleEvent
        {
            internal int HashCode { get; set; }

            public override bool Equals(object? obj) => ReferenceEquals(this, obj);

            public override int GetHashCode() => HashCode;
        }

        private sealed class StubScriptableLifecycleEvent : ScriptableObject
        {
        }
    }
}
