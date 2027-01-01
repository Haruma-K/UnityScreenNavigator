using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class CompositeLifecycleEvent<TLifecycleEvent>
    {
        private readonly Dictionary<int, List<TLifecycleEvent>> _priorityToLifecycleEvent = new();
        private bool _hasStartedCleanup;

        /// <summary>
        ///     <paramref name="priority" /> need not exist because events can be removed while they run.
        /// </summary>
        /// <param name="priority">The current priority, or null to start at the lowest priority.</param>
        /// <returns>The next priority in ascending order, or null if there is none.</returns>
        public int? FindNextPriority(int? priority)
        {
            int? nextPriority = null;
            foreach (var candidatePriority in _priorityToLifecycleEvent.Keys)
            {
                if (priority.HasValue && candidatePriority <= priority.Value)
                    continue;
                if (!nextPriority.HasValue || candidatePriority < nextPriority.Value)
                    nextPriority = candidatePriority;
            }

            return nextPriority;
        }

        public IEnumerable<TLifecycleEvent> GetItems(int priority)
        {
            if (!_priorityToLifecycleEvent.ContainsKey(priority))
                return Enumerable.Empty<TLifecycleEvent>();
            return _priorityToLifecycleEvent[priority];
        }

        public void AddItem(TLifecycleEvent item, int priority)
        {
            if (!_priorityToLifecycleEvent.ContainsKey(priority))
                _priorityToLifecycleEvent[priority] = new List<TLifecycleEvent>();
            _priorityToLifecycleEvent[priority].Add(item);
        }

        public void RemoveItem(TLifecycleEvent item)
        {
            foreach (var priority in _priorityToLifecycleEvent.Keys.ToArray())
            {
                var lifecycleEvents = _priorityToLifecycleEvent[priority];
                if (lifecycleEvents.Remove(item) && lifecycleEvents.Count == 0)
                    _priorityToLifecycleEvent.Remove(priority);
            }
        }

        /// <summary>
        ///     Runs lifecycle events in ascending order of priority and waits for them to finish.
        ///     If an event fails, the caller receives the exception and events at later priorities are skipped.
        ///     If Cleanup starts, events already in progress finish before the remaining events are canceled.
        /// </summary>
        public async Awaitable ExecuteLifecycleEventsSequentially(Func<TLifecycleEvent, Awaitable> execute)
        {
            var priority = FindNextPriority(null);
            while (priority.HasValue && !_hasStartedCleanup)
            {
                // Lifecycle events with the same priority run in parallel.
                await LifecycleEventExecutor.ExecuteInParallel(GetItems(priority.Value), ExecuteUnlessCleaningUp);
                priority = FindNextPriority(priority);
            }

            ThrowIfCleanupStarted();

            Awaitable ExecuteUnlessCleaningUp(TLifecycleEvent item)
            {
                ThrowIfCleanupStarted();
                return execute(item);
            }
        }

        /// <summary>
        ///     Runs cleanup events in ascending order of priority and waits for them to finish.
        ///     Events at later priorities still run if an event fails.
        ///     The caller receives the exceptions after all cleanup events have finished.
        /// </summary>
        public async Awaitable ExecuteCleanupLifecycleEvents(Func<TLifecycleEvent, Awaitable> execute)
        {
            _hasStartedCleanup = true;

            var cleanupExceptions = new List<Exception>();
            var priority = FindNextPriority(null);
            while (priority.HasValue)
            {
                // Lifecycle events with the same priority run in parallel.
                var priorityExceptions = await LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(
                    GetItems(priority.Value), execute);
                cleanupExceptions.AddRange(priorityExceptions);
                priority = FindNextPriority(priority);
            }

            await LifecycleEventExecutor.ThrowCollectedExceptions(cleanupExceptions);
        }

        /// <summary>
        ///     Executes the lifecycle events in ascending order of priority, and in the order of registration within the same priority.
        ///     If a lifecycle event fails, the exception is passed to the caller and the remaining lifecycle events are not executed.
        ///     Starting Cleanup skips the remaining events and completes the notification normally.
        /// </summary>
        public void ExecuteLifecycleEventsSequentially(Action<TLifecycleEvent> execute)
        {
            var priority = FindNextPriority(null);
            while (priority.HasValue)
            {
                // The items may be modified by the lifecycle events, so enumerate a copy.
                foreach (var item in GetItems(priority.Value).ToArray())
                {
                    if (_hasStartedCleanup)
                        return;

                    execute(item);
                }
                priority = FindNextPriority(priority);
            }
        }

        private void ThrowIfCleanupStarted()
        {
            if (_hasStartedCleanup)
                throw new OperationCanceledException("The lifecycle event was canceled because screen cleanup has started.");
        }
    }
}
