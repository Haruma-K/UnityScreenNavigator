using System;
using System.Collections;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Shared
{
    internal static class TransitionWaiter
    {
        private const double TimeoutSeconds = 5;

        // An Awaitable can be awaited only once. Pass a Task when the test also reads the state of the operation.
        public static IEnumerator Wait(Awaitable operation) => Wait(operation.AsTask());

        public static IEnumerator Wait<T>(Awaitable<T> operation) => Wait(operation.AsTask());

        public static IEnumerator Wait(Task operation)
        {
            yield return WaitUntil(() => operation.IsCompleted, "the navigation operation to finish");
            Assert.That(operation.Exception, Is.Null);
            Assert.That(operation.Status, Is.EqualTo(TaskStatus.RanToCompletion));
        }

        public static IEnumerator WaitForFailure<TException>(Func<Awaitable> startOperation)
            where TException : Exception
        {
            // The container logs the exception in addition to passing it to the awaiting caller.
            LogAssert.Expect(LogType.Exception, new Regex(typeof(TException).Name));
            var operation = startOperation().AsTask();

            yield return WaitUntil(() => operation.IsCompleted, "the rejected navigation operation to finish");
            Assert.That(operation.Exception?.GetBaseException(), Is.TypeOf<TException>());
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
