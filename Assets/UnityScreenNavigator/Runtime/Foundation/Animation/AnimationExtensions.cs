using System;
using UnityEngine;

namespace UnityScreenNavigator.Runtime.Foundation.Animation
{
    internal static class AnimationExtensions
    {
        internal static Awaitable PlayAsync(this IAnimation animation, IProgress<float> progress = null)
        {
            return PlayUntilFinishedAsync(animation, progress).LogExceptionsAndContinue();
        }

        private static async Awaitable PlayUntilFinishedAsync(IAnimation animation, IProgress<float> progress)
        {
            var player = new AnimationPlayer(animation);
            var dispatcher = UpdateDispatcher.Instance;
            dispatcher.Register(player);
            try
            {
                progress?.Report(0.0f);
                player.Play();
                while (!player.IsFinished)
                {
                    await Awaitable.NextFrameAsync();
                    player.UpdateException?.Throw();
                    if (dispatcher == null)
                        throw new OperationCanceledException();

                    progress?.Report(player.Time / animation.Duration);
                }
            }
            finally
            {
                if (dispatcher != null)
                    dispatcher.Unregister(player);
            }
        }
    }
}
