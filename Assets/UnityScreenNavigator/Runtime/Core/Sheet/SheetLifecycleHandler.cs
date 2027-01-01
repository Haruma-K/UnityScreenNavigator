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
        private readonly Func<string, Sheet, bool> _isRegistered;

        public SheetLifecycleHandler(
            IEnumerable<ISheetContainerCallbackReceiver> callbackReceivers,
            Func<bool> isContainerDestroyed,
            Func<string, Sheet, bool> isRegistered
        )
        {
            _callbackReceivers = callbackReceivers;
            _isContainerDestroyed = isContainerDestroyed;
            _isRegistered = isRegistered;
        }

        /// <summary>
        ///     Executes the steps before the transition is committed.
        ///     If any of them fail, the sheets are restored to the state before the transition
        ///     and the exception is passed to the caller. The sheets unregistered in the meantime are not restored.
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
                    operations.Add(ExecuteIfRegistered(context.ExitSheetId, context.ExitSheet,
                        exitSheet => exitSheet.BeforeExit()));

                operations.Add(ExecuteIfRegistered(context.SheetId, context.EnterSheet,
                    enterSheet => enterSheet.BeforeEnter()));

                await AwaitableExtensions.WhenAll(operations.ToArray());

                // Check the incoming sheet here so the outgoing sheet's state can be restored.
                // If the container has also been destroyed, it cancels the transition instead.
                // If the incoming sheet was unregistered, the transition proceeds and finishes without an active sheet.
                if (!_isContainerDestroyed()
                    && context.EnterSheet == null
                    && _isRegistered(context.SheetId, context.EnterSheet))
                    throw new InvalidOperationException(
                        "Cannot show the sheet because it was destroyed before the transition was committed.");
            }
            catch
            {
                // The sheets may have been destroyed while waiting.
                // An unregistered sheet is only waiting for Cleanup or destruction, so do not show it again.
                if (context.ExitSheet != null && _isRegistered(context.ExitSheetId, context.ExitSheet))
                    restoreExitSheetState();
                if (context.EnterSheet != null && _isRegistered(context.SheetId, context.EnterSheet))
                    restoreEnterSheetState();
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
                operations.Add(() => ExecuteIfRegistered(context.ExitSheetId, context.ExitSheet,
                    exitSheet => exitSheet.Exit(playAnimation,
                        GetPartnerIfRegistered(context.SheetId, context.EnterSheet))));

            operations.Add(() => ExecuteIfRegistered(context.SheetId, context.EnterSheet,
                enterSheet => enterSheet.Enter(playAnimation,
                    GetPartnerIfRegistered(context.ExitSheetId, context.ExitSheet))));

            return LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke());
        }

        private IReadOnlyList<Exception> AfterShowAndCollectExceptions(SheetShowContext context)
        {
            var exceptions = new List<Exception>();

            if (context.ExitSheet != null && _isRegistered(context.ExitSheetId, context.ExitSheet))
                ExecuteAndCollectException(() => context.ExitSheet.AfterExit(), exceptions);

            if (context.EnterSheet != null && _isRegistered(context.SheetId, context.EnterSheet))
                ExecuteAndCollectException(() => context.EnterSheet.AfterEnter(), exceptions);

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.AfterShow(
                    context.EnterSheet == null ? null : context.EnterSheet,
                    context.ExitSheet == null ? null : context.ExitSheet), exceptions);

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
                () => ExecuteIfRegistered(context.ExitSheetId, context.ExitSheet,
                    exitSheet => exitSheet.BeforeExit())
            };
            exceptions.AddRange(
                await LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke()));
            return exceptions;
        }

        private Awaitable<IReadOnlyList<Exception>> HideAndCollectExceptions(SheetHideContext context, bool playAnimation)
        {
            var operations = new List<Func<Awaitable>>
            {
                () => ExecuteIfRegistered(context.ExitSheetId, context.ExitSheet,
                    exitSheet => exitSheet.Exit(playAnimation, null))
            };
            return LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke());
        }

        private IReadOnlyList<Exception> AfterHideAndCollectExceptions(SheetHideContext context)
        {
            var exceptions = new List<Exception>();

            if (_isRegistered(context.ExitSheetId, context.ExitSheet))
                ExecuteAndCollectException(() => context.ExitSheet.AfterExit(), exceptions);

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.AfterHide(
                    context.ExitSheet == null ? null : context.ExitSheet), exceptions);

            return exceptions;
        }

        /// <summary>
        ///     Runs the operation only if the sheet is registered.
        ///     If the sheet is unregistered during the operation, any exception the operation then throws is ignored.
        /// </summary>
        private async Awaitable ExecuteIfRegistered(string sheetId, Sheet sheet, Func<Sheet, Awaitable> execute)
        {
            if (!_isRegistered(sheetId, sheet))
                return;

            try
            {
                await execute(sheet);
            }
            catch (Exception) when (!_isRegistered(sheetId, sheet))
            {
                // The unregistered sheet is destroyed later, so whether the operation fails depends on when it resumes.
                // Ignore the exception so the timing does not affect the outcome of the transition.
            }
        }

        /// <summary>
        ///     Returns null if the partner has been unregistered, so that the result of the animation does not depend on
        ///     whether the partner has already been destroyed.
        /// </summary>
        private Sheet GetPartnerIfRegistered(string partnerSheetId, Sheet partnerSheet)
        {
            return partnerSheet != null && _isRegistered(partnerSheetId, partnerSheet) ? partnerSheet : null;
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
