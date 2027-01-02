using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityScreenNavigator.Tests.Shared;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    internal sealed class ScreenContainerTestScene
    {
        private readonly List<GameObject> _prefabs = new();

        public Canvas Canvas { get; } = new GameObject("Test Canvas", typeof(RectTransform), typeof(Canvas))
            .GetComponent<Canvas>();

        public FakeAssetLoader AssetLoader { get; } = new();

        public TContainer CreateContainer<TContainer>(Action<TContainer> configureBeforeAwake, bool activate = true)
            where TContainer : MonoBehaviour
        {
            var containerObject = new GameObject(typeof(TContainer).Name, typeof(RectTransform));
            containerObject.SetActive(false);
            containerObject.transform.SetParent(Canvas.transform, false);
            var container = containerObject.AddComponent<TContainer>();
            configureBeforeAwake(container);
            if (activate)
                containerObject.SetActive(true);
            return container;
        }

        public GameObject CreatePrefab(string resourceKey)
        {
            var prefab = new GameObject(resourceKey, typeof(RectTransform));
            _prefabs.Add(prefab);
            AssetLoader.Register(resourceKey, prefab);
            return prefab;
        }

        public async Task DestroyAsync()
        {
            Object.Destroy(Canvas.gameObject);

            foreach (var prefab in _prefabs)
                Object.Destroy(prefab);

            await Awaitable.NextFrameAsync();
        }
    }
}
