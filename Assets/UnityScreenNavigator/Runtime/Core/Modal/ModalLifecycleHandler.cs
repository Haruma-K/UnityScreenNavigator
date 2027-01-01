using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class ModalLifecycleHandler
    {
        private readonly IModalBackdropHandler _backdropHandler;
        private readonly IEnumerable<IModalContainerCallbackReceiver> _callbackReceivers;
        private readonly Func<bool> _isContainerDestroyed;

        public ModalLifecycleHandler(
            IEnumerable<IModalContainerCallbackReceiver> callbackReceivers,
            IModalBackdropHandler backdropHandler,
            Func<bool> isContainerDestroyed
        )
        {
            _callbackReceivers = callbackReceivers;
            _backdropHandler = backdropHandler;
            _isContainerDestroyed = isContainerDestroyed;
        }

        public async Awaitable BeforePush(ModalPushContext context)
        {
            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                receiver.BeforePush(context.EnterModal, context.ExitModal);

            var restoreExitModalState = context.ExitModal != null ? context.ExitModal.CaptureStateBeforePushExit() : null;
            try
            {
                var operations = new List<Awaitable>();
                if (context.ExitModal != null)
                    operations.Add(context.ExitModal.BeforeExit(true));

                operations.Add(context.EnterModal.BeforeEnter(true));

                await AwaitableExtensions.WhenAll(operations.ToArray());

                // The container cancels the transition when destroyed, so skip backdrop creation.
                // Do not check the transform because it survives if only the container component is destroyed.
                if (_isContainerDestroyed())
                    return;

                // Check the incoming modal here so the outgoing modal's state can be restored.
                if (context.EnterModal == null)
                    throw new InvalidOperationException(
                        "Cannot push the modal because it was destroyed before the transition was committed.");

                _backdropHandler.PrepareModalEnter(context.EnterModal, context.EnterModalIndex);
            }
            catch
            {
                // The exit modal may have been destroyed while waiting.
                if (context.ExitModal != null)
                    restoreExitModalState();
                throw;
            }
            finally
            {
                // OnSetup can destroy the container before the handler stores the new backdrop.
                if (_isContainerDestroyed())
                    _backdropHandler.DestroyAllBackdrops();
            }
        }

        internal async Awaitable<IReadOnlyList<Exception>> ExecutePush(ModalPushContext context, bool playAnimation)
        {
            var exceptions = new List<Exception>();
            exceptions.AddRange(await PushAndCollectExceptions(context, playAnimation));
            if (!_isContainerDestroyed())
                exceptions.AddRange(AfterPushAndCollectExceptions(context));

            return exceptions;
        }

        internal async Awaitable<IReadOnlyList<Exception>> ExecutePop(ModalPopContext context, bool playAnimation)
        {
            var exceptions = new List<Exception>();
            exceptions.AddRange(await BeforePopAndCollectExceptions(context));
            if (!_isContainerDestroyed())
                exceptions.AddRange(await PopAndCollectExceptions(context, playAnimation));
            if (!_isContainerDestroyed())
                exceptions.AddRange(AfterPopAndCollectExceptions(context));

            return exceptions;
        }

        private Awaitable<IReadOnlyList<Exception>> PushAndCollectExceptions(ModalPushContext context, bool playAnimation)
        {
            var operations = new List<Func<Awaitable>>
            {
                () => _backdropHandler.PlayModalEnter(context.EnterModal, context.EnterModalIndex, playAnimation)
            };

            if (context.ExitModal != null)
                operations.Add(() => context.ExitModal.Exit(true, playAnimation, context.EnterModal));

            operations.Add(() => context.EnterModal.Enter(true, playAnimation, context.ExitModal));

            return LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke());
        }

        private IReadOnlyList<Exception> AfterPushAndCollectExceptions(ModalPushContext context)
        {
            var exceptions = new List<Exception>();

            if (context.EnterModal != null)
                ExecuteAndCollectException(
                    () => _backdropHandler.AfterModalEnter(context.EnterModal, context.EnterModalIndex),
                    exceptions);

            if (context.ExitModal != null)
                ExecuteAndCollectException(() => context.ExitModal.AfterExit(true), exceptions);

            if (context.EnterModal != null)
                ExecuteAndCollectException(() => context.EnterModal.AfterEnter(true), exceptions);

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(() => receiver.AfterPush(context.EnterModal, context.ExitModal), exceptions);

            return exceptions;
        }

        private async Awaitable<IReadOnlyList<Exception>> BeforePopAndCollectExceptions(ModalPopContext context)
        {
            var exceptions = new List<Exception>();

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(
                    () => receiver.BeforePop(context.EnterModal, context.FirstExitModal), exceptions);

            var operations = new List<Func<Awaitable>>();
            foreach (var exitModal in context.ExitModals)
                operations.Add(() => exitModal.BeforeExit(false));

            if (context.EnterModal != null)
                operations.Add(() => context.EnterModal.BeforeEnter(false));

            exceptions.AddRange(
                await LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke()));
            return exceptions;
        }

        private async Awaitable<IReadOnlyList<Exception>> PopAndCollectExceptions(
            ModalPopContext context,
            bool playAnimation
        )
        {
            var exceptions = new List<Exception>();
            var operations = new List<Func<Awaitable>>();

            for (var i = 0; i < context.ExitModals.Count; i++)
            {
                var exitModal = context.ExitModals[i];
                var exitModalIndex = context.ExitModalIndices[i];
                var partner = GetExitPartner(context, i);

                ExecuteAndCollectException(
                    () => _backdropHandler.PrepareModalExit(exitModal, exitModalIndex, partner), exceptions);

                operations.Add(() => _backdropHandler.PlayModalExit(exitModal, exitModalIndex, playAnimation));
                operations.Add(() => exitModal.Exit(false, playAnimation, partner));
            }

            if (context.EnterModal != null)
                operations.Add(() => context.EnterModal.Enter(false, playAnimation, context.FirstExitModal));

            // The operations start here, after the backdrops of all the modals have been prepared.
            exceptions.AddRange(
                await LifecycleEventExecutor.ExecuteInParallelAndCollectExceptions(operations, x => x.Invoke()));
            return exceptions;
        }

        // ExitModals is ordered from the top, so the next one is the modal just below.
        private static Modal GetExitPartner(ModalPopContext context, int exitOrder)
        {
            return exitOrder == context.ExitModals.Count - 1 ? context.EnterModal : context.ExitModals[exitOrder + 1];
        }

        private IReadOnlyList<Exception> AfterPopAndCollectExceptions(ModalPopContext context)
        {
            var exceptions = new List<Exception>();

            for (var i = 0; i < context.ExitModals.Count; i++)
            {
                var exitModal = context.ExitModals[i];
                var exitModalIndex = context.ExitModalIndices[i];
                var partner = GetExitPartner(context, i);

                ExecuteAndCollectException(
                    () => _backdropHandler.AfterModalExit(exitModal, exitModalIndex, partner), exceptions);
            }

            foreach (var exitModal in context.ExitModals)
                ExecuteAndCollectException(() => exitModal.AfterExit(false), exceptions);

            if (context.EnterModal != null)
                ExecuteAndCollectException(() => context.EnterModal.AfterEnter(false), exceptions);

            // The receivers may be modified by the callbacks, so enumerate a copy.
            foreach (var receiver in _callbackReceivers.ToArray())
                ExecuteAndCollectException(
                    () => receiver.AfterPop(context.EnterModal, context.FirstExitModal), exceptions);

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