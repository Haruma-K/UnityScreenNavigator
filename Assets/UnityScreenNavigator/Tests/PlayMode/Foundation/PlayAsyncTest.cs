using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityScreenNavigator.Tests.PlayMode.Core.Shared;

namespace UnityScreenNavigator.Tests.PlayMode.Foundation
{
    public class PlayAsyncTest
    {
        [Test]
        public async Task TimeScaleが0でも再生する_開始から再生時間の上限まで進捗を通知する()
        {
            var animation = new FakeAnimation(duration: 0.05f);
            var progress = new List<float>();
            var previousTimeScale = Time.timeScale;
            try
            {
                Time.timeScale = 0f;
                var playback = animation.PlayAsync(progress.Add);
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
