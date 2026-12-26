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
            onProgress?.Invoke(0.0f);

            while (time < animation.Duration)
            {
                await Awaitable.NextFrameAsync();
                time = Math.Max(0.0f, Math.Min(animation.Duration, time + Time.unscaledDeltaTime));
                animation.SetTime(time);
                onProgress?.Invoke(time / animation.Duration);
            }
        }
    }
}
