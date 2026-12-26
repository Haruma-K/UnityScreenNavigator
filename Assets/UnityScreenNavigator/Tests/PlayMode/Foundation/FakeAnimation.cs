using System.Collections.Generic;

namespace UnityScreenNavigator.Tests.PlayMode.Foundation
{
    public class FakeAnimation : IAnimation
    {
        public List<float> Times { get; } = new();
        public float Duration { get; }

        public FakeAnimation(float duration)
        {
            Duration = duration;
        }

        public void SetTime(float time)
        {
            Times.Add(time);
        }
    }
}
