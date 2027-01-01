#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace UnityScreenNavigator
{
    internal static class ScreenTransitionExceptionHandler
    {
        /// <summary>
        ///     Throws the exception returned by <see cref="LifecycleEventExecutor.CombineExceptions" />,
        ///     flattening it if it is an <see cref="AggregateException" />.
        /// </summary>
        internal static void ThrowFlattenedExceptions(IReadOnlyList<Exception> exceptions)
        {
            var exception = LifecycleEventExecutor.CombineExceptions(exceptions);
            if (exception == null)
                return;

            if (exception is AggregateException aggregateException)
                throw aggregateException.Flatten();

            ExceptionDispatchInfo.Capture(exception).Throw();
        }

        /// <summary>
        ///     If the container is destroyed during a transition, the caller receives only this exception.
        ///     If the transition failed, <see cref="Exception.InnerException" /> holds the flattened exception.
        /// </summary>
        internal static OperationCanceledException CreateContainerDestroyedExceptionFromTransitionExceptions(
            IReadOnlyList<Exception> transitionExceptions)
        {
            try
            {
                ThrowFlattenedExceptions(transitionExceptions);
            }
            catch (OperationCanceledException)
            {
                // The exception created below represents the cancellation, so there is no failure to add.
            }
            catch (Exception exception)
            {
                return CreateContainerDestroyedException(exception);
            }

            return CreateContainerDestroyedException();
        }

        internal static OperationCanceledException CreateContainerDestroyedException(Exception? innerException = null)
        {
            return new OperationCanceledException(
                "The transition was canceled because the container has been destroyed.", innerException);
        }
    }
}
