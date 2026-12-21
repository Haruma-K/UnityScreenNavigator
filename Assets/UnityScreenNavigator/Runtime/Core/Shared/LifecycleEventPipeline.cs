#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class LifecycleEventPipeline<TLifecycleEvent>
        where TLifecycleEvent : class
    {
        private readonly SortedDictionary<int, List<TLifecycleEvent>> _lifecycleEventsByPriority = new();
        private readonly Dictionary<TLifecycleEvent, int> _priorityByLifecycleEvent = new();

        internal int Count => _priorityByLifecycleEvent.Count;

        internal void Add(TLifecycleEvent lifecycleEvent, int priority = 0)
        {
            if (lifecycleEvent == null)
                throw new ArgumentNullException(nameof(lifecycleEvent));

            if (_priorityByLifecycleEvent.ContainsKey(lifecycleEvent))
                throw new InvalidOperationException("The lifecycle event is already registered.");

            if (!_lifecycleEventsByPriority.TryGetValue(priority, out var lifecycleEvents))
            {
                lifecycleEvents = new List<TLifecycleEvent>();
                _lifecycleEventsByPriority[priority] = lifecycleEvents;
            }

            lifecycleEvents.Add(lifecycleEvent);
            _priorityByLifecycleEvent[lifecycleEvent] = priority;
        }

        internal void Remove(TLifecycleEvent lifecycleEvent)
        {
            if (lifecycleEvent == null)
                throw new ArgumentNullException(nameof(lifecycleEvent));

            if (!_priorityByLifecycleEvent.TryGetValue(lifecycleEvent, out var priority))
                throw new InvalidOperationException("The lifecycle event is not registered.");

            _priorityByLifecycleEvent.Remove(lifecycleEvent);

            var lifecycleEvents = _lifecycleEventsByPriority[priority];
            lifecycleEvents.Remove(lifecycleEvent);
            if (lifecycleEvents.Count == 0)
                _lifecycleEventsByPriority.Remove(priority);
        }

        internal Awaitable ExecuteAsync(Func<TLifecycleEvent, Awaitable> executeLifecycleEvent)
        {
            if (executeLifecycleEvent == null)
                throw new ArgumentNullException(nameof(executeLifecycleEvent));

            var priorityGroupsSnapshot = CapturePriorityGroupsSnapshot();
            return ExecutePriorityGroupsAsync(priorityGroupsSnapshot, executeLifecycleEvent);
        }

        internal void Execute(Action<TLifecycleEvent> executeLifecycleEvent)
        {
            if (executeLifecycleEvent == null)
                throw new ArgumentNullException(nameof(executeLifecycleEvent));

            var priorityGroupsSnapshot = CapturePriorityGroupsSnapshot();
            foreach (var priorityGroup in priorityGroupsSnapshot)
            {
                foreach (var lifecycleEvent in priorityGroup)
                    executeLifecycleEvent(lifecycleEvent);
            }
        }

        private TLifecycleEvent[][] CapturePriorityGroupsSnapshot()
        {
            if (_lifecycleEventsByPriority.Count == 0)
                return Array.Empty<TLifecycleEvent[]>();

            var priorityGroupsSnapshot = new TLifecycleEvent[_lifecycleEventsByPriority.Count][];
            var groupIndex = 0;
            foreach (var lifecycleEvents in _lifecycleEventsByPriority.Values)
            {
                priorityGroupsSnapshot[groupIndex] = lifecycleEvents.ToArray();
                groupIndex++;
            }

            return priorityGroupsSnapshot;
        }

        private static async Awaitable ExecutePriorityGroupsAsync(
            TLifecycleEvent[][] priorityGroupsSnapshot,
            Func<TLifecycleEvent, Awaitable> executeLifecycleEvent)
        {
            foreach (var priorityGroup in priorityGroupsSnapshot)
            {
                var groupAwaitables = new Awaitable[priorityGroup.Length];
                for (var index = 0; index < priorityGroup.Length; index++)
                    groupAwaitables[index] = InvokeLifecycleEventAsync(priorityGroup[index], executeLifecycleEvent);

                await AwaitableExtensions.WhenAll(groupAwaitables);
            }
        }

        private static async Awaitable InvokeLifecycleEventAsync(
            TLifecycleEvent lifecycleEvent,
            Func<TLifecycleEvent, Awaitable> executeLifecycleEvent)
        {
            var lifecycleAwaitable = executeLifecycleEvent(lifecycleEvent);
            if (lifecycleAwaitable == null)
                throw new InvalidOperationException("The lifecycle event callback returned null.");

            await lifecycleAwaitable;
        }
    }
}
