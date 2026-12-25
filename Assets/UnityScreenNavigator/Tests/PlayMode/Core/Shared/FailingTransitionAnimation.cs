using System;
using UnityEngine;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    public enum TransitionAnimationFailurePoint
    {
        Setup,
        SetTime
    }

    /// <summary>
    ///     Throws an exception after changing the alpha and layout of the target.
    /// </summary>
    public sealed class FailingTransitionAnimation : TransitionAnimationBehaviour
    {
        public static readonly TransitionAnimationFailurePoint[] FailurePoints =
        {
            TransitionAnimationFailurePoint.Setup, TransitionAnimationFailurePoint.SetTime
        };

        private int _playbackUpdateCount;

        // Serialized so that the value is copied when a prefab is instantiated.
        [field: SerializeField] public TransitionAnimationFailurePoint FailurePoint { get; set; }

        // Long enough not to finish before the failure even if a frame takes long.
        public override float Duration => 100f;

        public override void Setup()
        {
            if (FailurePoint != TransitionAnimationFailurePoint.Setup)
                return;

            ChangeAlphaAndLayout();
            throw new InvalidOperationException("Setup failed.");
        }

        public override void SetTime(float time)
        {
            if (time <= 0f)
                return;

            ChangeAlphaAndLayout();
            _playbackUpdateCount++;

            // Fail on the second update because the progress reported at the start may arrive after the first one.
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
