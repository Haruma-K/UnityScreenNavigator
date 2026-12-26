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

        [TestCase(nameof(UnityScreenNavigator.Page))]
        [TestCase(nameof(UnityScreenNavigator.Modal))]
        [TestCase(nameof(UnityScreenNavigator.Sheet))]
        public void 判定後に相手の正規表現を変更する_新しい正規表現で判定する(string screenType)
        {
            var transition = CreateTransition(screenType, CreateAnimation());
            transition.SetPartnerRegex("^old$");
            Assert.That(transition.IsValid("old"), Is.True);

            transition.SetPartnerRegex("^new$");

            Assert.That(transition.IsValid("new"), Is.True);
            Assert.That(transition.IsValid("old"), Is.False);
        }

        [TestCase(nameof(UnityScreenNavigator.Page), "")]
        [TestCase(nameof(UnityScreenNavigator.Page), null)]
        [TestCase(nameof(UnityScreenNavigator.Modal), "")]
        [TestCase(nameof(UnityScreenNavigator.Modal), null)]
        [TestCase(nameof(UnityScreenNavigator.Sheet), "")]
        [TestCase(nameof(UnityScreenNavigator.Sheet), null)]
        public void 判定後に相手の正規表現を解除する_相手を問わず有効になる(string screenType, string partnerRegex)
        {
            var transition = CreateTransition(screenType, CreateAnimation());
            transition.SetPartnerRegex("^old$");
            Assert.That(transition.IsValid("old"), Is.True);

            transition.SetPartnerRegex(partnerRegex);

            Assert.That(transition.IsValid("other"), Is.True);
            Assert.That(transition.IsValid(null), Is.True);
        }

        [TestCase(nameof(UnityScreenNavigator.Page))]
        [TestCase(nameof(UnityScreenNavigator.Modal))]
        [TestCase(nameof(UnityScreenNavigator.Sheet))]
        public void オブジェクト型のアニメーションを判定する_元のインスタンスだけが残る(string screenType)
        {
            var animation = CreateAnimation();
            var transition = CreateTransition(screenType, animation);

            Assert.That(transition.IsValid(null), Is.True);
            Assert.That(FindAnimationInstances(), Is.EqualTo(new[] { animation }));
        }

        [TestCase(nameof(UnityScreenNavigator.Page))]
        [TestCase(nameof(UnityScreenNavigator.Modal))]
        [TestCase(nameof(UnityScreenNavigator.Sheet))]
        public void オブジェクト型のアニメーションが未設定_無効と判定する(string screenType)
        {
            var transition = CreateTransition(screenType, null);

            Assert.That(transition.IsValid(null), Is.False);
            Assert.That(transition.GetAnimation(), Is.Null);
        }

        [TestCase(nameof(UnityScreenNavigator.Page))]
        [TestCase(nameof(UnityScreenNavigator.Modal))]
        [TestCase(nameof(UnityScreenNavigator.Sheet))]
        public void オブジェクト型のアニメーションを取得する_元のアセットを複製する(string screenType)
        {
            var animation = CreateAnimation();
            var transition = CreateTransition(screenType, animation);

            var clone = transition.GetAnimation();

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

        private static (Action<string> SetPartnerRegex, Func<string, bool> IsValid, Func<ITransitionAnimation> GetAnimation)
            CreateTransition(string screenType, TransitionAnimationObject animation)
        {
            switch (screenType)
            {
                case nameof(UnityScreenNavigator.Page):
                    var pageContainer = new PageTransitionAnimationContainer();
                    var pageTransition = new PageTransitionAnimationContainer.TransitionAnimation
                    {
                        AssetType = AnimationAssetType.ScriptableObject,
                        AnimationObject = animation
                    };
                    pageContainer.PushEnterAnimations.Add(pageTransition);
                    return (regex => pageTransition.PartnerPageIdentifierRegex = regex, pageTransition.IsValid,
                        () => pageContainer.GetAnimation(true, true, null));

                case nameof(UnityScreenNavigator.Modal):
                    var modalContainer = new ModalTransitionAnimationContainer();
                    var modalTransition = new ModalTransitionAnimationContainer.TransitionAnimation
                    {
                        AssetType = AnimationAssetType.ScriptableObject,
                        AnimationObject = animation
                    };
                    modalContainer.EnterAnimations.Add(modalTransition);
                    return (regex => modalTransition.PartnerModalIdentifierRegex = regex, modalTransition.IsValid,
                        () => modalContainer.GetAnimation(true, null));

                case nameof(UnityScreenNavigator.Sheet):
                    var sheetContainer = new SheetTransitionAnimationContainer();
                    var sheetTransition = new SheetTransitionAnimationContainer.TransitionAnimation
                    {
                        AssetType = AnimationAssetType.ScriptableObject,
                        AnimationObject = animation
                    };
                    sheetContainer.EnterAnimations.Add(sheetTransition);
                    return (regex => sheetTransition.PartnerSheetIdentifierRegex = regex, sheetTransition.IsValid,
                        () => sheetContainer.GetAnimation(true, null));

                default:
                    throw new ArgumentOutOfRangeException(nameof(screenType));
            }
        }
    }
}
