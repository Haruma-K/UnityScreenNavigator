#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityScreenNavigator.Runtime.Core.Shared;
using UnityScreenNavigator.Runtime.Foundation.Coroutine;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    public sealed class CompositeLifecycleEventCoroutineTest
    {
        public sealed class ExecuteLifecycleEventsSequentiallyWithCoroutine
        {
            private const int FrameLimit = 120;

            [UnityTearDown]
            public IEnumerator DestroyCoroutineManager()
            {
                var coroutineManager = UnityEngine.Object.FindFirstObjectByType<CoroutineManager>();
                if (coroutineManager == null)
                    yield break;

                coroutineManager.StopAllCoroutines();
                UnityEngine.Object.Destroy(coroutineManager.gameObject);
                yield return null;
            }

            [UnityTest]
            public IEnumerator 同じpriorityに未完了の子がある_全員の終了を待ってから次のpriorityに進む()
            {
                var firstLow = new LifecycleEvent("first low");
                var secondLow = new LifecycleEvent("second low");
                var high = new LifecycleEvent("high");
                var composite = CreateComposite((high, 20), (firstLow, -5), (secondLow, -5));
                var started = new List<LifecycleEvent?>();
                var completed = new List<LifecycleEvent?>();
                var released = new HashSet<LifecycleEvent?> { high };

                IEnumerator Execute(LifecycleEvent? item)
                {
                    started.Add(item);
                    yield return null;
                    var waiting = WaitFor(() => released.Contains(item), $"release of {item}");
                    while (waiting.MoveNext())
                        yield return null;

                    completed.Add(item);
                }

                var execution = composite.ExecuteLifecycleEventsSequentially(Execute);
                Assert.That(started, Is.Empty);
                Assert.That(execution.MoveNext(), Is.True);
                Assert.That(started, Is.EqualTo(new[] { firstLow, secondLow }));
                Assert.That(completed, Is.Empty);

                released.Add(firstLow);
                yield return WaitFor(() => completed.Contains(firstLow), "first child to complete");

                Assert.That(execution.MoveNext(), Is.True);
                Assert.That(started, Is.EqualTo(new[] { firstLow, secondLow }));
                Assert.That(completed, Is.EqualTo(new[] { firstLow }));

                released.Add(secondLow);
                yield return RunToCompletion(execution);

                Assert.That(started, Is.EqualTo(new[] { firstLow, secondLow, high }));
                Assert.That(completed, Is.EqualTo(new[] { firstLow, secondLow, high }));
            }

            [UnityTest]
            public IEnumerator コールバック自体が例外を投げる_MoveNextから同じ例外を伝播する()
            {
                var first = new LifecycleEvent("first");
                var next = new LifecycleEvent("next");
                var composite = CreateComposite((first, 10), (next, 10));
                var called = new List<LifecycleEvent?>();
                var expectedException = new ApplicationException("coroutine callback failed");
                Func<LifecycleEvent?, IEnumerator> execute = item =>
                {
                    called.Add(item);
                    throw expectedException;
                };

                var execution = composite.ExecuteLifecycleEventsSequentially(execute);
                var exception = Assert.Throws<ApplicationException>(() => execution.MoveNext());

                Assert.That(exception, Is.SameAs(expectedException));
                Assert.That(called, Is.EqualTo(new[] { first }));
                yield break;
            }

            [UnityTest]
            public IEnumerator 子コルーチンが例外を投げる_例外をログに出し残りの子の終了後に次のpriorityへ進む()
            {
                var failing = new LifecycleEvent("failing");
                var pending = new LifecycleEvent("pending");
                var next = new LifecycleEvent("next");
                var composite = CreateComposite((next, 20), (failing, 10), (pending, 10));
                var called = new List<LifecycleEvent?>();
                var threw = false;
                var releasePending = false;

                IEnumerator FailAfterOneFrame()
                {
                    yield return null;
                    threw = true;
                    throw new ApplicationException("composite child failed");
                }

                IEnumerator Execute(LifecycleEvent? item)
                {
                    called.Add(item);
                    if (item == failing)
                        return FailAfterOneFrame();

                    return item == pending ? WaitFor(() => releasePending, "pending child release") : OneFrame();
                }

                LogAssert.Expect(LogType.Exception, "ApplicationException: composite child failed");
                var execution = composite.ExecuteLifecycleEventsSequentially(Execute);
                Assert.That(execution.MoveNext(), Is.True);

                yield return WaitFor(() => threw, "failing child to throw");

                Assert.That(execution.MoveNext(), Is.True);
                Assert.That(called, Is.EqualTo(new[] { failing, pending }));

                releasePending = true;
                yield return RunToCompletion(execution);

                Assert.That(called, Is.EqualTo(new[] { failing, pending, next }));
            }

            [UnityTest]
            public IEnumerator 登録がありコールバックがnull_最初のMoveNextでNullReferenceExceptionを投げる()
            {
                var composite = CreateComposite((new LifecycleEvent("first"), 10));
                var execution = composite.ExecuteLifecycleEventsSequentially((Func<LifecycleEvent?, IEnumerator>)null!);

                Assert.That(() => execution.MoveNext(), Throws.TypeOf<NullReferenceException>());
                yield break;
            }

            [UnityTest]
            public IEnumerator コールバックがnullを返す_最初のMoveNextでArgumentNullExceptionを投げる()
            {
                var composite = CreateComposite((new LifecycleEvent("first"), 10));
                Func<LifecycleEvent?, IEnumerator> execute = _ => null!;
                var execution = composite.ExecuteLifecycleEventsSequentially(execute);

                Assert.That(() => execution.MoveNext(), Throws.ArgumentNullException);
                yield break;
            }

            [UnityTest]
            public IEnumerator グループの待機中に登録を変更する_現在より大きいpriorityの変更を次の探索に反映する()
            {
                var running = new LifecycleEvent("running");
                var removed = new LifecycleEvent("removed");
                var addedLow = new LifecycleEvent("added low");
                var addedCurrent = new LifecycleEvent("added current");
                var addedHigh = new LifecycleEvent("added high");
                var composite = CreateComposite((running, 10), (removed, 20));
                var called = new List<LifecycleEvent?>();
                var releaseRunning = false;

                IEnumerator Execute(LifecycleEvent? item)
                {
                    called.Add(item);
                    return item == running ? WaitFor(() => releaseRunning, "running child release") : OneFrame();
                }

                var execution = composite.ExecuteLifecycleEventsSequentially(Execute);
                Assert.That(execution.MoveNext(), Is.True);
                Assert.That(called, Is.EqualTo(new[] { running }));

                composite.AddItem(addedLow, 0);
                composite.AddItem(addedCurrent, 10);
                composite.AddItem(addedHigh, 30);
                composite.RemoveItem(removed);
                releaseRunning = true;
                yield return RunToCompletion(execution);

                Assert.That(called, Is.EqualTo(new[] { running, addedHigh }));
            }

            [UnityTest]
            public IEnumerator 待機中に現在のpriorityの最後の項目を削除する_子の終了後にInvalidOperationExceptionを投げる()
            {
                var running = new LifecycleEvent("running");
                var next = new LifecycleEvent("next");
                var composite = CreateComposite((running, 10), (next, 20));
                var called = new List<LifecycleEvent?>();
                var completed = false;

                IEnumerator Execute(LifecycleEvent? item)
                {
                    called.Add(item);
                    yield return null;
                    completed = true;
                }

                var execution = composite.ExecuteLifecycleEventsSequentially(Execute);
                Assert.That(execution.MoveNext(), Is.True);

                composite.RemoveItem(running);
                Assert.That(execution.MoveNext(), Is.True);
                yield return WaitFor(() => completed, "running child to complete");

                Assert.That(() => execution.MoveNext(), Throws.InvalidOperationException);
                Assert.That(called, Is.EqualTo(new[] { running }));
            }

            private static IEnumerator OneFrame()
            {
                yield return null;
            }

            private static IEnumerator RunToCompletion(IEnumerator execution)
            {
                return WaitFor(() => !execution.MoveNext(), "lifecycle execution to complete");
            }

            private static IEnumerator WaitFor(Func<bool> condition, string awaitedEvent)
            {
                for (var frame = 0; frame < FrameLimit; frame++)
                {
                    if (condition())
                        yield break;

                    yield return null;
                }

                if (!condition())
                    throw new TimeoutException($"Timed out after {FrameLimit} frames waiting for {awaitedEvent}.");
            }
        }

        private static CompositeLifecycleEvent<LifecycleEvent?> CreateComposite(
            params (LifecycleEvent? Item, int Priority)[] registrations)
        {
            var composite = new CompositeLifecycleEvent<LifecycleEvent?>();
            foreach (var (item, priority) in registrations)
                composite.AddItem(item, priority);

            return composite;
        }

        private sealed class LifecycleEvent
        {
            private readonly string _name;

            public LifecycleEvent(string name)
            {
                _name = name;
            }

            public override string ToString()
            {
                return _name;
            }
        }
    }
}
