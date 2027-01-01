using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using RuntimePage = UnityScreenNavigator.Page;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    public sealed class TransitionAnimationLifetimeTest
    {
        private const string ResourceKey = "screen";
        private const float AfterAlpha = 0.75f;
        private ScreenContainerTestScene _scene;
        private string _animationName;

        [SetUp]
        public void SetUp()
        {
            _scene = new ScreenContainerTestScene();
            _animationName = Guid.NewGuid().ToString();
        }

        [TearDown]
        public async Task TearDown()
        {
            foreach (var animation in FindAnimationInstances())
                Object.Destroy(animation);

            await _scene.DestroyAsync();
        }

        [Test]
        public async Task ページの個別アニメーションで入退場する_取得した複製を破棄する()
        {
            var container = CreateContainer<PageContainer>(pageContainer =>
                pageContainer.AssetLoader = _scene.AssetLoader);
            var pagePrefab = _scene.CreatePrefab(ResourceKey).AddComponent<RuntimePage>();
            var animation = CreateAnimation();
            var instantAnimation = CreateAnimation(duration: 0f);
            pagePrefab.AnimationContainer.PushEnterAnimations.Add(new PageTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject,
                AnimationObject = animation
            });
            pagePrefab.AnimationContainer.PopExitAnimations.Add(new PageTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject,
                AnimationObject = instantAnimation
            });

            await TransitionWaiter.WaitAsync(container.PushAsync(ResourceKey, playAnimation: true, pageId: ResourceKey));
            Assert.That(container.Pages[ResourceKey].GetComponent<CanvasGroup>().alpha, Is.EqualTo(AfterAlpha));
            await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: true));
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();

            Assert.That(FindAnimationInstances(), Is.EquivalentTo(new[] { animation, instantAnimation }));
        }

        private TContainer CreateContainer<TContainer>(Action<TContainer> configureContainer)
            where TContainer : MonoBehaviour
        {
            return _scene.CreateContainer<TContainer>(container =>
            {
                SerializedField<TContainer>("_name").SetValue(container, Guid.NewGuid().ToString());
                configureContainer(container);
            });
        }

        private static FieldInfo SerializedField<T>(string name)
        {
            return typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(typeof(T).FullName, name);
        }

        private SimpleTransitionAnimationObject CreateAnimation(float duration = 0.05f)
        {
            var animation = SimpleTransitionAnimationObject.CreateInstance(duration: duration, afterAlpha: AfterAlpha);
            animation.name = _animationName;
            return animation;
        }

        private TransitionAnimationObject[] FindAnimationInstances()
        {
            return Resources.FindObjectsOfTypeAll<TransitionAnimationObject>()
                .Where(animation => animation.name.StartsWith(_animationName, StringComparison.Ordinal))
                .ToArray();
        }
    }
}
