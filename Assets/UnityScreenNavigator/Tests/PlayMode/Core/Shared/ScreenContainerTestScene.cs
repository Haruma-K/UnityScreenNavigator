using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityScreenNavigator.Runtime.Foundation.Animation;
using UnityScreenNavigator.Runtime.Foundation.Coroutine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    internal sealed class ScreenContainerTestScene
    {
        private readonly CoroutineManager _existingCoroutineManager = Object.FindFirstObjectByType<CoroutineManager>();
        private readonly UpdateDispatcher _existingUpdateDispatcher = Object.FindFirstObjectByType<UpdateDispatcher>();
        private readonly List<GameObject> _prefabs = new();

        public Canvas Canvas { get; } = new GameObject("Test Canvas", typeof(RectTransform), typeof(Canvas))
            .GetComponent<Canvas>();

        public FakeAssetLoader AssetLoader { get; } = new();

        public TContainer CreateContainer<TContainer>(Action<TContainer> configureBeforeAwake)
            where TContainer : MonoBehaviour
        {
            var containerObject = new GameObject(typeof(TContainer).Name, typeof(RectTransform));
            containerObject.SetActive(false);
            containerObject.transform.SetParent(Canvas.transform, false);
            var container = containerObject.AddComponent<TContainer>();
            configureBeforeAwake(container);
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

        public IEnumerator Destroy()
        {
            DestroyTestService(_existingUpdateDispatcher);
            DestroyTestService(_existingCoroutineManager);
            Object.Destroy(Canvas.gameObject);

            foreach (var prefab in _prefabs)
                Object.Destroy(prefab);

            yield return null;
        }

        private static void DestroyTestService<TService>(TService existingService) where TService : MonoBehaviour
        {
            var service = Object.FindFirstObjectByType<TService>();
            if (service != null && service != existingService)
            {
                service.StopAllCoroutines();
                service.enabled = false;
                Object.Destroy(service.gameObject);
            }
        }
    }
}
