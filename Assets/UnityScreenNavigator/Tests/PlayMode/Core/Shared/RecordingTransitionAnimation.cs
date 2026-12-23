using UnityScreenNavigator.Runtime.Core.Shared;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    public sealed class RecordingTransitionAnimation : TransitionAnimationBehaviour
    {
        public override float Duration => 0.1f;
        public float LastTime { get; private set; }
        public bool SetupCalled { get; private set; }

        public override void Setup()
        {
            SetupCalled = true;
        }

        public override void SetTime(float time)
        {
            LastTime = time;
        }
    }
}
