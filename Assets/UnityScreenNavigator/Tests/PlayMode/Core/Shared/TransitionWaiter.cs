using System;
using System.Collections;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityScreenNavigator.Runtime.Foundation.Coroutine;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    internal static class TransitionWaiter
    {
        private const double TimeoutSeconds = 5;

        public static IEnumerator Wait(AsyncProcessHandle handle)
        {
            yield return WaitUntil(() => handle.IsTerminated, "the navigation operation to finish");
            Assert.That(handle.Exception, Is.Null);
            Assert.That(handle.Task.Status, Is.EqualTo(TaskStatus.RanToCompletion));
        }

        public static IEnumerator WaitForFailure<TException>(Func<AsyncProcessHandle> startOperation)
            where TException : Exception
        {
            var manager = CoroutineManager.Instance;
            var previousThrowException = manager.ThrowException;
            AsyncProcessHandle handle;
            try
            {
                // CoroutineManager copies this flag when starting the coroutine.
                manager.ThrowException = false;
                handle = startOperation();
            }
            finally
            {
                manager.ThrowException = previousThrowException;
            }

            yield return WaitUntil(() => handle.IsTerminated, "the rejected navigation operation to finish");
            Assert.That(handle.Task.Exception?.GetBaseException(), Is.TypeOf<TException>());
        }

        public static IEnumerator WaitUntil(Func<bool> condition, string description)
        {
            var deadline = Time.realtimeSinceStartupAsDouble + TimeoutSeconds;
            while (!condition() && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;

            Assert.That(condition(), Is.True, $"Timed out waiting for {description} after {TimeoutSeconds} seconds.");
        }
    }
}
