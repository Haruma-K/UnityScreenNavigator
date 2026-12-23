using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Sheet
{
    internal sealed class SheetLifecycleHandler
    {
        private readonly RectTransform _containerTransform;
        private readonly IEnumerable<ISheetContainerCallbackReceiver> _callbackReceivers;

        public SheetLifecycleHandler(
            RectTransform containerTransform,
            IEnumerable<ISheetContainerCallbackReceiver> callbackReceivers
        )
        {
            _containerTransform = containerTransform;
            _callbackReceivers = callbackReceivers;
        }

        public Awaitable AfterLoad(SheetRegisterContext context)
        {
            return context.Sheet.AfterLoad(_containerTransform);
        }

        public async Awaitable BeforeShow(SheetShowContext context)
        {
            foreach (var receiver in _callbackReceivers)
                receiver.BeforeShow(context.EnterSheet, context.ExitSheet);
            
            var operations = new List<Awaitable>();
            if (context.ExitSheet != null)
                operations.Add(context.ExitSheet.BeforeExit(context.EnterSheet));

            operations.Add(context.EnterSheet.BeforeEnter(context.ExitSheet));

            await AwaitableExtensions.WhenAll(operations.ToArray());
        }

        public async Awaitable Show(SheetShowContext context, bool playAnimation)
        {
            var operations = new List<Awaitable>();

            if (context.ExitSheet != null)
                operations.Add(context.ExitSheet.Exit(playAnimation, context.EnterSheet).LogExceptionsAndContinue());

            operations.Add(context.EnterSheet.Enter(playAnimation, context.ExitSheet).LogExceptionsAndContinue());

            await AwaitableExtensions.WhenAll(operations.ToArray());
        }
        
        public void AfterShow(SheetShowContext context)
        {
            if (context.ExitSheet != null)
                context.ExitSheet.AfterExit(context.EnterSheet);

            context.EnterSheet.AfterEnter(context.ExitSheet);

            foreach (var receiver in _callbackReceivers)
                receiver.AfterShow(context.EnterSheet, context.ExitSheet);
        }

        public async Awaitable BeforeHide(SheetHideContext context)
        {
            foreach (var receiver in _callbackReceivers)
                receiver.BeforeHide(context.ExitSheet);
            
            await context.ExitSheet.BeforeExit(null);
        }

        public Awaitable Hide(SheetHideContext context, bool playAnimation)
        {
            return context.ExitSheet.Exit(playAnimation, null).LogExceptionsAndContinue();
        }

        public void AfterHide(SheetHideContext context)
        {
            context.ExitSheet.AfterExit(null);

            foreach (var receiver in _callbackReceivers)
                receiver.AfterHide(context.ExitSheet);
        }
    }
} 