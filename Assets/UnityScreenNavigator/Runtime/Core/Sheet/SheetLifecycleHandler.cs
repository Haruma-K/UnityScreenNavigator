using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class SheetLifecycleHandler
    {
        private readonly IEnumerable<ISheetContainerCallbackReceiver> _callbackReceivers;
        private readonly Func<bool> _isContainerDestroyed;

        public SheetLifecycleHandler(
            IEnumerable<ISheetContainerCallbackReceiver> callbackReceivers,
            Func<bool> isContainerDestroyed
        )
        {
            _callbackReceivers = callbackReceivers;
            _isContainerDestroyed = isContainerDestroyed;
        }

        /// <summary>
        ///     Executes the steps before the transition is committed.
        ///     If any of them fail, the sheets are restored to the state before the transition
        ///     and the exception is passed to the caller.
        /// </summary>
        public async Awaitable BeforeShow(SheetShowContext context)
        {
            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                receiver.BeforeShow(context.EnterSheet, context.ExitSheet);

            var restoreExitSheetState =
                context.ExitSheet != null ? context.ExitSheet.CaptureStateBeforeTransition() : null;
            var restoreEnterSheetState = context.EnterSheet.CaptureStateBeforeTransition();
            try
            {
                var operations = new List<Awaitable>();
                if (context.ExitSheet != null)
                    operations.Add(context.ExitSheet.BeforeExit());

                operations.Add(context.EnterSheet.BeforeEnter());

                await AwaitableExtensions.WhenAll(operations.ToArray());
            }
            catch
            {
                // The sheets may have been destroyed while waiting.
                if (!_isContainerDestroyed())
                {
                    try
                    {
                        if (context.ExitSheet != null)
                            restoreExitSheetState();
                    }
                    finally
                    {
                        if (context.EnterSheet != null)
                            restoreEnterSheetState();
                    }
                }

                throw;
            }
        }

        internal async Awaitable<IReadOnlyList<Exception>> ExecuteShow(SheetShowContext context, bool playAnimation)
        {
            var exceptions = new List<Exception>();
            exceptions.AddRange(await ShowAndCollectExceptions(context, playAnimation));
            if (!_isContainerDestroyed())
                exceptions.AddRange(AfterShowAndCollectExceptions(context));

            return exceptions;
        }

        internal async Awaitable<IReadOnlyList<Exception>> ExecuteHide(SheetHideContext context, bool playAnimation)
        {
            var exceptions = new List<Exception>();
            exceptions.AddRange(await BeforeHideAndCollectExceptions(context));
            if (!_isContainerDestroyed())
                exceptions.AddRange(await HideAndCollectExceptions(context, playAnimation));
            if (!_isContainerDestroyed())
                exceptions.AddRange(AfterHideAndCollectExceptions(context));

            return exceptions;
        }

        private Awaitable<IReadOnlyList<Exception>> ShowAndCollectExceptions(SheetShowContext context, bool playAnimation)
        {
            var operations = new List<Func<Awaitable>>();

            if (context.ExitSheet != null)
                operations.Add(() => context.ExitSheet.Exit(playAnimation, context.EnterSheet));

            operations.Add(() => context.EnterSheet.Enter(playAnimation, context.ExitSheet));

            return LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke());
        }

        private IReadOnlyList<Exception> AfterShowAndCollectExceptions(SheetShowContext context)
        {
            var exceptions = new List<Exception>();

            if (context.ExitSheet != null)
                ExecuteAndCollectException(() => context.ExitSheet.AfterExit(), exceptions);

            if (context.EnterSheet != null)
                ExecuteAndCollectException(() => context.EnterSheet.AfterEnter(), exceptions);

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.AfterShow(context.EnterSheet, context.ExitSheet), exceptions);

            return exceptions;
        }

        private async Awaitable<IReadOnlyList<Exception>> BeforeHideAndCollectExceptions(SheetHideContext context)
        {
            var exceptions = new List<Exception>();

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.BeforeHide(context.ExitSheet), exceptions);

            var operations = new List<Func<Awaitable>>
            {
                () => context.ExitSheet.BeforeExit()
            };
            exceptions.AddRange(
                await LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke()));
            return exceptions;
        }

        private Awaitable<IReadOnlyList<Exception>> HideAndCollectExceptions(SheetHideContext context, bool playAnimation)
        {
            var operations = new List<Func<Awaitable>>
            {
                () => context.ExitSheet.Exit(playAnimation, null)
            };
            return LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke());
        }

        private IReadOnlyList<Exception> AfterHideAndCollectExceptions(SheetHideContext context)
        {
            var exceptions = new List<Exception>();

            ExecuteAndCollectException(() => context.ExitSheet.AfterExit(), exceptions);

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.AfterHide(context.ExitSheet), exceptions);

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
