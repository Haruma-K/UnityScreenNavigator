#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal static class LifecycleEventExecutor
    {
        /// <summary>
        ///     Executes all the lifecycle events in parallel and waits for them to finish.
        ///     If any of them fail, the exceptions are thrown after all the started ones have finished.
        /// </summary>
        internal static async Awaitable ExecuteInParallel<TLifecycleEvent>(
            IEnumerable<TLifecycleEvent> lifecycleEvents, Func<TLifecycleEvent, Awaitable> execute)
        {
            var lifecycleEventExceptions = await ExecuteInParallelAndCollectExceptions(lifecycleEvents, execute);
            await ThrowCollectedExceptions(lifecycleEventExceptions);
        }

        /// <summary>
        ///     Executes all the lifecycle events in parallel, waits for them to finish,
        ///     and returns their exceptions in the order of the lifecycle events.
        /// </summary>
        internal static async Awaitable<IReadOnlyList<Exception>> ExecuteInParallelAndCollectExceptions<TLifecycleEvent>(
            IEnumerable<TLifecycleEvent> lifecycleEvents, Func<TLifecycleEvent, Awaitable> execute)
        {
            // The source collection may be modified by the lifecycle events, so enumerate a copy.
            var targetLifecycleEvents = lifecycleEvents.ToArray();
            var startedAwaitables = new Awaitable?[targetLifecycleEvents.Length];
            var exceptions = new Exception?[targetLifecycleEvents.Length];

            var uniqueAwaitables = new HashSet<Awaitable>();
            for (var index = 0; index < targetLifecycleEvents.Length; index++)
            {
                try
                {
                    var awaitable = execute(targetLifecycleEvents[index]);
                    if (awaitable == null)
                        throw new ArgumentException($"The lifecycle event at index {index} returned null.", nameof(execute));

                    // An Awaitable can be awaited only once.
                    if (!uniqueAwaitables.Add(awaitable))
                        throw new ArgumentException(
                            $"The lifecycle event at index {index} returned an Awaitable that another lifecycle event has already returned.",
                            nameof(execute));

                    startedAwaitables[index] = awaitable;
                }
                catch (Exception exception)
                {
                    exceptions[index] = exception;
                }
            }

            for (var index = 0; index < startedAwaitables.Length; index++)
            {
                var startedAwaitable = startedAwaitables[index];
                if (startedAwaitable == null)
                    continue;

                try
                {
                    await startedAwaitable;
                }
                catch (Exception exception)
                {
                    exceptions[index] = exception;
                }
            }

            return exceptions.OfType<Exception>().ToArray();
        }

        /// <summary>
        ///     Returns the exception that <see cref="AwaitableExtensions.WhenAll" /> would throw for the collected exceptions.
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
        ///     Throws the collected exceptions by the same rules as <see cref="AwaitableExtensions.WhenAll" />.
        ///     The exceptions are thrown when the returned <see cref="Awaitable" /> is awaited, not when this method is called.
        ///     If there are no exceptions, it completes successfully.
        /// </summary>
        internal static Awaitable ThrowCollectedExceptions(IEnumerable<Exception> exceptions)
        {
            return AwaitableExtensions.WhenAll(exceptions.Select(CreateFailedAwaitable).ToArray());
        }

        private static Awaitable CreateFailedAwaitable(Exception exception)
        {
            var completionSource = new AwaitableCompletionSource();
            completionSource.SetException(exception);
            return completionSource.Awaitable;
        }
    }
}
