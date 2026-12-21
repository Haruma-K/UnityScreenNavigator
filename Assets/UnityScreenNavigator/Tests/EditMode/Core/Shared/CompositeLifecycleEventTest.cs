#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityScreenNavigator.Runtime.Core.Shared;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class CompositeLifecycleEventTest
    {
        public sealed class AddItem
        {
            [Test]
            public void 異なるpriorityを指定する_指定されたグループに項目を登録する()
            {
                var existing = new LifecycleEvent("existing");
                var added = new LifecycleEvent("added");
                var composite = CreateComposite((existing, 10));

                composite.AddItem(added, -5);

                Assert.That(composite.GetItems(-5), Is.EqualTo(new[] { added }));
                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { existing }));
            }

            [Test]
            public void 同じpriorityを指定する_そのグループの末尾に項目を追加する()
            {
                var first = new LifecycleEvent("first");
                var second = new LifecycleEvent("second");
                var composite = CreateComposite((first, 10));

                composite.AddItem(second, 10);

                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { first, second }));
            }

            [Test]
            public void 同じ項目を同じpriorityに追加する_重複した登録を保持する()
            {
                var item = new LifecycleEvent("duplicate");
                var composite = CreateComposite((item, 10));

                composite.AddItem(item, 10);

                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { item, item }));
            }

            [Test]
            public void 同じ項目を異なるpriorityに追加する_両方のグループに登録を保持する()
            {
                var item = new LifecycleEvent("shared");
                var composite = CreateComposite((item, 10));

                composite.AddItem(item, 20);

                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { item }));
                Assert.That(composite.GetItems(20), Is.EqualTo(new[] { item }));
            }

            [Test]
            public void 項目がnull_nullをグループに登録する()
            {
                var composite = CreateComposite();

                composite.AddItem(null, 10);

                Assert.That(composite.GetItems(10), Is.EqualTo(new LifecycleEvent?[] { null }));
            }
        }

        public sealed class RemoveItem
        {
            [Test]
            public void 項目が未登録_登録を維持する()
            {
                var existing = new LifecycleEvent("existing");
                var composite = CreateComposite((existing, 10));

                Assert.That(() => composite.RemoveItem(new LifecycleEvent("missing")), Throws.Nothing);
                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { existing }));
            }

            [Test]
            public void 同じグループに重複登録がある_最初の一致だけを削除する()
            {
                var duplicate = new LifecycleEvent("duplicate");
                var other = new LifecycleEvent("other");
                var composite = CreateComposite((duplicate, 10), (other, 10), (duplicate, 10));

                composite.RemoveItem(duplicate);

                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { other, duplicate }));
            }

            [Test]
            public void 指定した項目がグループの最後の1件_priorityごと削除する()
            {
                var removed = new LifecycleEvent("removed");
                var remaining = new LifecycleEvent("remaining");
                var composite = CreateComposite((removed, 10), (remaining, 20));

                composite.RemoveItem(removed);

                Assert.That(composite.GetItems(10), Is.Empty);
                Assert.That(composite.FindNextPriority(null), Is.EqualTo(20));
            }

            [Test]
            public void 一致するすべてのグループに他の項目がある_各グループから一致する1件を削除する()
            {
                var shared = new LifecycleEvent("shared");
                var high = new LifecycleEvent("high");
                var low = new LifecycleEvent("low");
                var composite = CreateComposite((shared, 20), (high, 20), (shared, 10), (low, 10));

                composite.RemoveItem(shared);

                Assert.That(composite.GetItems(20), Is.EqualTo(new[] { high }));
                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { low }));
            }

            [Test]
            public void 一致するグループが途中で空になる_残りのグループの一致を保持する()
            {
                var shared = new LifecycleEvent("shared");
                var high = new LifecycleEvent("high");
                var low = new LifecycleEvent("low");
                var composite = CreateComposite(
                    (shared, 30), (high, 30), (shared, 20), (shared, 10), (low, 10));

                composite.RemoveItem(shared);

                Assert.That(composite.GetItems(30), Is.EqualTo(new[] { high }));
                Assert.That(composite.GetItems(20), Is.Empty);
                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { shared, low }));
                Assert.That(composite.FindNextPriority(10), Is.EqualTo(30));
            }

            [Test]
            public void nullが登録されている_nullの登録を削除する()
            {
                var remaining = new LifecycleEvent("remaining");
                var composite = CreateComposite((null, 10), (remaining, 10));

                composite.RemoveItem(null);

                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { remaining }));
            }
        }

        public sealed class GetItems
        {
            [Test]
            public void 登録が空_空の列挙を返す()
            {
                var composite = CreateComposite();

                Assert.That(composite.GetItems(10), Is.Empty);
            }

            [Test]
            public void 指定priorityが未登録_後からそのpriorityに追加しても取得済みの列挙は空のまま()
            {
                var existing = new LifecycleEvent("existing");
                var added = new LifecycleEvent("added");
                var composite = CreateComposite((existing, 20));

                var items = composite.GetItems(10);
                Assert.That(items, Is.Empty);

                composite.AddItem(added, 10);

                Assert.That(items, Is.Empty);
                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { added }));
            }

            [Test]
            public void 指定priorityが登録済み_登録順に並び取得後の追加と削除も反映する()
            {
                var first = new LifecycleEvent("first");
                var second = new LifecycleEvent("second");
                var added = new LifecycleEvent("added");
                var composite = CreateComposite((first, 10), (second, 10));

                var items = composite.GetItems(10);
                Assert.That(items, Is.EqualTo(new[] { first, second }));

                composite.AddItem(added, 10);
                composite.RemoveItem(first);

                Assert.That(items, Is.EqualTo(new[] { second, added }));
            }
        }

        public sealed class FindNextPriority
        {
            [Test]
            public void 登録が空で指定priorityがnull_ArgumentOutOfRangeExceptionを投げる()
            {
                var composite = CreateComposite();

                Assert.That(() => composite.FindNextPriority(null), Throws.TypeOf<ArgumentOutOfRangeException>());
            }

            [Test]
            public void 登録が空でpriorityを指定する_InvalidOperationExceptionを投げる()
            {
                var composite = CreateComposite();

                Assert.That(() => composite.FindNextPriority(10), Throws.InvalidOperationException);
            }

            [Test]
            public void 登録があり指定priorityがnull_最小のpriorityを返す()
            {
                var composite = CreateComposite(
                    (new LifecycleEvent("high"), 20), (new LifecycleEvent("low"), -5));

                Assert.That(composite.FindNextPriority(null), Is.EqualTo(-5));
            }

            [Test]
            public void 指定priorityより大きい登録がある_次に大きいpriorityを返す()
            {
                var composite = CreateComposite(
                    (new LifecycleEvent("high"), 20),
                    (new LifecycleEvent("low"), -5),
                    (new LifecycleEvent("middle"), 0));

                Assert.That(composite.FindNextPriority(-5), Is.EqualTo(0));
            }

            [Test]
            public void 最大のpriorityを指定する_nullを返す()
            {
                var composite = CreateComposite(
                    (new LifecycleEvent("high"), 20), (new LifecycleEvent("low"), -5));

                Assert.That(composite.FindNextPriority(20), Is.Null);
            }

            [TestCase(-10)]
            [TestCase(0)]
            [TestCase(30)]
            public void 指定priorityが未登録_InvalidOperationExceptionを投げる(int priority)
            {
                var composite = CreateComposite(
                    (new LifecycleEvent("high"), 20), (new LifecycleEvent("low"), -5));

                Assert.That(() => composite.FindNextPriority(priority), Throws.InvalidOperationException);
            }
        }

        public sealed class ExecuteLifecycleEventsSequentiallyWithAction
        {
            [Test]
            public void priorityを降順に登録する_priorityの初回登録順でグループを実行する()
            {
                var firstHigh = new LifecycleEvent("first high");
                var secondHigh = new LifecycleEvent("second high");
                var low = new LifecycleEvent("low");
                var composite = CreateComposite((firstHigh, 20), (low, -5), (secondHigh, 20), (firstHigh, 20));
                var executed = new List<LifecycleEvent?>();

                composite.ExecuteLifecycleEventsSequentially(executed.Add);

                Assert.That(executed, Is.EqualTo(new[] { firstHigh, secondHigh, firstHigh, low }));
            }

            [Test]
            public void 登録が空_コールバックを呼ばずに終了する()
            {
                var composite = CreateComposite();
                var executed = new List<LifecycleEvent?>();

                composite.ExecuteLifecycleEventsSequentially(executed.Add);

                Assert.That(executed, Is.Empty);
            }

            [Test]
            public void 登録が空でコールバックがnull_例外なく終了する()
            {
                var composite = CreateComposite();

                Assert.That(() => composite.ExecuteLifecycleEventsSequentially((Action<LifecycleEvent?>)null!),
                    Throws.Nothing);
            }

            [Test]
            public void 登録がありコールバックがnull_NullReferenceExceptionを投げる()
            {
                var composite = CreateComposite((new LifecycleEvent("first"), 10));

                Assert.That(() => composite.ExecuteLifecycleEventsSequentially((Action<LifecycleEvent?>)null!),
                    Throws.TypeOf<NullReferenceException>());
            }

            [Test]
            public void コールバックが例外を投げる_その場で例外を伝播して後続の項目を実行しない()
            {
                var first = new LifecycleEvent("first");
                var next = new LifecycleEvent("next");
                var composite = CreateComposite((first, 10), (next, 10));
                var executed = new List<LifecycleEvent?>();
                var expectedException = new ApplicationException("action callback failed");

                Action<LifecycleEvent?> execute = item =>
                {
                    executed.Add(item);
                    throw expectedException;
                };

                var exception = Assert.Throws<ApplicationException>(
                    () => composite.ExecuteLifecycleEventsSequentially(execute));

                Assert.That(exception, Is.SameAs(expectedException));
                Assert.That(executed, Is.EqualTo(new[] { first }));
            }

            [Test]
            public void コールバックから同じpriorityに追加する_登録が残りグループの途中で実行を中断する()
            {
                var first = new LifecycleEvent("first");
                var second = new LifecycleEvent("second");
                var added = new LifecycleEvent("added");
                var composite = CreateComposite((first, 10), (second, 10));
                var executed = new List<LifecycleEvent?>();

                Assert.That(() => composite.ExecuteLifecycleEventsSequentially(item =>
                {
                    executed.Add(item);
                    composite.AddItem(added, 10);
                }), Throws.InvalidOperationException);

                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { first, second, added }));
                Assert.That(executed, Is.EqualTo(new[] { first }));
            }

            [Test]
            public void コールバックから新しいpriorityに追加する_登録が残り現在のグループの完了後に実行を中断する()
            {
                var first = new LifecycleEvent("first");
                var second = new LifecycleEvent("second");
                var added = new LifecycleEvent("added");
                var composite = CreateComposite((first, 10), (second, 10));
                var executed = new List<LifecycleEvent?>();

                Assert.That(() => composite.ExecuteLifecycleEventsSequentially(item =>
                {
                    executed.Add(item);
                    if (item == first)
                        composite.AddItem(added, 20);
                }), Throws.InvalidOperationException);

                Assert.That(composite.GetItems(20), Is.EqualTo(new[] { added }));
                Assert.That(executed, Is.EqualTo(new[] { first, second }));
            }

            [Test]
            public void コールバックから現在のグループの項目を削除する_削除が残り残りの項目を実行しない()
            {
                var first = new LifecycleEvent("first");
                var removed = new LifecycleEvent("removed");
                var composite = CreateComposite((first, 10), (removed, 10));
                var executed = new List<LifecycleEvent?>();

                Assert.That(() => composite.ExecuteLifecycleEventsSequentially(item =>
                {
                    executed.Add(item);
                    composite.RemoveItem(removed);
                }), Throws.InvalidOperationException);

                Assert.That(executed, Is.EqualTo(new[] { first }));
                Assert.That(composite.GetItems(10), Is.EqualTo(new[] { first }));
            }
        }

        public sealed class ExecuteLifecycleEventsSequentiallyWithCoroutine
        {
            [Test]
            public void 登録が空_最初のMoveNextでArgumentOutOfRangeExceptionを投げる()
            {
                var composite = CreateComposite();
                Func<LifecycleEvent?, IEnumerator> execute = _ => throw new AssertionException("Unexpected callback.");

                var execution = composite.ExecuteLifecycleEventsSequentially(execute);

                Assert.That(() => execution.MoveNext(), Throws.TypeOf<ArgumentOutOfRangeException>());
            }
        }

        public sealed class ExecuteLifecycleEventsSequentiallyWithTask
        {
            [Test]
            public async Task 同じpriorityに未完了のTaskがある_全員の完了を待ってから次のpriorityに進む()
            {
                var firstLow = new LifecycleEvent("first low");
                var secondLow = new LifecycleEvent("second low");
                var high = new LifecycleEvent("high");
                var composite = CreateComposite((high, 20), (firstLow, -5), (secondLow, -5));
                var firstCompletion = new TaskCompletionSource<bool>();
                var secondCompletion = new TaskCompletionSource<bool>();
                var called = new List<LifecycleEvent?>();

                Task Execute(LifecycleEvent? item)
                {
                    called.Add(item);
                    if (item == firstLow)
                        return firstCompletion.Task;
                    if (item == secondLow)
                        return secondCompletion.Task;
                    return Task.CompletedTask;
                }

                var execution = composite.ExecuteLifecycleEventsSequentially(Execute);
                Assert.That(called, Is.EqualTo(new[] { firstLow, secondLow }));
                Assert.That(execution.IsCompleted, Is.False);

                firstCompletion.SetResult(true);
                await Task.Yield();
                Assert.That(called, Is.EqualTo(new[] { firstLow, secondLow }));
                Assert.That(execution.IsCompleted, Is.False);

                secondCompletion.SetResult(true);
                await WaitForCompletion(execution);
                await execution;

                Assert.That(called, Is.EqualTo(new[] { firstLow, secondLow, high }));
            }

            [Test]
            public void 登録が空_ArgumentOutOfRangeExceptionで即座に失敗したTaskを返す()
            {
                var composite = CreateComposite();
                Func<LifecycleEvent?, Task> execute = _ => throw new AssertionException("Unexpected callback.");

                var execution = composite.ExecuteLifecycleEventsSequentially(execute);

                Assert.That(execution.IsFaulted, Is.True);
                Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await execution);
            }

            [Test]
            public void コールバック自体が例外を投げる_後続の項目を呼ばず同じ例外で失敗したTaskを返す()
            {
                var first = new LifecycleEvent("first");
                var next = new LifecycleEvent("next");
                var composite = CreateComposite((first, 10), (next, 10));
                var called = new List<LifecycleEvent?>();
                var expectedException = new ApplicationException("task callback failed");
                Func<LifecycleEvent?, Task> execute = item =>
                {
                    called.Add(item);
                    throw expectedException;
                };

                var execution = composite.ExecuteLifecycleEventsSequentially(execute);

                Assert.That(execution.IsFaulted, Is.True);
                var exception = Assert.ThrowsAsync<ApplicationException>(async () => await execution);
                Assert.That(exception, Is.SameAs(expectedException));
                Assert.That(called, Is.EqualTo(new[] { first }));
            }

            [Test]
            public async Task 子Taskが例外で失敗する_同じpriorityの完了を待って元の例外を伝播する()
            {
                var failing = new LifecycleEvent("failing");
                var pending = new LifecycleEvent("pending");
                var next = new LifecycleEvent("next");
                var composite = CreateComposite((next, 20), (failing, 10), (pending, 10));
                var pendingCompletion = new TaskCompletionSource<bool>();
                var expectedException = new ApplicationException("composite task failed");
                var called = new List<LifecycleEvent?>();

                Task Execute(LifecycleEvent? item)
                {
                    called.Add(item);
                    return item == failing ? Task.FromException(expectedException) : pendingCompletion.Task;
                }

                var execution = composite.ExecuteLifecycleEventsSequentially(Execute);

                Assert.That(called, Is.EqualTo(new[] { failing, pending }));
                Assert.That(execution.IsCompleted, Is.False);

                pendingCompletion.SetResult(true);
                await WaitForCompletion(execution);

                Assert.That(execution.IsFaulted, Is.True);
                var exception = Assert.ThrowsAsync<ApplicationException>(async () => await execution);
                Assert.That(exception, Is.SameAs(expectedException));
                Assert.That(called, Is.EqualTo(new[] { failing, pending }));
            }

            [Test]
            public void 登録がありコールバックがnull_ArgumentNullExceptionで失敗したTaskを返す()
            {
                var composite = CreateComposite((new LifecycleEvent("first"), 10));

                var execution = composite.ExecuteLifecycleEventsSequentially((Func<LifecycleEvent?, Task>)null!);

                Assert.That(execution.IsFaulted, Is.True);
                Assert.ThrowsAsync<ArgumentNullException>(async () => await execution);
            }

            [Test]
            public void コールバックがnullを返す_グループ全員を呼んでからArgumentExceptionでTaskが失敗する()
            {
                var first = new LifecycleEvent("first");
                var second = new LifecycleEvent("second");
                var next = new LifecycleEvent("next");
                var composite = CreateComposite((first, 10), (second, 10), (next, 20));
                var called = new List<LifecycleEvent?>();

                Task Execute(LifecycleEvent? item)
                {
                    called.Add(item);
                    return item == first ? null! : Task.CompletedTask;
                }

                var execution = composite.ExecuteLifecycleEventsSequentially(Execute);

                Assert.That(execution.IsFaulted, Is.True);
                Assert.ThrowsAsync<ArgumentException>(async () => await execution);
                Assert.That(called, Is.EqualTo(new[] { first, second }));
            }

            [Test]
            public async Task グループの待機中に登録を変更する_現在より大きいpriorityの変更を次の探索に反映する()
            {
                var running = new LifecycleEvent("running");
                var removed = new LifecycleEvent("removed");
                var addedLow = new LifecycleEvent("added low");
                var addedCurrent = new LifecycleEvent("added current");
                var addedHigh = new LifecycleEvent("added high");
                var composite = CreateComposite((running, 10), (removed, 20));
                var runningCompletion = new TaskCompletionSource<bool>();
                var called = new List<LifecycleEvent?>();

                Task Execute(LifecycleEvent? item)
                {
                    called.Add(item);
                    return item == running ? runningCompletion.Task : Task.CompletedTask;
                }

                var execution = composite.ExecuteLifecycleEventsSequentially(Execute);
                Assert.That(execution.IsCompleted, Is.False);
                Assert.That(called, Is.EqualTo(new[] { running }));

                composite.AddItem(addedLow, 0);
                composite.AddItem(addedCurrent, 10);
                composite.AddItem(addedHigh, 30);
                composite.RemoveItem(removed);
                runningCompletion.SetResult(true);
                await WaitForCompletion(execution);
                await execution;

                Assert.That(called, Is.EqualTo(new[] { running, addedHigh }));
            }

            [Test]
            public async Task 待機中に現在のpriorityの最後の項目を削除する_子Taskの完了後にInvalidOperationExceptionで失敗する()
            {
                var running = new LifecycleEvent("running");
                var next = new LifecycleEvent("next");
                var composite = CreateComposite((running, 10), (next, 20));
                var runningCompletion = new TaskCompletionSource<bool>();
                var called = new List<LifecycleEvent?>();

                Task Execute(LifecycleEvent? item)
                {
                    called.Add(item);
                    return runningCompletion.Task;
                }

                var execution = composite.ExecuteLifecycleEventsSequentially(Execute);

                composite.RemoveItem(running);
                Assert.That(execution.IsCompleted, Is.False);
                runningCompletion.SetResult(true);
                await WaitForCompletion(execution);

                Assert.That(execution.IsFaulted, Is.True);
                Assert.ThrowsAsync<InvalidOperationException>(async () => await execution);
                Assert.That(called, Is.EqualTo(new[] { running }));
            }

            private static async Task WaitForCompletion(Task execution)
            {
                var completed = await Task.WhenAny(execution, Task.Delay(TimeSpan.FromSeconds(5)));
                if (completed != execution)
                    throw new TimeoutException("Lifecycle execution did not complete within five seconds.");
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
