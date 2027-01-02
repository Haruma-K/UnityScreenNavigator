#nullable enable

using System;
using System.Threading.Tasks;
using NUnit.Framework;

namespace UnityScreenNavigator.Tests.EditMode.Foundation.Awaitable
{
    public sealed class AwaitableExtensionsTest
    {
        public sealed class CombineExceptions
        {
            [Test]
            public void キャンセルだけがある_入力順で最初のキャンセルを返す()
            {
                var cancellation = new OperationCanceledException();
                var expectedCancellation = new TaskCanceledException();
                var cancellations = new OperationCanceledException[] { expectedCancellation, cancellation };

                var exception = AwaitableExtensions.CombineExceptions(cancellations);

                Assert.That(exception, Is.SameAs(expectedCancellation));
            }

            [Test]
            public void 通常例外が複数件_通常例外を入力順に集約する()
            {
                var firstException = new InvalidOperationException();
                var lastException = new ArgumentException();
                var cancellation = new TaskCanceledException();
                var exceptions = new Exception[] { firstException, cancellation, lastException };
                var expectedExceptions = new Exception[] { firstException, lastException };

                var aggregateException = AwaitableExtensions.CombineExceptions(exceptions) as AggregateException;

                Assert.That(aggregateException?.InnerExceptions, Is.EqualTo(expectedExceptions));
            }
        }
    }
}
