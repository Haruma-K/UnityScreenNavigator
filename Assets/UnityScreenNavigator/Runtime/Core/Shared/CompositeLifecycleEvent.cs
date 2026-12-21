using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityScreenNavigator.Runtime.Foundation.Coroutine;

namespace UnityScreenNavigator.Runtime.Core.Shared
{
    public sealed class CompositeLifecycleEvent<TLifecycleEvent>
    {
        private readonly Dictionary<int, List<TLifecycleEvent>> _lifecycleEventsByPriority = new();

        /// <summary>
        ///     Returns the next priority value after the given priority. If the given priority is the highest, it returns null.
        ///     If the given priority is null, it returns the lowest priority.
        ///     Throws an exception if the given priority does not exist.
        /// </summary>
        /// <param name="priority">The current priority value. If null, the lowest priority is returned.</param>
        /// <returns>The next priority value after the given priority, or null if the given priority is the highest.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the given priority does not exist.</exception>
        public int? FindNextPriority(int? priority)
        {
            var orderedPriorities = _lifecycleEventsByPriority.Keys.OrderBy(x => x).ToList();
            if (!priority.HasValue)
                return orderedPriorities[0];
            var index = orderedPriorities.IndexOf(priority.Value);
            if (index == -1)
                throw new InvalidOperationException($"The priority {priority} does not exist.");
            if (index == orderedPriorities.Count - 1)
                return null;
            return orderedPriorities[index + 1];
        }

        public IEnumerable<TLifecycleEvent> GetItems(int priority)
        {
            return _lifecycleEventsByPriority.TryGetValue(priority, out var lifecycleEvents)
                ? lifecycleEvents
                : Enumerable.Empty<TLifecycleEvent>();
        }

        public void AddItem(TLifecycleEvent item, int priority)
        {
            if (!_lifecycleEventsByPriority.TryGetValue(priority, out var lifecycleEvents))
            {
                lifecycleEvents = new List<TLifecycleEvent>();
                _lifecycleEventsByPriority[priority] = lifecycleEvents;
            }

            lifecycleEvents.Add(item);
        }

        public void RemoveItem(TLifecycleEvent item)
        {
            int? emptiedPriority = null;
            foreach (var priorityGroup in _lifecycleEventsByPriority)
            {
                var lifecycleEvents = priorityGroup.Value;
                if (lifecycleEvents.Remove(item) && lifecycleEvents.Count == 0)
                {
                    emptiedPriority = priorityGroup.Key;
                    break;
                }
            }

            if (emptiedPriority.HasValue)
                _lifecycleEventsByPriority.Remove(emptiedPriority.Value);
        }

        public async Task ExecuteLifecycleEventsSequentially(Func<TLifecycleEvent, Task> execute)
        {
            int? currentPriority = null;
            while ((currentPriority = FindNextPriority(currentPriority)) != null)
            {
                // LifecycleEvents with the same Priority are executed in parallel.
                var lifecycleEvents = GetItems(currentPriority.Value);
                var tasks = lifecycleEvents.Select(execute).ToArray();
                await Task.WhenAll(tasks);
            }
        }

        public IEnumerator ExecuteLifecycleEventsSequentially(Func<TLifecycleEvent, IEnumerator> execute)
        {
            int? currentPriority = null;
            while ((currentPriority = FindNextPriority(currentPriority)) != null)
            {
                // LifecycleEvents with the same Priority are executed in parallel.
                var lifecycleEvents = GetItems(currentPriority.Value);
                var handles = lifecycleEvents.Select(x => CoroutineManager.Instance.Run(execute(x))).ToArray();
                foreach (var handle in handles)
                    while (!handle.IsTerminated)
                        yield return null;
            }
        }

        public void ExecuteLifecycleEventsSequentially(Action<TLifecycleEvent> execute)
        {
            foreach (var lifecycleEvents in _lifecycleEventsByPriority.Values)
            {
                foreach (var item in lifecycleEvents)
                    execute(item);
            }
        }
    }
}
