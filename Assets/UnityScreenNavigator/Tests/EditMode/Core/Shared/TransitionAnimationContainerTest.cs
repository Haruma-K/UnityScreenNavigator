using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class TransitionAnimationContainerTest
    {
        private string _animationName;

        [SetUp]
        public void SetUp()
        {
            _animationName = Guid.NewGuid().ToString();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var animation in FindAnimationInstances())
                Object.DestroyImmediate(animation);
        }

        [Test]
        public void 判定後に相手の正規表現を変更する_新しい正規表現で判定する()
        {
            var (_, transition) = CreatePagePushEnterTransition(CreateAnimation());
            transition.PartnerPageIdentifierRegex = "^old$";
            Assert.That(transition.IsValid("old"), Is.True);

            transition.PartnerPageIdentifierRegex = "^new$";

            Assert.That(transition.IsValid("new"), Is.True);
            Assert.That(transition.IsValid("old"), Is.False);
        }

        [Test]
        public void オブジェクト型のアニメーションを取得する_元のアセットを複製する()
        {
            var animation = CreateAnimation();
            var (pageContainer, transition) = CreatePagePushEnterTransition(animation);

            Assert.That(transition.IsValid(null), Is.True);
            Assert.That(FindAnimationInstances(), Is.EqualTo(new[] { animation }));

            var clone = pageContainer.GetAnimation(true, true, null);

            Assert.That(clone, Is.TypeOf<SimpleTransitionAnimationObject>());
            Assert.That(clone, Is.Not.SameAs(animation));
            Assert.That(FindAnimationInstances(), Is.EquivalentTo(new ITransitionAnimation[] { animation, clone }));
        }

        [Test]
        public void 背景のオブジェクト型アニメーションが未設定_取得結果が空になる()
        {
            var transition = new ModalBackdropTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject
            };

            Assert.That(transition.GetAnimation(), Is.Null);
        }

        private SimpleTransitionAnimationObject CreateAnimation()
        {
            var animation = ScriptableObject.CreateInstance<SimpleTransitionAnimationObject>();
            animation.name = _animationName;
            return animation;
        }

        private SimpleTransitionAnimationObject[] FindAnimationInstances()
        {
            return Resources.FindObjectsOfTypeAll<SimpleTransitionAnimationObject>()
                .Where(animation => animation.name.StartsWith(_animationName, StringComparison.Ordinal))
                .ToArray();
        }

        private static (PageTransitionAnimationContainer, PageTransitionAnimationContainer.TransitionAnimation)
            CreatePagePushEnterTransition(TransitionAnimationObject animation)
        {
            var pageContainer = new PageTransitionAnimationContainer();
            var pageTransition = new PageTransitionAnimationContainer.TransitionAnimation
            {
                AssetType = AnimationAssetType.ScriptableObject,
                AnimationObject = animation
            };
            pageContainer.PushEnterAnimations.Add(pageTransition);
            return (pageContainer, pageTransition);
        }
    }
}
