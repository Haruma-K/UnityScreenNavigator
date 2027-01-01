using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using RuntimeModal = UnityScreenNavigator.Modal;
using RuntimePage = UnityScreenNavigator.Page;
using RuntimeSheet = UnityScreenNavigator.Sheet;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    public sealed class TransitionAnimationLifetimeTest
    {
        private const string ResourceKey = "screen";
        private const float AfterAlpha = 0.75f;
        private ScreenContainerTestScene _scene;
        private string _animationName;
        private RectTransform _sheetUsingBuiltInAnimations;

        [SetUp]
        public void SetUp()
        {
            _scene = new ScreenContainerTestScene();
            _animationName = Guid.NewGuid().ToString();
            _sheetUsingBuiltInAnimations = null;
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

        [Test]
        public async Task モーダルの個別アニメーションで入退場する_取得した複製を破棄する()
        {
            var container = CreateContainer<ModalContainer>(modalContainer =>
                modalContainer.AssetLoader = _scene.AssetLoader);
            var modalPrefab = _scene.CreatePrefab(ResourceKey).AddComponent<RuntimeModal>();
            var animation = CreateAnimation();
            var transition = new ModalTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject,
                AnimationObject = animation
            };
            modalPrefab.AnimationContainer.EnterAnimations.Add(transition);
            modalPrefab.AnimationContainer.ExitAnimations.Add(transition);

            await TransitionWaiter.WaitAsync(container.PushAsync(ResourceKey, playAnimation: true, modalId: ResourceKey));
            Assert.That(container.Modals[ResourceKey].GetComponent<CanvasGroup>().alpha, Is.EqualTo(AfterAlpha));
            await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: true));
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();

            Assert.That(FindAnimationInstances(), Is.EqualTo(new[] { animation }));
        }

        [Test]
        public async Task 背景の個別アニメーションで入退場する_取得した複製を破棄する()
        {
            var backdropPrefab = Object.Instantiate(Resources.Load<ModalBackdrop>("DefaultModalBackdrop"),
                _scene.Canvas.transform);
            var animation = CreateAnimation();
            backdropPrefab.AnimationContainer.EnterAnimation.AssetType = AnimationAssetType.ScriptableObject;
            backdropPrefab.AnimationContainer.EnterAnimation.AnimationObject = animation;
            backdropPrefab.AnimationContainer.ExitAnimation.AssetType = AnimationAssetType.ScriptableObject;
            backdropPrefab.AnimationContainer.ExitAnimation.AnimationObject = animation;
            var container = CreateContainer<ModalContainer>(modalContainer =>
            {
                modalContainer.AssetLoader = _scene.AssetLoader;
                SerializedField<ModalContainer>("_overrideBackdropPrefab").SetValue(modalContainer, backdropPrefab);
            });
            _scene.CreatePrefab(ResourceKey).AddComponent<RuntimeModal>();

            await TransitionWaiter.WaitAsync(container.PushAsync(ResourceKey, playAnimation: true, modalId: ResourceKey));
            Assert.That(container.GetComponentInChildren<ModalBackdrop>().GetComponent<CanvasGroup>().alpha,
                Is.EqualTo(AfterAlpha));
            await TransitionWaiter.WaitAsync(container.PopAsync(playAnimation: true));
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();

            Assert.That(FindAnimationInstances(), Is.EqualTo(new[] { animation }));
        }

        [Test]
        public async Task シートの個別アニメーションで入退場する_取得した複製を破棄する()
        {
            var container = CreateContainer<SheetContainer>(sheetContainer =>
                sheetContainer.AssetLoader = _scene.AssetLoader);
            var sheetPrefab = _scene.CreatePrefab(ResourceKey).AddComponent<RuntimeSheet>();
            var animation = CreateAnimation();
            var transition = new SheetTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject,
                AnimationObject = animation
            };
            sheetPrefab.AnimationContainer.EnterAnimations.Add(transition);
            sheetPrefab.AnimationContainer.ExitAnimations.Add(transition);
            await TransitionWaiter.WaitAsync(container.RegisterAsync(ResourceKey, sheetId: ResourceKey));

            await TransitionWaiter.WaitAsync(container.ShowAsync(ResourceKey, playAnimation: true));
            Assert.That(container.Sheets[ResourceKey].GetComponent<CanvasGroup>().alpha, Is.EqualTo(AfterAlpha));
            await TransitionWaiter.WaitAsync(container.HideAsync(playAnimation: true));
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();

            Assert.That(FindAnimationInstances(), Is.EqualTo(new[] { animation }));
        }

        [Test]
        public async Task ページの入場アニメーションが失敗する_取得した複製を破棄する()
        {
            var container = CreateContainer<PageContainer>(pageContainer =>
                pageContainer.AssetLoader = _scene.AssetLoader);
            var pagePrefab = _scene.CreatePrefab(ResourceKey).AddComponent<RuntimePage>();
            var animation = CreateFailingAnimation();
            pagePrefab.AnimationContainer.PushEnterAnimations.Add(new PageTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject,
                AnimationObject = animation
            });

            var transitionException = await WaitForTransitionExceptionAsync(() =>
                container.PushAsync(ResourceKey, playAnimation: true, pageId: ResourceKey));
            Assert.That(transitionException, Is.TypeOf<InvalidOperationException>());
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();

            Assert.That(FindAnimationInstances(), Is.EqualTo(new[] { animation }));
            Assert.That(animation.RectTransform, Is.Null);
        }

        [Test]
        public async Task モーダルの入場アニメーションが失敗する_取得した複製を破棄する()
        {
            var container = CreateContainer<ModalContainer>(modalContainer =>
                modalContainer.AssetLoader = _scene.AssetLoader);
            var modalPrefab = _scene.CreatePrefab(ResourceKey).AddComponent<RuntimeModal>();
            var animation = CreateFailingAnimation();
            modalPrefab.AnimationContainer.EnterAnimations.Add(new ModalTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject,
                AnimationObject = animation
            });

            var transitionException = await WaitForTransitionExceptionAsync(() =>
                container.PushAsync(ResourceKey, playAnimation: true, modalId: ResourceKey));
            Assert.That(transitionException, Is.TypeOf<InvalidOperationException>());
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();

            Assert.That(FindAnimationInstances(), Is.EqualTo(new[] { animation }));
            Assert.That(animation.RectTransform, Is.Null);
        }

        [Test]
        public async Task 背景の入場アニメーションが失敗する_取得した複製を破棄する()
        {
            var backdropPrefab = Object.Instantiate(Resources.Load<ModalBackdrop>("DefaultModalBackdrop"),
                _scene.Canvas.transform);
            var animation = CreateFailingAnimation();
            backdropPrefab.AnimationContainer.EnterAnimation.AssetType = AnimationAssetType.ScriptableObject;
            backdropPrefab.AnimationContainer.EnterAnimation.AnimationObject = animation;
            var container = CreateContainer<ModalContainer>(modalContainer =>
            {
                modalContainer.AssetLoader = _scene.AssetLoader;
                SerializedField<ModalContainer>("_overrideBackdropPrefab").SetValue(modalContainer, backdropPrefab);
            });
            _scene.CreatePrefab(ResourceKey).AddComponent<RuntimeModal>();

            var transitionException = await WaitForTransitionExceptionAsync(() =>
                container.PushAsync(ResourceKey, playAnimation: true, modalId: ResourceKey));
            Assert.That(transitionException, Is.TypeOf<InvalidOperationException>());
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();

            Assert.That(FindAnimationInstances(), Is.EqualTo(new[] { animation }));
            Assert.That(animation.RectTransform, Is.Null);
        }

        [Test]
        public async Task シートの入場アニメーションが失敗する_取得した複製を破棄する()
        {
            var container = CreateContainer<SheetContainer>(sheetContainer =>
                sheetContainer.AssetLoader = _scene.AssetLoader);
            var sheetPrefab = _scene.CreatePrefab(ResourceKey).AddComponent<RuntimeSheet>();
            var animation = CreateFailingAnimation();
            sheetPrefab.AnimationContainer.EnterAnimations.Add(new SheetTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject,
                AnimationObject = animation
            });
            await TransitionWaiter.WaitAsync(container.RegisterAsync(ResourceKey, sheetId: ResourceKey));

            var transitionException = await WaitForTransitionExceptionAsync(() =>
                container.ShowAsync(ResourceKey, playAnimation: true));
            Assert.That(transitionException, Is.TypeOf<InvalidOperationException>());
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();

            Assert.That(FindAnimationInstances(), Is.EqualTo(new[] { animation }));
            Assert.That(animation.RectTransform, Is.Null);
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task シートの個別アセットが未設定_既定アニメーションで入退場してインスタンスを破棄する(
            bool hasSettingsAnimation)
        {
            var container = CreateContainer<SheetContainer>(sheetContainer =>
                sheetContainer.AssetLoader = _scene.AssetLoader);
            var sheetPrefab = _scene.CreatePrefab(ResourceKey).AddComponent<RuntimeSheet>();
            var emptyTransition = new SheetTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject
            };
            sheetPrefab.AnimationContainer.EnterAnimations.Add(emptyTransition);
            sheetPrefab.AnimationContainer.ExitAnimations.Add(emptyTransition);
            await TransitionWaiter.WaitAsync(container.RegisterAsync(ResourceKey, sheetId: ResourceKey));
            var sheet = container.Sheets[ResourceKey];
            var settings = UnityScreenNavigatorSettings.Instance;
            var enterField = SerializedField<UnityScreenNavigatorSettings>("_sheetEnterAnimation");
            var exitField = SerializedField<UnityScreenNavigatorSettings>("_sheetExitAnimation");
            var previousEnterAnimation = enterField.GetValue(settings);
            var previousExitAnimation = exitField.GetValue(settings);
            var settingsAnimation = hasSettingsAnimation ? CreateAnimation() : null;
            if (!hasSettingsAnimation)
                _sheetUsingBuiltInAnimations = (RectTransform)sheet.transform;

            try
            {
                enterField.SetValue(settings, settingsAnimation);
                exitField.SetValue(settings, settingsAnimation);
                var showTask = container.ShowAsync(ResourceKey, playAnimation: true).AsTask();
                Assert.That(showTask.IsCompleted, Is.False);
                Assert.That(FindAnimationInstances(), Has.Length.EqualTo(hasSettingsAnimation ? 2 : 1));

                await TransitionWaiter.WaitAsync(showTask);
                Assert.That(sheet.GetComponent<CanvasGroup>().alpha, Is.EqualTo(hasSettingsAnimation ? AfterAlpha : 1f));
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                var expectedInstances = hasSettingsAnimation
                    ? new[] { settingsAnimation }
                    : Array.Empty<SimpleTransitionAnimationObject>();
                Assert.That(FindAnimationInstances(), Is.EqualTo(expectedInstances));

                await TransitionWaiter.WaitAsync(container.HideAsync(playAnimation: true));
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();

                Assert.That(FindAnimationInstances(), Is.EqualTo(expectedInstances));
            }
            finally
            {
                enterField.SetValue(settings, previousEnterAnimation);
                exitField.SetValue(settings, previousExitAnimation);
            }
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

        private FailingTransitionAnimationObject CreateFailingAnimation()
        {
            var animation = ScriptableObject.CreateInstance<FailingTransitionAnimationObject>();
            animation.name = _animationName;
            return animation;
        }

        private static async Task<Exception> WaitForTransitionExceptionAsync(Func<Awaitable> startTransition)
        {
            LogAssert.Expect(LogType.Exception,
                $"InvalidOperationException: {FailingTransitionAnimationObject.SetupFailureMessage}");
            var transitionTask = startTransition().AsTask();
            await TransitionWaiter.WaitUntilAsync(() => transitionTask.IsCompleted,
                "the failed navigation operation to finish");
            return transitionTask.Exception?.GetBaseException();
        }

        private TransitionAnimationObject[] FindAnimationInstances()
        {
            return Resources.FindObjectsOfTypeAll<TransitionAnimationObject>()
                .Where(animation => animation.name.StartsWith(_animationName, StringComparison.Ordinal)
                    || (_sheetUsingBuiltInAnimations != null && animation.RectTransform == _sheetUsingBuiltInAnimations))
                .ToArray();
        }
    }
}
