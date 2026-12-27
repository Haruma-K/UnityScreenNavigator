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
                var combinedAwaitable = AwaitableExtensions.WhenAll();

                Assert.That(combinedAwaitable.IsCompleted, Is.True);
                await combinedAwaitable;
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

                firstCompletionSource.SetResult();
                secondCompletionSource.SetResult();
                await Task.Yield();
                Assert.That(combinedTask.IsCompleted, Is.False);

                thirdCompletionSource.SetResult();
                await combinedTask;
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
            public async Task 複数の例外とキャンセルが混在する_通常例外だけを入力順に集約する()
            {
                var firstCompletionSource = new AwaitableCompletionSource();
                var secondCompletionSource = new AwaitableCompletionSource();
                var canceledCompletionSource = new AwaitableCompletionSource();
                var firstException = new InvalidOperationException("mixed-first-fault");
                var secondException = new ArgumentOutOfRangeException("mixed-second-fault");

                var combinedAwaitable = AwaitableExtensions.WhenAll(
                    firstCompletionSource.Awaitable,
                    secondCompletionSource.Awaitable,
                    canceledCompletionSource.Awaitable);

                canceledCompletionSource.SetCanceled();
                secondCompletionSource.SetException(secondException);
                firstCompletionSource.SetException(firstException);

                AggregateException? caughtException = null;
                try
                {
                    await combinedAwaitable;
                }
                catch (AggregateException exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException?.InnerExceptions, Is.EqualTo(new Exception[] { firstException, secondException }));
            }

            [Test]
            public async Task 複数件がキャンセルされる_すべて完了してからOperationCanceledExceptionを再スローする()
            {
                var firstCompletionSource = new AwaitableCompletionSource();
                var secondCompletionSource = new AwaitableCompletionSource();
                using var firstCancellationSource = new CancellationTokenSource();
                using var secondCancellationSource = new CancellationTokenSource();
                var firstCancellation = new OperationCanceledException(firstCancellationSource.Token);
                var secondCancellation = new OperationCanceledException(secondCancellationSource.Token);

                var combinedAwaitable = AwaitableExtensions.WhenAll(
                    firstCompletionSource.Awaitable,
                    secondCompletionSource.Awaitable);

                secondCompletionSource.SetException(secondCancellation);
                await Task.Yield();
                Assert.That(combinedAwaitable.IsCompleted, Is.False);

                firstCompletionSource.SetException(firstCancellation);

                Exception? caughtException = null;
                try
                {
                    await combinedAwaitable;
                }
                catch (Exception exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(firstCancellation));
            }
        }

        public sealed class LogExceptionsAndRethrow
        {
            [Test]
            public async Task 処理が正常終了する_処理の結果を返す()
            {
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();
                var voidOperation = voidCompletionSource.Awaitable.LogExceptionsAndRethrow();
                var valueOperation = valueCompletionSource.Awaitable.LogExceptionsAndRethrow();

                voidCompletionSource.SetResult();
                valueCompletionSource.SetResult(42);

                await voidOperation;
                Assert.That(await valueOperation, Is.EqualTo(42));
            }

            [Test]
            public async Task 処理が例外で失敗する_例外をログに出して同じ例外を再スローする()
            {
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();
                var expectedVoidException = new InvalidOperationException("rethrow-void-failure");
                var expectedValueException = new InvalidOperationException("rethrow-value-failure");
                var voidTask = voidCompletionSource.Awaitable.LogExceptionsAndRethrow().AsTask();
                var valueTask = valueCompletionSource.Awaitable.LogExceptionsAndRethrow().AsTask();

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: rethrow-void-failure");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: rethrow-value-failure");
                voidCompletionSource.SetException(expectedVoidException);
                valueCompletionSource.SetException(expectedValueException);
                await Task.WhenAny(voidTask);
                await Task.WhenAny(valueTask);

                Assert.That(voidTask.Exception?.InnerException, Is.SameAs(expectedVoidException));
                Assert.That(valueTask.Exception?.InnerException, Is.SameAs(expectedValueException));
            }
        }

        public sealed class LogContainerOperationExceptionsAndRethrow
        {
            [Test]
            public async Task 処理が正常終了する_正常に完了する()
            {
                var completionSource = new AwaitableCompletionSource();
                var operation = completionSource.Awaitable.LogContainerOperationExceptionsAndRethrow(() => false);

                completionSource.SetResult();

                await operation;
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task コンテナ破棄後に通常例外で失敗する_ログに出して再スローする()
            {
                var completionSource = new AwaitableCompletionSource();
                var expectedException = new InvalidOperationException("container-operation-failed");
                var operation = completionSource.Awaitable.LogContainerOperationExceptionsAndRethrow(() => true);

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: container-operation-failed");
                completionSource.SetException(expectedException);

                Exception? caughtException = null;
                try
                {
                    await operation;
                }
                catch (InvalidOperationException exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
            }

            [Test]
            public async Task コンテナ破棄後にキャンセルされる_ログを出さず再スローする()
            {
                var completionSource = new AwaitableCompletionSource();
                var expectedException = new OperationCanceledException("container-destroyed");
                var isContainerDestroyed = false;
                var operation = completionSource.Awaitable
                    .LogContainerOperationExceptionsAndRethrow(() => isContainerDestroyed);

                isContainerDestroyed = true;
                completionSource.SetException(expectedException);

                Exception? caughtException = null;
                try
                {
                    await operation;
                }
                catch (OperationCanceledException exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task コンテナ破棄以外でキャンセルされる_ログに出して再スローする()
            {
                var completionSource = new AwaitableCompletionSource();
                var expectedException = new OperationCanceledException("container-operation-canceled");
                var operation = completionSource.Awaitable.LogContainerOperationExceptionsAndRethrow(() => false);

                LogAssert.Expect(LogType.Exception, "OperationCanceledException: container-operation-canceled");
                completionSource.SetException(expectedException);

                Exception? caughtException = null;
                try
                {
                    await operation;
                }
                catch (OperationCanceledException exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
            }

            [Test]
            public async Task 値を返す処理が正常終了する_処理の結果を返す()
            {
                var completionSource = new AwaitableCompletionSource<int>();
                var operation = completionSource.Awaitable.LogContainerOperationExceptionsAndRethrow(() => false);

                completionSource.SetResult(42);

                Assert.That(await operation, Is.EqualTo(42));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 値を返す処理がコンテナ破棄後に通常例外で失敗する_ログに出して再スローする()
            {
                var completionSource = new AwaitableCompletionSource<int>();
                var expectedException = new InvalidOperationException("container-operation-failed");
                var operation = completionSource.Awaitable.LogContainerOperationExceptionsAndRethrow(() => true);

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: container-operation-failed");
                completionSource.SetException(expectedException);

                Exception? caughtException = null;
                try
                {
                    await operation;
                }
                catch (InvalidOperationException exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
            }

            [Test]
            public async Task 値を返す処理がコンテナ破棄後にキャンセルされる_ログを出さず再スローする()
            {
                var completionSource = new AwaitableCompletionSource<int>();
                var expectedException = new OperationCanceledException("container-destroyed");
                var isContainerDestroyed = false;
                var operation = completionSource.Awaitable
                    .LogContainerOperationExceptionsAndRethrow(() => isContainerDestroyed);

                isContainerDestroyed = true;
                completionSource.SetException(expectedException);

                Exception? caughtException = null;
                try
                {
                    await operation;
                }
                catch (OperationCanceledException exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 値を返す処理がコンテナ破棄以外でキャンセルされる_ログに出して再スローする()
            {
                var completionSource = new AwaitableCompletionSource<int>();
                var expectedException = new OperationCanceledException("container-operation-canceled");
                var operation = completionSource.Awaitable.LogContainerOperationExceptionsAndRethrow(() => false);

                LogAssert.Expect(LogType.Exception, "OperationCanceledException: container-operation-canceled");
                completionSource.SetException(expectedException);

                Exception? caughtException = null;
                try
                {
                    await operation;
                }
                catch (OperationCanceledException exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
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

                var callbacksTask = Task.WhenAll(voidObserved.Task, valueObserved.Task);
                var completedTask = await Task.WhenAny(callbacksTask, Task.Delay(TimeSpan.FromSeconds(5)));
                Assert.That(completedTask, Is.SameAs(callbacksTask),
                    "Forget と Forget<T> の両方のコールバックが 5 秒以内に呼ばれませんでした。");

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
                var voidCompletionSource = new AwaitableCompletionSource();
                var valueCompletionSource = new AwaitableCompletionSource<int>();

                LogAssert.Expect(LogType.Exception, "ApplicationException: forget-void-callback-failure");
                LogAssert.Expect(LogType.Exception, "ApplicationException: forget-value-callback-failure");

                voidCompletionSource.Awaitable.Forget(_ => throw new ApplicationException("forget-void-callback-failure"));
                valueCompletionSource.Awaitable.Forget(_ => throw new ApplicationException("forget-value-callback-failure"));

                voidCompletionSource.SetException(new InvalidOperationException("forget-void-original-failure"));
                valueCompletionSource.SetException(new InvalidOperationException("forget-value-original-failure"));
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

                Assert.That(bridgedVoidTask.IsCompleted, Is.False);
                Assert.That(bridgedValueTask.IsCompleted, Is.False);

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
                using var voidCancellationSource = new CancellationTokenSource();
                using var valueCancellationSource = new CancellationTokenSource();
                var voidCancellationToken = voidCancellationSource.Token;
                var valueCancellationToken = valueCancellationSource.Token;

                var bridgedVoidTask = voidCompletionSource.Awaitable.AsTask();
                var bridgedValueTask = valueCompletionSource.Awaitable.AsTask();

                voidCompletionSource.SetException(new OperationCanceledException(voidCancellationToken));
                valueCompletionSource.SetException(new OperationCanceledException(valueCancellationToken));

                OperationCanceledException? caughtVoidException = null;
                try
                {
                    await bridgedVoidTask;
                }
                catch (OperationCanceledException exception)
                {
                    caughtVoidException = exception;
                }

                OperationCanceledException? caughtValueException = null;
                try
                {
                    await bridgedValueTask;
                }
                catch (OperationCanceledException exception)
                {
                    caughtValueException = exception;
                }

                Assert.That(bridgedVoidTask.IsCanceled, Is.True);
                Assert.That(bridgedValueTask.IsCanceled, Is.True);
                Assert.That(caughtVoidException?.CancellationToken, Is.EqualTo(voidCancellationToken));
                Assert.That(caughtValueException?.CancellationToken, Is.EqualTo(valueCancellationToken));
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
