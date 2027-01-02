using System;
using UnityEngine;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    /// <summary>
    ///     Throws an exception after changing the alpha and layout of the target.
    /// </summary>
    public sealed class FailingTransitionAnimation : TransitionAnimationBehaviour
    {
        private int _playbackUpdateCount;

        // Long enough not to finish before the failure even if a frame takes long.
        public override float Duration => 100f;

        public override void Setup()
        {
        }

        public override void SetTime(float time)
        {
            if (time <= 0f)
                return;

            ChangeAlphaAndLayout();
            _playbackUpdateCount++;

            if (_playbackUpdateCount == 2)
                throw new InvalidOperationException("SetTime failed.");
        }

        private void ChangeAlphaAndLayout()
        {
            RectTransform.GetComponent<CanvasGroup>().alpha = 0.5f;
            RectTransform.anchoredPosition = Vector2.left * 100f;
            RectTransform.localScale = Vector3.one * 0.5f;
        }
    }
}
