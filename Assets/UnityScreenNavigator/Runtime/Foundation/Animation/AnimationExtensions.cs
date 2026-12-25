using System;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal static class AnimationExtensions
    {
        internal static async Awaitable PlayAsync(this IAnimation animation, IProgress<float> progress = null)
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
