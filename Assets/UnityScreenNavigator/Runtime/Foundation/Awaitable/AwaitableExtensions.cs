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

        // Unity drops the exception of an Awaitable that nobody awaits, so log it before passing it to the caller.
        internal static async Awaitable LogExceptionsAndRethrow(this Awaitable operation)
        {
            try
            {
                await operation;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                throw;
            }
        }

        internal static async Awaitable<T> LogExceptionsAndRethrow<T>(this Awaitable<T> operation)
        {
            try
            {
                return await operation;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                throw;
            }
        }

        /// <summary>
        ///     Unity drops the exception of an <see cref="Awaitable" /> that nobody awaits, so log it before passing it to the caller.
        ///     The cancellation by the destruction of the container is not logged because it also happens
        ///     when the scene is unloaded normally.
        /// </summary>
        internal static async Awaitable LogContainerOperationExceptionsAndRethrow(
            this Awaitable operation, Func<bool> isContainerDestroyed)
        {
            try
            {
                await operation;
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

        /// <summary>
        ///     Unity drops the exception of an <see cref="Awaitable" /> that nobody awaits, so log it before passing it to the caller.
        ///     The cancellation by the destruction of the container is not logged because it also happens
        ///     when the scene is unloaded normally.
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

        // Both Forget overloads consume their input. The callback may run inline or on the completion thread.
        internal static void Forget(this Awaitable awaitable, Action<Exception>? onException = null)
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
                    ReportException(exception, onException);
                }
            }
        }

        internal static void Forget<T>(this Awaitable<T> awaitable, Action<Exception>? onException = null)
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
                    ReportException(exception, onException);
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

        private static async Awaitable WaitForAll(Awaitable[] awaitables)
        {
            var observedCompletions = new Awaitable<Exception?>[awaitables.Length];
            for (var index = 0; index < awaitables.Length; index++)
                observedCompletions[index] = ObserveException(awaitables[index]);

            var faults = new List<Exception>();
            OperationCanceledException? firstCancellation = null;
            foreach (var observedCompletion in observedCompletions)
            {
                var observedException = await observedCompletion;
                if (observedException is OperationCanceledException cancellation)
                    firstCancellation ??= cancellation;
                else if (observedException != null)
                    faults.Add(observedException);
            }

            if (faults.Count > 1)
                throw new AggregateException(faults);

            if (faults.Count == 1)
                ExceptionDispatchInfo.Capture(faults[0]).Throw();
            else if (firstCancellation != null)
                ExceptionDispatchInfo.Capture(firstCancellation).Throw();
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

        private static void ReportException(Exception exception, Action<Exception>? onException)
        {
            if (onException == null)
            {
                Debug.LogException(exception);
                return;
            }

            try
            {
                onException(exception);
            }
            catch (Exception callbackException)
            {
                Debug.LogException(callbackException);
            }
        }
    }
}
