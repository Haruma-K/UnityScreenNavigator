using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class SimpleTransitionAnimationObjectTest
    {
        [TestCase(0f)]
        [TestCase(-0.25f)]
        public void 遅延があり再生時間が0以下_合計時間で終了値に切り替わる(float duration)
        {
            const float delay = 1f;
            var animation = SimpleTransitionAnimationObject.CreateInstance(duration: duration, beforeAlpha: 0f,
                afterAlpha: 1f);
            var gameObject = new GameObject("Animated UI", typeof(RectTransform));
            try
            {
                using var serializedAnimation = new SerializedObject(animation);
                serializedAnimation.FindProperty("_delay").floatValue = delay;
                serializedAnimation.ApplyModifiedPropertiesWithoutUndo();

                ((ITransitionAnimation)animation).Setup((RectTransform)gameObject.transform);
                var canvasGroup = gameObject.GetComponent<CanvasGroup>();
                animation.SetTime(0.5f);
                Assert.That(canvasGroup.alpha, Is.Zero);

                animation.SetTime(delay + duration);
                Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
                Object.DestroyImmediate(animation);
            }
        }

        [Test]
        public void 遅延と再生時間の合計が0_時刻0で終了値を適用する()
        {
            var animation = SimpleTransitionAnimationObject.CreateInstance(duration: -1f, beforeAlpha: 0f,
                afterAlpha: 1f);
            var gameObject = new GameObject("Animated UI", typeof(RectTransform));
            try
            {
                using var serializedAnimation = new SerializedObject(animation);
                serializedAnimation.FindProperty("_delay").floatValue = 1f;
                serializedAnimation.ApplyModifiedPropertiesWithoutUndo();

                ((ITransitionAnimation)animation).Setup((RectTransform)gameObject.transform);
                animation.SetTime(0f);

                Assert.That(gameObject.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
                Object.DestroyImmediate(animation);
            }
        }

        [Test]
        public void 遅延がある_遅延を含む再生時間で最終状態に到達する()
        {
            const float delay = 0.25f;
            const float duration = 0.5f;
            const float afterAlpha = 0.75f;
            var animation = SimpleTransitionAnimationObject.CreateInstance(duration: duration, easeType: EaseType.Linear,
                beforeAlpha: 0f, afterAlpha: afterAlpha);
            var gameObject = new GameObject("Animated UI", typeof(RectTransform));
            try
            {
                using var serializedAnimation = new SerializedObject(animation);
                serializedAnimation.FindProperty("_delay").floatValue = delay;
                serializedAnimation.ApplyModifiedPropertiesWithoutUndo();

                ((ITransitionAnimation)animation).Setup((RectTransform)gameObject.transform);
                animation.SetTime(animation.Duration);

                Assert.That(animation.Duration, Is.EqualTo(delay + duration));
                Assert.That(gameObject.GetComponent<CanvasGroup>().alpha, Is.EqualTo(afterAlpha));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
                Object.DestroyImmediate(animation);
            }
        }
    }
}
