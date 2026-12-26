using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class ContainerRegistry<TContainer> where TContainer : MonoBehaviour
    {
#if UNITY_6000_5_OR_NEWER
        private readonly Dictionary<EntityId, TContainer> _instanceCacheByTransform = new();
#else
        private readonly Dictionary<int, TContainer> _instanceCacheByTransform = new();
#endif

        private readonly Dictionary<string, TContainer> _instanceCacheByName = new();
        private readonly List<TContainer> _instances = new();

        internal IReadOnlyList<TContainer> Instances { get; }

        internal ContainerRegistry()
        {
            Instances = _instances.AsReadOnly();
        }

        internal void AddName(string containerName, TContainer container)
        {
            _instanceCacheByName.Add(containerName, container);
        }

        internal void AddInstance(TContainer container)
        {
            _instances.Add(container);
        }

        internal void RemoveName(string containerName, TContainer container)
        {
            if (string.IsNullOrEmpty(containerName)) return;

            if (_instanceCacheByName.TryGetValue(containerName, out var registered) &&
                ReferenceEquals(registered, container))
                _instanceCacheByName.Remove(containerName);
        }

        internal void RemoveFromTransformCache(TContainer container)
        {
#if UNITY_6000_5_OR_NEWER
            var keysToRemove = new List<EntityId>();
#else
            var keysToRemove = new List<int>();
#endif
            foreach (var cache in _instanceCacheByTransform)
                if (container.Equals(cache.Value))
                    keysToRemove.Add(cache.Key);

            foreach (var keyToRemove in keysToRemove) _instanceCacheByTransform.Remove(keyToRemove);
        }

        internal void RemoveInstance(TContainer container)
        {
            _instances.Remove(container);
        }

        internal TContainer Of(Transform transform, bool useCache)
        {
#if UNITY_6000_5_OR_NEWER
            var id = transform.GetEntityId();
#else
            var id = transform.GetInstanceID();
#endif
            if (useCache && _instanceCacheByTransform.TryGetValue(id, out var container)) return container;

            container = transform.GetComponentInParent<TContainer>();
            if (container != null)
            {
                _instanceCacheByTransform[id] = container;
                return container;
            }

            _instanceCacheByTransform.Remove(id);
            return null;
        }

        internal TContainer Find(string containerName)
        {
            if (_instanceCacheByName.TryGetValue(containerName, out var instance)) return instance;

            return null;
        }
    }
}
