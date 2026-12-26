#nullable enable

using System;
using System.Threading.Tasks;
using NUnit.Framework;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class LifecycleEventExecutorTest
    {
        public sealed class CombineExceptions
        {
            [Test]
            public void 入力がnull_nullを返す()
            {
                var exception = LifecycleEventExecutor.CombineExceptions(null!);

                Assert.That(exception, Is.Null);
            }

            [Test]
            public void 入力が空_nullを返す()
            {
                var exception = LifecycleEventExecutor.CombineExceptions(Array.Empty<Exception>());

                Assert.That(exception, Is.Null);
            }

            [Test]
            public void 通常例外が1件_同じ例外を返す()
            {
                var expectedException = new InvalidOperationException();

                var exception = LifecycleEventExecutor.CombineExceptions(new[] { expectedException });

                Assert.That(exception, Is.SameAs(expectedException));
            }

            [Test]
            public void AggregateExceptionが1件_平坦化せず同じ例外を返す()
            {
                var expectedException = new AggregateException(new AggregateException(new InvalidOperationException()));

                var exception = LifecycleEventExecutor.CombineExceptions(new[] { expectedException });

                Assert.That(exception, Is.SameAs(expectedException));
            }

            [Test]
            public void キャンセルだけが1件_同じキャンセルを返す()
            {
                var expectedCancellation = new OperationCanceledException();

                var exception = LifecycleEventExecutor.CombineExceptions(new[] { expectedCancellation });

                Assert.That(exception, Is.SameAs(expectedCancellation));
            }

            [Test]
            public void キャンセルだけが複数件_入力順で最初のキャンセルを返す()
            {
                var firstCancellation = new TaskCanceledException();
                var secondCancellation = new OperationCanceledException();

                var exception = LifecycleEventExecutor.CombineExceptions(new[] { firstCancellation, secondCancellation });

                Assert.That(exception, Is.SameAs(firstCancellation));
            }

            [Test]
            public void 通常例外が複数件_入れ子を保って入力順に集約する()
            {
                var firstException = new InvalidOperationException();
                var nestedException = new AggregateException(new InvalidOperationException());
                var lastException = new ArgumentException();

                var aggregateException = LifecycleEventExecutor.CombineExceptions(
                    new Exception[] { firstException, nestedException, lastException }) as AggregateException;

                Assert.That(aggregateException?.InnerExceptions,
                    Is.EqualTo(new Exception[] { firstException, nestedException, lastException }));
            }

            [Test]
            public void 複数の通常例外とキャンセルが混在する_通常例外だけを入力順に集約する()
            {
                var firstException = new InvalidOperationException();
                var secondException = new ArgumentException();
                var cancellation = new TaskCanceledException();

                var aggregateException = LifecycleEventExecutor.CombineExceptions(
                    new Exception[] { firstException, cancellation, secondException }) as AggregateException;

                Assert.That(aggregateException?.InnerExceptions,
                    Is.EqualTo(new Exception[] { firstException, secondException }));
            }

            [Test]
            public void 通常例外1件とキャンセルが混在する_同じ通常例外を返す()
            {
                var expectedException = new InvalidOperationException();
                var cancellation = new OperationCanceledException();

                var exception = LifecycleEventExecutor.CombineExceptions(new Exception[] { cancellation, expectedException });

                Assert.That(exception, Is.SameAs(expectedException));
            }
        }
    }
}
