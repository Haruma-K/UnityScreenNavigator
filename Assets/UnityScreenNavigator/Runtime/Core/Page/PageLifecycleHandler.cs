using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class PageLifecycleHandler
    {
        private readonly IEnumerable<IPageContainerCallbackReceiver> _callbackReceivers;
        private readonly Func<bool> _isContainerDestroyed;

        public PageLifecycleHandler(
            IEnumerable<IPageContainerCallbackReceiver> callbackReceivers,
            Func<bool> isContainerDestroyed
        )
        {
            _callbackReceivers = callbackReceivers;
            _isContainerDestroyed = isContainerDestroyed;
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
                    operations.Add(context.ExitPage.BeforeExit(push: true, visible: true));

                operations.Add(context.EnterPage.BeforeEnter(true));

                await AwaitableExtensions.WhenAll(operations.ToArray());

                // If the container is destroyed, the container cancels the transition.
                // The transform remains if only the component of the container is destroyed.
                if (_isContainerDestroyed())
                    return;

                // Check it here so that the state of the exit page is restored.
                if (context.EnterPage == null)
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

        internal async Awaitable<IReadOnlyList<Exception>> ExecutePush(PagePushContext context, bool playAnimation)
        {
            var exceptions = new List<Exception>();
            exceptions.AddRange(await PushAndCollectExceptions(context, playAnimation));
            if (!_isContainerDestroyed())
                exceptions.AddRange(AfterPushAndCollectExceptions(context));

            return exceptions;
        }

        internal async Awaitable<IReadOnlyList<Exception>> ExecutePop(PagePopContext context, bool playAnimation)
        {
            var exceptions = new List<Exception>();
            exceptions.AddRange(await BeforePopAndCollectExceptions(context));
            if (!_isContainerDestroyed())
                exceptions.AddRange(await PopAndCollectExceptions(context, playAnimation));
            if (!_isContainerDestroyed())
                exceptions.AddRange(AfterPopAndCollectExceptions(context));

            return exceptions;
        }

        private Awaitable<IReadOnlyList<Exception>> PushAndCollectExceptions(PagePushContext context, bool playAnimation)
        {
            var operations = new List<Func<Awaitable>>();

            if (context.ExitPage != null)
                operations.Add(() => context.ExitPage.Exit(true, playAnimation, context.EnterPage));

            operations.Add(() => context.EnterPage.Enter(true, playAnimation, context.ExitPage));

            return LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke());
        }

        private IReadOnlyList<Exception> AfterPushAndCollectExceptions(PagePushContext context)
        {
            var exceptions = new List<Exception>();

            if (context.ExitPage != null)
                ExecuteAndCollectException(() => context.ExitPage.AfterExit(true), exceptions);

            if (context.EnterPage != null)
                ExecuteAndCollectException(() => context.EnterPage.AfterEnter(true), exceptions);

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.AfterPush(context.EnterPage, context.ExitPage), exceptions);

            return exceptions;
        }

        private async Awaitable<IReadOnlyList<Exception>> BeforePopAndCollectExceptions(PagePopContext context)
        {
            var exceptions = new List<Exception>();

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.BeforePop(context.EnterPage, context.ExitPage), exceptions);

            var operations = new List<Func<Awaitable>>();
            foreach (var exitPage in context.ExitPages)
                operations.Add(() =>
                    exitPage.BeforeExit(push: false, visible: ReferenceEquals(exitPage, context.ExitPage)));

            if (context.EnterPage != null)
                operations.Add(() => context.EnterPage.BeforeEnter(false));

            exceptions.AddRange(
                await LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke()));
            return exceptions;
        }

        private Awaitable<IReadOnlyList<Exception>> PopAndCollectExceptions(PagePopContext context, bool playAnimation)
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

        private IReadOnlyList<Exception> AfterPopAndCollectExceptions(PagePopContext context)
        {
            var exceptions = new List<Exception>();

            foreach (var exitPage in context.ExitPages)
                ExecuteAndCollectException(() => exitPage.AfterExit(false), exceptions);

            if (context.EnterPage != null)
                ExecuteAndCollectException(() => context.EnterPage.AfterEnter(false), exceptions);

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