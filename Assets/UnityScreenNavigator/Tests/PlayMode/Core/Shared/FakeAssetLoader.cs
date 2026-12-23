using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityScreenNavigator.Runtime.Foundation.AssetLoader;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    internal sealed class FakeAssetLoader : IAssetLoader
    {
        private readonly Dictionary<string, GameObject> _prefabs = new();
        private readonly Dictionary<string, int> _syncLoadCounts = new();
        private readonly Dictionary<string, int> _asyncLoadCounts = new();
        private readonly List<string> _releasedKeys = new();
        private readonly Dictionary<AssetLoadHandle, string> _loadedKeys = new();
        private readonly Dictionary<string, Action<Exception>> _pendingLoads = new();
        private int _nextControlId;

        public void Register(string key, GameObject prefab)
        {
            if (prefab == null)
                throw new ArgumentNullException(nameof(prefab));

            prefab.SetActive(false);
            _prefabs.Add(key, prefab);
        }

        public int SyncLoadCount(string key) => _syncLoadCounts.GetValueOrDefault(key);
        public int AsyncLoadCount(string key) => _asyncLoadCounts.GetValueOrDefault(key);
        public IReadOnlyList<string> ReleasedKeys => _releasedKeys;
        public int ReleaseCount(string key) => _releasedKeys.Count(releasedKey => releasedKey == key);

        public AssetLoadHandle<T> Load<T>(string key) where T : Object
        {
            _syncLoadCounts[key] = SyncLoadCount(key) + 1;
            return StartLoad<T>(key, loadAsync: false);
        }

        public AssetLoadHandle<T> LoadAsync<T>(string key) where T : Object
        {
            _asyncLoadCounts[key] = AsyncLoadCount(key) + 1;
            return StartLoad<T>(key, loadAsync: true);
        }

        public void CompleteAsyncLoad(string key) => FinishAsyncLoad(key, null);

        public void FailAsyncLoad(string key, Exception exception) =>
            FinishAsyncLoad(key, exception ?? throw new ArgumentNullException(nameof(exception)));

        private void FinishAsyncLoad(string key, Exception exception)
        {
            var finish = _pendingLoads[key];
            _pendingLoads.Remove(key);
            finish(exception);
        }

        public void Release(AssetLoadHandle handle)
        {
            var key = _loadedKeys[handle];
            _loadedKeys.Remove(handle);
            _releasedKeys.Add(key);
        }

        private AssetLoadHandle<T> StartLoad<T>(string key, bool loadAsync) where T : Object
        {
            var handle = new AssetLoadHandle<T>(_nextControlId++);
            var setter = (IAssetLoadHandleSetter<T>)handle;
            var completionSource = new TaskCompletionSource<T>();
            setter.SetTask(completionSource.Task);
            setter.SetPercentCompleteFunc(() => handle.IsDone ? 1f : 0f);
            _loadedKeys.Add(handle, key);

            void FinishLoad(Exception exception)
            {
                var asset = exception == null ? _prefabs.GetValueOrDefault(key) as T : null;
                if (asset == null && exception == null)
                    exception = new InvalidOperationException($"No {typeof(T).Name} prefab registered for '{key}'.");

                setter.SetResult(asset);
                setter.SetOperationException(exception);
                setter.SetStatus(exception == null ? AssetLoadStatus.Success : AssetLoadStatus.Failed);
                completionSource.SetResult(asset);
            }

            if (loadAsync)
                _pendingLoads.Add(key, FinishLoad);
            else
                FinishLoad(null);

            return handle;
        }
    }
}
