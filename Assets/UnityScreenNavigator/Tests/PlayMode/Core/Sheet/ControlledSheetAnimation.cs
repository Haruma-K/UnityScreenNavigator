using System;
using UnityScreenNavigator.Runtime.Core.Shared;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Sheet
{
    public sealed class ControlledSheetAnimation : TransitionAnimationBehaviour
    {
        private float _duration = 1f;
        private bool _completeOnNextUpdate;

        public override float Duration => _duration;
        internal event Action SetupPerformed;
        internal event Action Completed;

        public override void Setup() => SetupPerformed?.Invoke();

        internal void CompleteOnNextUpdate() => _completeOnNextUpdate = true;

        public override void SetTime(float time)
        {
            // Keep the end ahead of playback until the test requests the final frame.
            if (!_completeOnNextUpdate)
            {
                _duration = time + 1f;
                return;
            }

            _duration = time;
            Completed?.Invoke();
        }
    }
}
