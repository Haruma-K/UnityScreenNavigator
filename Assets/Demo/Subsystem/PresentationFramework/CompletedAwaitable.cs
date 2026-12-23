using UnityEngine;

namespace Demo.Subsystem.PresentationFramework
{
    public static class CompletedAwaitable
    {
        /// <summary>
        ///     Creates an <see cref="Awaitable" /> that has already completed.
        ///     An <see cref="Awaitable" /> can be awaited only once, so create a new instance for each call.
        /// </summary>
        public static Awaitable Create()
        {
            var completionSource = new AwaitableCompletionSource();
            completionSource.SetResult();
            return completionSource.Awaitable;
        }
    }
}
