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

        public sealed class CombineExceptions
        {
            [Test]
            public void AggregateExceptionが1件_平坦化せず同じ例外を返す()
            {
                var expectedException = new AggregateException(new AggregateException(new InvalidOperationException()));

                var exception = AwaitableExtensions.CombineExceptions(new[] { expectedException });

                Assert.That(exception, Is.SameAs(expectedException));
            }

            private static IEnumerable<TestCaseData> CancellationCases()
            {
                var cancellation = new OperationCanceledException();
                var firstCancellation = new TaskCanceledException();

                yield return new TestCaseData(new[] { cancellation }, cancellation).SetName($"{nameof(キャンセルだけがある_入力順で最初のキャンセルを返す)}(Single)");
                yield return new TestCaseData(new[] { firstCancellation, cancellation }, firstCancellation)
                    .SetName($"{nameof(キャンセルだけがある_入力順で最初のキャンセルを返す)}(Multiple)");
            }

            [TestCaseSource(nameof(CancellationCases))]
            public void キャンセルだけがある_入力順で最初のキャンセルを返す(
                OperationCanceledException[] cancellations, OperationCanceledException expectedCancellation)
            {
                var exception = AwaitableExtensions.CombineExceptions(cancellations);

                Assert.That(exception, Is.SameAs(expectedCancellation));
            }

            private static IEnumerable<TestCaseData> ExceptionAggregationCases()
            {
                var firstException = new InvalidOperationException();
                var nestedException = new AggregateException(new InvalidOperationException());
                var lastException = new ArgumentException();
                var cancellation = new TaskCanceledException();

                yield return new TestCaseData(
                        new Exception[] { firstException, nestedException, lastException },
                        new Exception[] { firstException, nestedException, lastException })
                    .SetName($"{nameof(通常例外が複数件_通常例外を入力順に集約する)}(NestedAggregate)");
                yield return new TestCaseData(
                        new Exception[] { firstException, cancellation, lastException },
                        new Exception[] { firstException, lastException })
                    .SetName($"{nameof(通常例外が複数件_通常例外を入力順に集約する)}(WithCancellation)");
            }

            [TestCaseSource(nameof(ExceptionAggregationCases))]
            public void 通常例外が複数件_通常例外を入力順に集約する(
                Exception[] exceptions, Exception[] expectedExceptions)
            {
                var aggregateException = AwaitableExtensions.CombineExceptions(exceptions) as AggregateException;

                Assert.That(aggregateException?.InnerExceptions, Is.EqualTo(expectedExceptions));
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
            public async Task 正常完了する_ログ出力しない()
            {
                var completionSource = new AwaitableCompletionSource();

                completionSource.Awaitable.Forget();
                completionSource.SetResult();
                await Task.Yield();

                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task キャンセルされる_ログ出力しない()
            {
                var completionSource = new AwaitableCompletionSource();

                completionSource.Awaitable.Forget();
                completionSource.SetCanceled();
                await Task.Yield();

                LogAssert.NoUnexpectedReceived();
            }

            [Test]
            public async Task 例外で失敗する_DebugLogExceptionで出力する()
            {
                var completionSource = new AwaitableCompletionSource();

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: forget-void-log");

                completionSource.Awaitable.Forget();
                completionSource.SetException(new InvalidOperationException("forget-void-log"));
                await Task.Yield();
            }
        }

        public sealed class AsTask
        {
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
