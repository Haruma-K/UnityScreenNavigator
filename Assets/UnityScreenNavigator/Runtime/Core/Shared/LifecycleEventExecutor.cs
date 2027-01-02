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
        ///     Waits for all lifecycle events to finish before returning or throwing any exceptions.
        /// </summary>
        internal static async Awaitable ExecuteInParallel<TLifecycleEvent>(
            IEnumerable<TLifecycleEvent> lifecycleEvents, Func<TLifecycleEvent, Awaitable> execute)
        {
            var lifecycleEventExceptions = await ExecuteInParallelAndCollectExceptions(lifecycleEvents, execute);
            AwaitableExtensions.ThrowCollectedExceptions(lifecycleEventExceptions);
        }

        /// <summary>
        ///     Waits for all lifecycle events to finish and returns exceptions in the original event order.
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
    }
}
