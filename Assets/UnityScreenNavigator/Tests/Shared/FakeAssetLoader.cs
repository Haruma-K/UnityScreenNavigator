using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.Shared
{
    internal sealed class FakeAssetLoader : IAssetLoader
    {
        private readonly Dictionary<string, GameObject> _prefabs = new();
        private readonly Dictionary<string, int> _loadCounts = new();
        private readonly List<string> _releasedKeys = new();
        private readonly List<PendingLoad> _pendingLoads = new();

        /// <summary>
        ///     If false, the loads started after that wait for <see cref="CompleteLoad" /> or <see cref="FailLoad" />.
        /// </summary>
        public bool CompletesImmediately { get; set; } = true;

        /// <summary>
        ///     If true, the pending loads keep waiting even if they are canceled.
        /// </summary>
        public bool IgnoresCancellation { get; set; }

        internal bool CompletesDuringCancellation { get; set; }

        public void Register(string key, GameObject prefab)
        {
            if (prefab == null)
                throw new ArgumentNullException(nameof(prefab));

            prefab.SetActive(false);
            _prefabs.Add(key, prefab);
        }

        public int LoadCount(string key) => _loadCounts.GetValueOrDefault(key);
        public int PendingLoadCount(string key) => _pendingLoads.Count(pendingLoad => pendingLoad.Key == key);

        // The keys of the disposed handles. The failed or canceled loads are not included because they return no handle.
        public IReadOnlyList<string> ReleasedKeys => _releasedKeys;
        public int ReleaseCount(string key) => _releasedKeys.Count(releasedKey => releasedKey == key);

        public async Awaitable<AssetHandle<T>> LoadAsync<T>(string key, CancellationToken cancellationToken = default)
            where T : Object
        {
            _loadCounts[key] = LoadCount(key) + 1;

            if (!CompletesImmediately)
                await WaitForCompletionAsync(key, IgnoresCancellation ? CancellationToken.None : cancellationToken);

            if (!(_prefabs.GetValueOrDefault(key) is T asset))
                throw new InvalidOperationException($"No {typeof(T).Name} prefab registered for '{key}'.");

            return new AssetHandle<T>(asset, () => _releasedKeys.Add(key));
        }

        // If the same key is being loaded more than once, the oldest load finishes.
        public void CompleteLoad(string key) => RemoveOldestPendingLoad(key).Completion.SetResult();

        public void FailLoad(string key, Exception exception) =>
            RemoveOldestPendingLoad(key).Completion.SetException(exception);

        private PendingLoad RemoveOldestPendingLoad(string key)
        {
            var pendingLoad = _pendingLoads.First(load => load.Key == key);
            _pendingLoads.Remove(pendingLoad);
            return pendingLoad;
        }

        private async Awaitable WaitForCompletionAsync(string key, CancellationToken cancellationToken)
        {
            var pendingLoad = new PendingLoad(key);
            _pendingLoads.Add(pendingLoad);

            using (cancellationToken.Register(() =>
                   {
                       _pendingLoads.Remove(pendingLoad);
                       if (CompletesDuringCancellation)
                           pendingLoad.Completion.SetResult();
                       else
                           pendingLoad.Completion.SetCanceled();
                   }))
                await pendingLoad.Completion.Awaitable;
        }

        private sealed class PendingLoad
        {
            public PendingLoad(string key)
            {
                Key = key;
            }

            public string Key { get; }
            public AwaitableCompletionSource Completion { get; } = new();
        }
    }
}
