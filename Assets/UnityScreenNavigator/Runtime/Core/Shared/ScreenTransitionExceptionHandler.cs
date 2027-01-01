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

        internal static OperationCanceledException CreateContainerDestroyedException()
        {
            return new OperationCanceledException(
                "The transition was canceled because the container has been destroyed.");
        }
    }
}
