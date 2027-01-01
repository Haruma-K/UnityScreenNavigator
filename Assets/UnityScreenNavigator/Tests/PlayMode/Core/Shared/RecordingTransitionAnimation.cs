using System;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    public sealed class RecordingTransitionAnimation : TransitionAnimationBehaviour
    {
        public override float Duration => 0.1f;
        public float LastTime { get; private set; }
        public int IntermediateTimeSampleCount { get; private set; }
        public bool SetupCalled { get; private set; }
        internal event Action SetupPerformed;

        public override void Setup()
        {
            SetupCalled = true;
            SetupPerformed?.Invoke();
        }

        public override void SetTime(float time)
        {
            LastTime = time;
            if (time > 0f && time < Duration)
                IntermediateTimeSampleCount++;
        }
    }
}
