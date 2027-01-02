using NUnit.Framework;
using UnityEngine;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class SimpleTransitionAnimationBehaviourTest
    {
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
