#nullable enable

using UnityEngine;

namespace UnityScreenNavigator
{
    public static class AwaitableUtility
    {
        /// <summary>
        ///     Returns an <see cref="Awaitable" /> that has already completed.
        ///     An <see cref="Awaitable" /> can be awaited only once, so every call returns a new instance.
        /// </summary>
        public static Awaitable Completed()
        {
            var completionSource = new AwaitableCompletionSource();
            completionSource.SetResult();
            return completionSource.Awaitable;
        }
    }
}
