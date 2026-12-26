using System;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    internal sealed class FailingTransitionAnimationObject : TransitionAnimationObject
    {
        internal const string SetupFailureMessage = "Transition animation setup failed.";

        public override float Duration => 1f;

        public override void Setup()
        {
            throw new InvalidOperationException(SetupFailureMessage);
        }

        public override void SetTime(float time)
        {
        }
    }
}
