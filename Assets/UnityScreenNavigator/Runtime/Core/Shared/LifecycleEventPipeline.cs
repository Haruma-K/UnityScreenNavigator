#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class LifecycleEventPipeline<TLifecycleEvent>
        where TLifecycleEvent : class
    {
        private readonly SortedDictionary<int, List<TLifecycleEvent>> _lifecycleEventsByPriority = new();
        private readonly Dictionary<TLifecycleEvent, int> _priorityByLifecycleEvent =
            new(ReferenceEqualityComparer<TLifecycleEvent>.Instance);

        internal int Count => _priorityByLifecycleEvent.Count;

        internal void Add(TLifecycleEvent lifecycleEvent, int priority = 0)
        {
            if (lifecycleEvent is null)
                throw new ArgumentNullException(nameof(lifecycleEvent));

            if (lifecycleEvent is UnityEngine.Object unityObject && unityObject == null)
                throw new ArgumentException("The lifecycle event has been destroyed.", nameof(lifecycleEvent));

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
            if (lifecycleEvent is null)
                throw new ArgumentNullException(nameof(lifecycleEvent));

            if (!_priorityByLifecycleEvent.TryGetValue(lifecycleEvent, out var priority))
                throw new InvalidOperationException("The lifecycle event is not registered.");

            var lifecycleEvents = _lifecycleEventsByPriority[priority];
            var lifecycleEventIndex = lifecycleEvents.FindIndex(
                registeredEvent => ReferenceEquals(registeredEvent, lifecycleEvent));
            lifecycleEvents.RemoveAt(lifecycleEventIndex);
            _priorityByLifecycleEvent.Remove(lifecycleEvent);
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
                var returnedAwaitables = new HashSet<Awaitable>(ReferenceEqualityComparer<Awaitable>.Instance);
                for (var eventIndex = 0; eventIndex < priorityGroup.Length; eventIndex++)
                {
                    try
                    {
                        var lifecycleAwaitable = executeLifecycleEvent(priorityGroup[eventIndex]);
                        if (lifecycleAwaitable is null)
                            throw new InvalidOperationException("The lifecycle event callback returned null.");

                        if (!returnedAwaitables.Add(lifecycleAwaitable))
                            throw new InvalidOperationException("Multiple lifecycle event callbacks returned the same Awaitable.");

                        groupAwaitables[eventIndex] = lifecycleAwaitable;
                    }
                    catch (Exception exception)
                    {
                        // WhenAll applies its fault and cancellation rules in registration order.
                        // SetException preserves the original exception, including its cancellation token.
                        var failedEventCompletionSource = new AwaitableCompletionSource();
                        failedEventCompletionSource.SetException(exception);
                        groupAwaitables[eventIndex] = failedEventCompletionSource.Awaitable;
                    }
                }

                try
                {
                    await AwaitableExtensions.WhenAll(groupAwaitables);
                }
                catch (AggregateException aggregateException)
                {
                    foreach (var innerException in aggregateException.InnerExceptions)
                    {
                        if (innerException is AggregateException)
                            throw aggregateException.Flatten();
                    }

                    throw;
                }
            }
        }

        private sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T> where T : class
        {
            internal static readonly ReferenceEqualityComparer<T> Instance = new();

            public bool Equals(T? x, T? y) => ReferenceEquals(x, y);

            public int GetHashCode(T value) => RuntimeHelpers.GetHashCode(value);
        }
    }
}
