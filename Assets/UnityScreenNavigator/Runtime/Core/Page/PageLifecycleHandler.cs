using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Page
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
            foreach (var receiver in _callbackReceivers)
                receiver.BeforePush(context.EnterPage, context.ExitPage);

            var operations = new List<Awaitable>();
            if (context.ExitPage != null)
                operations.Add(context.ExitPage.BeforeExit(true, context.EnterPage));

            operations.Add(context.EnterPage.BeforeEnter(true, context.ExitPage));

            await AwaitableExtensions.WhenAll(operations.ToArray());
        }

        public async Awaitable Push(PagePushContext context, bool playAnimation)
        {
            var operations = new List<Awaitable>();

            if (context.ExitPage != null)
                operations.Add(context.ExitPage.Exit(true, playAnimation, context.EnterPage).LogExceptionsAndContinue());

            operations.Add(context.EnterPage.Enter(true, playAnimation, context.ExitPage).LogExceptionsAndContinue());

            await AwaitableExtensions.WhenAll(operations.ToArray());
        }

        public void AfterPush(PagePushContext context)
        {
            if (context.ExitPage != null)
                context.ExitPage.AfterExit(true, context.EnterPage);

            context.EnterPage.AfterEnter(true, context.ExitPage);

            foreach (var receiver in _callbackReceivers)
                receiver.AfterPush(context.EnterPage, context.ExitPage);
        }

        public async Awaitable AfterPushAsync(PagePushContext context)
        {
            if (context.IsExitPageStacked || context.ExitPage == null)
                return;

            await context.ExitPage.BeforeRelease();
        }

        public async Awaitable BeforePop(PagePopContext context)
        {
            foreach (var receiver in _callbackReceivers)
                receiver.BeforePop(context.EnterPage, context.ExitPage);

            var operations = new List<Awaitable>();
            foreach (var exitModal in context.ExitPages)
                operations.Add(exitModal.BeforeExit(false, context.EnterPage));

            if (context.EnterPage != null)
                operations.Add(context.EnterPage.BeforeEnter(false, context.ExitPage));

            await AwaitableExtensions.WhenAll(operations.ToArray());
        }

        public async Awaitable Pop(PagePopContext context, bool playAnimation)
        {
            // When popping multiple pages at once, only play the animation for
            // the first page exiting (currently visible) and the page that is coming in.
            var operations = new List<Awaitable>
            {
                context.ExitPage.Exit(false, playAnimation, context.EnterPage).LogExceptionsAndContinue()
            };

            if (context.EnterPage != null)
                operations.Add(context.EnterPage.Enter(false, playAnimation, context.ExitPage).LogExceptionsAndContinue());

            await AwaitableExtensions.WhenAll(operations.ToArray());
        }

        public void AfterPop(PagePopContext context)
        {
            foreach (var exitModal in context.ExitPages)
                exitModal.AfterExit(false, context.EnterPage);
            if (context.EnterPage != null)
                context.EnterPage.AfterEnter(false, context.ExitPage);

            foreach (var receiver in _callbackReceivers)
                receiver.AfterPop(context.EnterPage, context.ExitPage);
        }

        public async Awaitable AfterPopAsync(PagePopContext context)
        {
            foreach (var exitPage in context.ExitPages)
            {
                // The container used to own the cleanup coroutine.
                if (_containerTransform == null)
                    return;

                await exitPage.BeforeRelease();
            }
        }
    }
}