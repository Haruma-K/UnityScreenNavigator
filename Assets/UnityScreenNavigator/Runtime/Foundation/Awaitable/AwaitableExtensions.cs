#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal static class AwaitableExtensions
    {
        // Each input must be a distinct, unconsumed Awaitable. The returned Awaitable is single-use too.
        internal static Awaitable WhenAll(params Awaitable[] awaitables)
        {
            if (awaitables == null)
                throw new ArgumentNullException(nameof(awaitables));

            var inputAwaitables = (Awaitable[])awaitables.Clone();
            var uniqueAwaitables = new HashSet<Awaitable>();
            for (var index = 0; index < inputAwaitables.Length; index++)
            {
                var awaitable = inputAwaitables[index];
                if (awaitable == null)
                    throw new ArgumentException($"The awaitable at index {index} is null.", nameof(awaitables));

                if (!uniqueAwaitables.Add(awaitable))
                    throw new ArgumentException($"The awaitable at index {index} is already in the input.", nameof(awaitables));
            }

            return WaitForAll(inputAwaitables);
        }

        /// <summary>
        ///     Unity discards exceptions if no one awaits the <see cref="Awaitable" />, so log them before rethrowing.
        ///     Expected cancellation, such as when a container is destroyed during a scene unload, is not logged.
        /// </summary>
        internal static async Awaitable LogContainerOperationExceptionsAndRethrow(
            this Awaitable operation, Func<bool> isCancellationExpected)
        {
            try
            {
                await operation;
            }
            catch (OperationCanceledException) when (isCancellationExpected())
            {
                throw;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                throw;
            }
        }

        /// <summary>
        ///     Unity discards exceptions if no one awaits the <see cref="Awaitable" />, so log them before rethrowing.
        ///     Cancellation due to container destruction is expected during normal scene unloads and is not logged.
        /// </summary>
        internal static async Awaitable<T> LogContainerOperationExceptionsAndRethrow<T>(
            this Awaitable<T> operation, Func<bool> isContainerDestroyed)
        {
            try
            {
                return await operation;
            }
            catch (OperationCanceledException) when (isContainerDestroyed())
            {
                throw;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                throw;
            }
        }

        // Forget consumes its input.
        internal static void Forget(this Awaitable awaitable)
        {
            if (awaitable == null)
                throw new ArgumentNullException(nameof(awaitable));

            ObserveCompletion();

            async void ObserveCompletion()
            {
                try
                {
                    await awaitable;
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        // Call AsTask once per input and share the returned task among consumers.
        internal static Task AsTask(this Awaitable awaitable)
        {
            if (awaitable == null)
                throw new ArgumentNullException(nameof(awaitable));

            var taskCompletion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            CompleteTask();
            return taskCompletion.Task;

            async void CompleteTask()
            {
                try
                {
                    await awaitable;
                    taskCompletion.SetResult(null);
                }
                catch (OperationCanceledException cancellation)
                {
                    taskCompletion.TrySetCanceled(cancellation.CancellationToken);
                }
                catch (Exception exception)
                {
                    taskCompletion.SetException(exception);
                }
            }
        }

        internal static Task<T> AsTask<T>(this Awaitable<T> awaitable)
        {
            if (awaitable == null)
                throw new ArgumentNullException(nameof(awaitable));

            var taskCompletion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            CompleteTask();
            return taskCompletion.Task;

            async void CompleteTask()
            {
                try
                {
                    var awaitableResult = await awaitable;
                    taskCompletion.SetResult(awaitableResult);
                }
                catch (OperationCanceledException cancellation)
                {
                    taskCompletion.TrySetCanceled(cancellation.CancellationToken);
                }
                catch (Exception exception)
                {
                    taskCompletion.SetException(exception);
                }
            }
        }

        /// <summary>
        ///     Returns the exception that <see cref="WhenAll" /> would throw for the collected exceptions.
        ///     If there are no exceptions, it returns <c>null</c>.
        /// </summary>
        internal static Exception? CombineExceptions(IReadOnlyList<Exception> exceptions)
        {
            if (exceptions == null)
                return null;

            Exception? firstFault = null;
            OperationCanceledException? firstCancellation = null;
            List<Exception>? faults = null;
            for (var index = 0; index < exceptions.Count; index++)
            {
                var exception = exceptions[index];
                if (exception is OperationCanceledException cancellation)
                {
                    firstCancellation ??= cancellation;
                }
                else if (firstFault == null)
                {
                    firstFault = exception;
                }
                else
                {
                    faults ??= new List<Exception> { firstFault };
                    faults.Add(exception);
                }
            }

            if (faults != null)
                return new AggregateException(faults);

            return firstFault ?? firstCancellation;
        }

        /// <summary>
        ///     Throws the collected exceptions by the same rules as <see cref="WhenAll" />.
        /// </summary>
        internal static void ThrowCollectedExceptions(IReadOnlyList<Exception> exceptions)
        {
            var exception = CombineExceptions(exceptions);
            if (exception != null)
                ExceptionDispatchInfo.Capture(exception).Throw();
        }

        private static async Awaitable WaitForAll(Awaitable[] awaitables)
        {
            var observedCompletions = new Awaitable<Exception?>[awaitables.Length];
            for (var index = 0; index < awaitables.Length; index++)
                observedCompletions[index] = ObserveException(awaitables[index]);

            var exceptions = new List<Exception>();
            foreach (var observedCompletion in observedCompletions)
            {
                var observedException = await observedCompletion;
                if (observedException != null)
                    exceptions.Add(observedException);
            }

            ThrowCollectedExceptions(exceptions);
        }

        private static async Awaitable<Exception?> ObserveException(Awaitable awaitable)
        {
            try
            {
                await awaitable;
                return null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }
    }
}
