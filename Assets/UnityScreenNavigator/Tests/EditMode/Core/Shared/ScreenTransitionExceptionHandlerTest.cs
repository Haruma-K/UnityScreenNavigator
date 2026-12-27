#nullable enable

using System;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class ScreenTransitionExceptionHandlerTest
    {
        public sealed class ThrowFlattenedExceptions
        {
            [Test]
            public void 遷移例外がない_例外を投げない()
            {
                Assert.DoesNotThrow(() =>
                    ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(Array.Empty<Exception>()));
            }

            [Test]
            public void 遷移例外が1件ある_元の送出元を保持して同じ例外を投げる()
            {
                var originalException = Assert.Throws<InvalidOperationException>(ThrowTransitionException);

                var exception = Assert.Throws<InvalidOperationException>(() =>
                    ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(new[] { originalException }));

                Assert.That(exception, Is.SameAs(originalException));
                Assert.That(exception.StackTrace, Does.Contain(nameof(ThrowTransitionException)));
            }

            [Test]
            public void 入れ子の集約例外がある_平坦化して例外を投げる()
            {
                var firstException = new InvalidOperationException();
                var secondException = new ArgumentException();
                var nestedException = new AggregateException(firstException, new AggregateException(secondException));

                var exception = Assert.Throws<AggregateException>(() =>
                    ScreenTransitionExceptionHandler.ThrowFlattenedExceptions(new[] { nestedException }));

                Assert.That(exception.InnerExceptions, Is.EqualTo(new Exception[] { firstException, secondException }));
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            private static void ThrowTransitionException()
            {
                throw new InvalidOperationException();
            }
        }

        public sealed class CreateContainerDestroyedExceptionFromTransitionExceptions
        {
            private const string ContainerDestroyedMessage =
                "The transition was canceled because the container has been destroyed.";

            [Test]
            public void 遷移例外がキャンセルだけ_内部例外を持たない破棄キャンセルを返す()
            {
                var transitionCancellation = new OperationCanceledException();

                var exception = ScreenTransitionExceptionHandler
                    .CreateContainerDestroyedExceptionFromTransitionExceptions(new[] { transitionCancellation });

                Assert.That(exception, Is.TypeOf<OperationCanceledException>());
                Assert.That(exception.Message, Is.EqualTo(ContainerDestroyedMessage));
                Assert.That(exception.InnerException, Is.Null);
            }

            [Test]
            public void 遷移の失敗とキャンセルが混在する_失敗をまとめた破棄キャンセルを返す()
            {
                var firstException = new InvalidOperationException();
                var secondException = new ArgumentException();
                var transitionExceptions = new Exception[]
                {
                    firstException, new OperationCanceledException(), new AggregateException(secondException)
                };

                var exception = ScreenTransitionExceptionHandler
                    .CreateContainerDestroyedExceptionFromTransitionExceptions(transitionExceptions);

                Assert.That(exception, Is.TypeOf<OperationCanceledException>());
                Assert.That(exception.Message, Is.EqualTo(ContainerDestroyedMessage));
                Assert.That(exception.InnerException, Is.TypeOf<AggregateException>());
                Assert.That(((AggregateException)exception.InnerException!).InnerExceptions,
                    Is.EqualTo(new Exception[] { firstException, secondException }));
            }
        }
    }
}
