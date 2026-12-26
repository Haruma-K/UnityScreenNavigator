using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class SimpleTransitionAnimationObjectTest
    {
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
