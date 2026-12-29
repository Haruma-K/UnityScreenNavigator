using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class SimpleTransitionAnimationBehaviourTest
    {
        [Test]
        public void 遅延があり再生時間が0_遅延終了時に終了値に切り替わる()
        {
            const float delay = 1f;
            var screen = new GameObject("Screen", typeof(RectTransform));
            try
            {
                var animation = screen.AddComponent<SimpleTransitionAnimationBehaviour>();
                animation.SetParams(duration: 0f, beforeAlpha: 0f, afterAlpha: 1f);
                using var serializedAnimation = new SerializedObject(animation);
                serializedAnimation.FindProperty("_delay").floatValue = delay;
                serializedAnimation.ApplyModifiedPropertiesWithoutUndo();

                ((ITransitionAnimation)animation).Setup((RectTransform)screen.transform);
                var canvasGroup = screen.GetComponent<CanvasGroup>();
                animation.SetTime(0.5f);
                Assert.That(canvasGroup.alpha, Is.Zero);

                animation.SetTime(delay);
                Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
            }
            finally
            {
                Object.DestroyImmediate(screen);
            }
        }

        [Test]
        public void アニメーションが画面の子にある_指定した画面の透明度を変える()
        {
            var screen = new GameObject("Screen", typeof(RectTransform), typeof(CanvasGroup));
            try
            {
                var animationHost = new GameObject("Animation", typeof(RectTransform));
                animationHost.transform.SetParent(screen.transform, false);
                var animation = animationHost.AddComponent<SimpleTransitionAnimationBehaviour>();
                animation.SetParams(duration: 1f, easeType: EaseType.Linear, beforeAlpha: 0f, afterAlpha: 1f);

                ((ITransitionAnimation)animation).Setup((RectTransform)screen.transform);
                animation.SetTime(0.5f);

                Assert.That(screen.GetComponent<CanvasGroup>().alpha, Is.EqualTo(0.5f).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(screen);
            }
        }
    }
}
