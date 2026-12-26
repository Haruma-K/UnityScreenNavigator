using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;

namespace UnityScreenNavigator.Tests.PlayMode.Foundation
{
    public sealed class AnimationExtensionsTest
    {
        public sealed class PlayAsync
        {
            [Test]
            public async Task TimeScaleが0でも再生する_開始から再生時間の上限まで進捗を通知する()
            {
                var animation = new FakeAnimation(duration: 0.25f);
                var progress = new List<float>();
                var unscaledDeltaTimes = new List<float>();
                var previousTimeScale = Time.timeScale;
                try
                {
                    Time.timeScale = 0f;
                    var playback = animation.PlayAsync(progressValue =>
                    {
                        progress.Add(progressValue);
                        unscaledDeltaTimes.Add(Time.unscaledDeltaTime);
                    });
                    var initialTimes = animation.Times.ToArray();
                    var initialProgress = progress.ToArray();

                    await TransitionWaiter.WaitAsync(playback);

                    Assert.That(initialTimes, Is.EqualTo(new[] { 0f }));
                    Assert.That(initialProgress, Is.EqualTo(new[] { 0f }));
                    Assert.That(animation.Times, Is.All.InRange(0f, animation.Duration));
                    Assert.That(animation.Times, Is.Ordered);
                    Assert.That(animation.Times.Last(), Is.EqualTo(animation.Duration));
                    Assert.That(progress, Is.EqualTo(animation.Times.Select(time => time / animation.Duration)));
                    Assert.That(progress.Last(), Is.EqualTo(1f));

                    for (var frameIndex = 1; frameIndex < animation.Times.Count; frameIndex++)
                    {
                        var expectedTime = Mathf.Clamp(animation.Times[frameIndex - 1] + unscaledDeltaTimes[frameIndex],
                            0f, animation.Duration);
                        Assert.That(animation.Times[frameIndex], Is.EqualTo(expectedTime).Within(1e-6f),
                            $"Animation time at playback frame {frameIndex}.");
                    }
                }
                finally
                {
                    Time.timeScale = previousTimeScale;
                }
            }

            [Test]
            public async Task 再生時間が0以下のアニメーションを再生する_初期時刻と進捗0を適用して完了する(
                [Values(0f, -1f)] float duration)
            {
                var animation = new FakeAnimation(duration);
                var progress = new List<float>();
                var playback = animation.PlayAsync(progress.Add);
                var completedAtStart = playback.IsCompleted;

                await TransitionWaiter.WaitAsync(playback);

                Assert.That(completedAtStart, Is.True);
                Assert.That(animation.Times, Is.EqualTo(new[] { 0f }));
                Assert.That(progress, Is.EqualTo(new[] { 0f }));
            }
        }
    }
}
