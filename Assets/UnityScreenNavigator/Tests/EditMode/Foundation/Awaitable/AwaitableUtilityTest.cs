#nullable enable

using System.Threading.Tasks;
using NUnit.Framework;

namespace UnityScreenNavigator.Tests.EditMode.Foundation.Awaitable
{
    public sealed class AwaitableUtilityTest
    {
        public sealed class Completed
        {
            [Test]
            public async Task 複数回呼ぶ_完了済みの別インスタンスを毎回返す()
            {
                var firstAwaitable = AwaitableUtility.Completed();
                var secondAwaitable = AwaitableUtility.Completed();

                Assert.That(firstAwaitable, Is.Not.SameAs(secondAwaitable));
                Assert.That(firstAwaitable.IsCompleted, Is.True);
                Assert.That(secondAwaitable.IsCompleted, Is.True);
                await firstAwaitable;
                await secondAwaitable;
            }
        }
    }
}
