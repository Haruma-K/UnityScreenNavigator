using System;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal static class AnimationExtensions
    {
        internal static async Awaitable PlayAsync(this IAnimation animation, Action<float> onProgress = null)
        {
            var time = 0.0f;
            animation.SetTime(time);

            while (time < animation.Duration)
            {
                await Awaitable.NextFrameAsync();
                time = Math.Max(0.0f, Math.Min(animation.Duration, time + Time.unscaledDeltaTime));
                animation.SetTime(time);

                if (onProgress == null)
                    continue;

                var progress = time / animation.Duration;
                if (progress > 0.0f && progress < 1.0f)
                    onProgress(progress);
            }
        }
    }
}
