#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace UnityScreenNavigator.Tests.EditMode.Foundation.Awaitable
{
    public sealed class AwaitableExtensionsTest
    {
        public sealed class WhenAll
        {
            [Test]
            public void 配列がnull_ArgumentNullExceptionを投げる()
            {
                Assert.That(
                    () => AwaitableExtensions.WhenAll(null!),
                    Throws.ArgumentNullException);
            }

            [Test]
            public void 要素にnullを含む_ArgumentExceptionを投げる()
            {
                var completionSource = new AwaitableCompletionSource();
                completionSource.SetResult();

                Assert.That(
                    () => AwaitableExtensions.WhenAll(completionSource.Awaitable, null!),
                    Throws.ArgumentException);
            }

            [Test]
            public void 同一インスタンスが重複している_ArgumentExceptionを投げる()
            {
                var completionSource = new AwaitableCompletionSource();
                var duplicatedAwaitable = completionSource.Awaitable;

                Assert.That(
                    () => AwaitableExtensions.WhenAll(duplicatedAwaitable, duplicatedAwaitable),
                    Throws.ArgumentException);
            }

            [Test]
            public async Task 空配列_即座に完了する()
            {
                var combinedTask = AwaitableExtensions.WhenAll().AsTask();

                await combinedTask;

                Assert.That(combinedTask.IsCompletedSuccessfully, Is.True);
            }

            [Test]
            public async Task 複数のAwaitableが非同期に完了する_すべて完了してから返る()
            {
                var firstCompletionSource = new AwaitableCompletionSource();
                var secondCompletionSource = new AwaitableCompletionSource();
                var thirdCompletionSource = new AwaitableCompletionSource();
                var inputAwaitables = new[]
                {
                    firstCompletionSource.Awaitable,
                    WaitAsync(secondCompletionSource.Awaitable),
                    thirdCompletionSource.Awaitable,
                };

                var combinedTask = AwaitableExtensions.WhenAll(inputAwaitables).AsTask();
                inputAwaitables[0] = null!;

                firstCompletionSource.SetResult();
                secondCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(combinedTask.IsCompleted, Is.False);

                thirdCompletionSource.SetResult();
                await combinedTask;
                Assert.That(combinedTask.IsCompletedSuccessfully, Is.True);
            }

            [Test]
            public async Task 単一の要素が例外で失敗する_他の完了を待ってから同じ例外を再スローする()
            {
                var failingCompletionSource = new AwaitableCompletionSource();
                var pendingCompletionSource = new AwaitableCompletionSource();
                var expectedException = new InvalidOperationException("step1-single-fault");

                var combinedTask = AwaitableExtensions.WhenAll(
                    failingCompletionSource.Awaitable,
                    pendingCompletionSource.Awaitable).AsTask();

                failingCompletionSource.SetException(expectedException);
                await Task.Yield();
                Assert.That(combinedTask.IsCompleted, Is.False);

                pendingCompletionSource.SetResult();

                Exception? caughtException = null;
                try
                {
                    await combinedTask;
                }
                catch (Exception exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
            }

            [Test]
            public async Task 複数件が例外で失敗する_すべて完了してからAggregateExceptionを投げる()
            {
                var firstCompletionSource = new AwaitableCompletionSource();
                var secondCompletionSource = new AwaitableCompletionSource();
                var thirdCompletionSource = new AwaitableCompletionSource();
                var firstException = new InvalidOperationException("first-fault");
                var secondException = new ArgumentOutOfRangeException("second-fault");

                var combinedTask = AwaitableExtensions.WhenAll(
                    firstCompletionSource.Awaitable,
                    secondCompletionSource.Awaitable,
                    thirdCompletionSource.Awaitable).AsTask();

                firstCompletionSource.SetException(firstException);
                secondCompletionSource.SetException(secondException);
                await Task.Yield();
                Assert.That(combinedTask.IsCompleted, Is.False);

                thirdCompletionSource.SetResult();

                AggregateException? caughtException = null;
                try
                {
                    await combinedTask;
                }
                catch (AggregateException exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.Not.Null);
                Assert.That(caughtException!.InnerExceptions, Is.EquivalentTo(new Exception[] { firstException, secondException }));
            }

            [Test]
            public async Task 例外とキャンセルが混在する_キャンセルより例外を優先して再スローする()
            {
                var canceledCompletionSource = new AwaitableCompletionSource();
                var failingCompletionSource = new AwaitableCompletionSource();
                var expectedException = new InvalidOperationException("fault-over-cancel");

                var combinedTask = AwaitableExtensions.WhenAll(
                    canceledCompletionSource.Awaitable,
                    failingCompletionSource.Awaitable).AsTask();

                canceledCompletionSource.SetCanceled();
                await Task.Yield();
                Assert.That(combinedTask.IsCompleted, Is.False);

                failingCompletionSource.SetException(expectedException);

                Exception? caughtException = null;
                try
                {
                    await combinedTask;
                }
                catch (Exception exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
            }

            [Test]
            public async Task 複数件がキャンセルされる_すべて完了してからOperationCanceledExceptionを再スローする()
            {
                var firstCompletionSource = new AwaitableCompletionSource();
                var secondCompletionSource = new AwaitableCompletionSource();

                var combinedTask = AwaitableExtensions.WhenAll(
                    firstCompletionSource.Awaitable,
                    secondCompletionSource.Awaitable).AsTask();

                firstCompletionSource.SetCanceled();
                await Task.Yield();
                Assert.That(combinedTask.IsCompleted, Is.False);

                secondCompletionSource.SetCanceled();

                Exception? caughtException = null;
                try
                {
                    await combinedTask;
                }
                catch (Exception exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.InstanceOf<OperationCanceledException>());
                Assert.That(caughtException, Is.Not.InstanceOf<AggregateException>());
            }
        }

        public sealed class Forget
        {
            [Test]
            public void Awaitableがnull_ArgumentNullExceptionを投げる()
            {
                UnityEngine.Awaitable nullAwaitable = null!;

                Assert.That(
                    () => nullAwaitable.Forget(),
                    Throws.ArgumentNullException);
            }

            [Test]
            public void AwaitableTがnull_ArgumentNullExceptionを投げる()
            {
                UnityEngine.Awaitable<int> nullAwaitable = null!;

                Assert.That(
                    () => nullAwaitable.Forget(),
                    Throws.ArgumentNullException);
            }

            [Test]
            public async Task 正常完了する_例外通知なしで完了する()
            {
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();
                var observedExceptions = new List<Exception>();

                WaitAsync(voidCompletionSource.Awaitable).Forget(observedExceptions.Add);
                WaitAsync(valueCompletionSource.Awaitable).Forget(observedExceptions.Add);

                voidCompletionSource.SetResult();
                valueCompletionSource.SetResult(42);
                await Task.Yield();

                Assert.That(observedExceptions, Is.Empty);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task キャンセルされる_例外通知もログ出力もしない()
            {
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();
                var observedExceptions = new List<Exception>();

                voidCompletionSource.Awaitable.Forget(observedExceptions.Add);
                valueCompletionSource.Awaitable.Forget(observedExceptions.Add);

                voidCompletionSource.SetCanceled();
                valueCompletionSource.SetCanceled();
                await Task.Yield();

                Assert.That(observedExceptions, Is.Empty);
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 例外で失敗しコールバックあり_コールバックに例外を渡しログ出力しない()
            {
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();
                var voidException = new InvalidOperationException("forget-void-callback");
                var valueException = new InvalidOperationException("forget-value-callback");
                var voidObserved = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
                var valueObserved = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

                voidCompletionSource.Awaitable.Forget(exception => voidObserved.SetResult(exception));
                valueCompletionSource.Awaitable.Forget(exception => valueObserved.SetResult(exception));

                voidCompletionSource.SetException(voidException);
                valueCompletionSource.SetException(valueException);

                Assert.That(await voidObserved.Task, Is.SameAs(voidException));
                Assert.That(await valueObserved.Task, Is.SameAs(valueException));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 例外で失敗しコールバックなし_DebugLogExceptionで出力する()
            {
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: forget-void-log");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: forget-value-log");

                voidCompletionSource.Awaitable.Forget();
                valueCompletionSource.Awaitable.Forget();

                voidCompletionSource.SetException(new InvalidOperationException("forget-void-log"));
                valueCompletionSource.SetException(new InvalidOperationException("forget-value-log"));
                await Task.Yield();
            }

            [Test]
            public async Task 例外コールバック自身が例外を投げる_その例外をDebugLogExceptionで出力する()
            {
                var completionSource = new AwaitableCompletionSource();

                LogAssert.Expect(LogType.Exception, "ApplicationException: callback-failure");

                completionSource.Awaitable.Forget(_ => throw new ApplicationException("callback-failure"));
                completionSource.SetException(new InvalidOperationException("original-failure"));
                await Task.Yield();
            }
        }

        public sealed class AsTask
        {
            [Test]
            public void Awaitableがnull_ArgumentNullExceptionを投げる()
            {
                UnityEngine.Awaitable nullAwaitable = null!;

                Assert.That(
                    () => nullAwaitable.AsTask(),
                    Throws.ArgumentNullException);
            }

            [Test]
            public void AwaitableTがnull_ArgumentNullExceptionを投げる()
            {
                UnityEngine.Awaitable<int> nullAwaitable = null!;

                Assert.That(
                    () => nullAwaitable.AsTask(),
                    Throws.ArgumentNullException);
            }

            [Test]
            public async Task 正常完了する_複数回awaitでき同じ結果を得られる()
            {
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();

                var bridgedVoidTask = WaitAsync(voidCompletionSource.Awaitable).AsTask();
                var bridgedValueTask = WaitAsync(valueCompletionSource.Awaitable).AsTask();

                voidCompletionSource.SetResult();
                valueCompletionSource.SetResult(123);

                await bridgedVoidTask;
                await bridgedVoidTask;
                var firstValue = await bridgedValueTask;
                var secondValue = await bridgedValueTask;

                Assert.That(bridgedVoidTask.IsCompletedSuccessfully, Is.True);
                Assert.That(firstValue, Is.EqualTo(123));
                Assert.That(secondValue, Is.EqualTo(123));
            }

            [Test]
            public async Task 例外で失敗する_元の例外を伝播する()
            {
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();
                var expectedVoidException = new InvalidOperationException("astask-void-fault");
                var expectedValueException = new InvalidOperationException("astask-value-fault");

                var bridgedVoidTask = voidCompletionSource.Awaitable.AsTask();
                var bridgedValueTask = valueCompletionSource.Awaitable.AsTask();

                voidCompletionSource.SetException(expectedVoidException);
                valueCompletionSource.SetException(expectedValueException);

                Exception? caughtVoidException = null;
                try
                {
                    await bridgedVoidTask;
                }
                catch (Exception exception)
                {
                    caughtVoidException = exception;
                }

                Exception? caughtValueException = null;
                try
                {
                    await bridgedValueTask;
                }
                catch (Exception exception)
                {
                    caughtValueException = exception;
                }

                Assert.That(caughtVoidException, Is.SameAs(expectedVoidException));
                Assert.That(caughtValueException, Is.SameAs(expectedValueException));
            }

            [Test]
            public async Task キャンセルされる_キャンセル状態になりOperationCanceledExceptionを伝播する()
            {
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();

                var bridgedVoidTask = voidCompletionSource.Awaitable.AsTask();
                var bridgedValueTask = valueCompletionSource.Awaitable.AsTask();

                voidCompletionSource.SetCanceled();
                valueCompletionSource.SetCanceled();

                Exception? caughtVoidException = null;
                try
                {
                    await bridgedVoidTask;
                }
                catch (Exception exception)
                {
                    caughtVoidException = exception;
                }

                Exception? caughtValueException = null;
                try
                {
                    await bridgedValueTask;
                }
                catch (Exception exception)
                {
                    caughtValueException = exception;
                }

                Assert.That(bridgedVoidTask.IsCanceled, Is.True);
                Assert.That(bridgedValueTask.IsCanceled, Is.True);
                Assert.That(caughtVoidException, Is.InstanceOf<OperationCanceledException>());
                Assert.That(caughtValueException, Is.InstanceOf<OperationCanceledException>());
            }
        }

        private static async UnityEngine.Awaitable WaitAsync(UnityEngine.Awaitable innerAwaitable)
        {
            await innerAwaitable;
        }

        private static async UnityEngine.Awaitable<T> WaitAsync<T>(UnityEngine.Awaitable<T> innerAwaitable)
        {
            return await innerAwaitable;
        }
    }
}
