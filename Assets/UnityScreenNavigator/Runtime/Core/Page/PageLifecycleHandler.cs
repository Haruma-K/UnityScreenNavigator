using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class PageLifecycleHandler
    {
        private readonly IEnumerable<IPageContainerCallbackReceiver> _callbackReceivers;
        private readonly RectTransform _containerTransform;

        public PageLifecycleHandler(
            RectTransform containerTransform,
            IEnumerable<IPageContainerCallbackReceiver> callbackReceivers
        )
        {
            _containerTransform = containerTransform;
            _callbackReceivers = callbackReceivers;
        }

        public Awaitable AfterLoad(PagePushContext context)
        {
            return context.EnterPage.AfterLoad(_containerTransform);
        }

        public async Awaitable BeforePush(PagePushContext context)
        {
            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                receiver.BeforePush(context.EnterPage, context.ExitPage);

            var restoreExitPageState = context.ExitPage != null ? context.ExitPage.CaptureStateBeforeExit() : null;
            try
            {
                var operations = new List<Awaitable>();
                if (context.ExitPage != null)
                    operations.Add(context.ExitPage.BeforeExit(true, context.EnterPage));

                operations.Add(context.EnterPage.BeforeEnter(true, context.ExitPage));

                await AwaitableExtensions.WhenAll(operations.ToArray());

                // Check it here so that the state of the exit page is restored.
                // If the container is also destroyed, the container cancels the transition instead.
                if (_containerTransform != null && context.EnterPage == null)
                    throw new InvalidOperationException(
                        "Cannot push the page because it was destroyed before the transition was committed.");
            }
            catch
            {
                // The exit page may have been destroyed while waiting.
                if (context.ExitPage != null)
                    restoreExitPageState();
                throw;
            }
        }

        public Awaitable<IReadOnlyList<Exception>> PushAndCollectExceptions(PagePushContext context, bool playAnimation)
        {
            var operations = new List<Func<Awaitable>>();

            if (context.ExitPage != null)
                operations.Add(() => context.ExitPage.Exit(true, playAnimation, context.EnterPage));

            operations.Add(() => context.EnterPage.Enter(true, playAnimation, context.ExitPage));

            return LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke());
        }

        public IReadOnlyList<Exception> AfterPushAndCollectExceptions(PagePushContext context)
        {
            var exceptions = new List<Exception>();

            if (context.ExitPage != null)
                ExecuteAndCollectException(() => context.ExitPage.AfterExit(true, context.EnterPage), exceptions);

            ExecuteAndCollectException(() => context.EnterPage.AfterEnter(true, context.ExitPage), exceptions);

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.AfterPush(context.EnterPage, context.ExitPage), exceptions);

            return exceptions;
        }

        public async Awaitable<IReadOnlyList<Exception>> BeforePopAndCollectExceptions(PagePopContext context)
        {
            var exceptions = new List<Exception>();

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.BeforePop(context.EnterPage, context.ExitPage), exceptions);

            var operations = new List<Func<Awaitable>>();
            foreach (var exitPage in context.ExitPages)
                operations.Add(() => exitPage.BeforeExit(false, context.EnterPage));

            if (context.EnterPage != null)
                operations.Add(() => context.EnterPage.BeforeEnter(false, context.ExitPage));

            exceptions.AddRange(
                await LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke()));
            return exceptions;
        }

        public Awaitable<IReadOnlyList<Exception>> PopAndCollectExceptions(PagePopContext context, bool playAnimation)
        {
            // When popping multiple pages at once, only play the animation for
            // the first page exiting (currently visible) and the page that is coming in.
            var operations = new List<Func<Awaitable>>
            {
                () => context.ExitPage.Exit(false, playAnimation, context.EnterPage)
            };

            if (context.EnterPage != null)
                operations.Add(() => context.EnterPage.Enter(false, playAnimation, context.ExitPage));

            return LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke());
        }

        public IReadOnlyList<Exception> AfterPopAndCollectExceptions(PagePopContext context)
        {
            var exceptions = new List<Exception>();

            foreach (var exitPage in context.ExitPages)
                ExecuteAndCollectException(() => exitPage.AfterExit(false, context.EnterPage), exceptions);

            if (context.EnterPage != null)
                ExecuteAndCollectException(() => context.EnterPage.AfterEnter(false, context.ExitPage), exceptions);

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.AfterPop(context.EnterPage, context.ExitPage), exceptions);

            return exceptions;
        }

        private static void ExecuteAndCollectException(Action execute, List<Exception> exceptions)
        {
            try
            {
                execute();
            }
            catch (Exception exception)
            {
                exceptions.Add(exception);
            }
        }
    }
}