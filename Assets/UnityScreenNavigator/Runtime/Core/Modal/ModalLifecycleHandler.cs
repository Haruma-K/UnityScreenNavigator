using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class ModalLifecycleHandler
    {
        private readonly IModalBackdropHandler _backdropHandler;
        private readonly IEnumerable<IModalContainerCallbackReceiver> _callbackReceivers;
        private readonly RectTransform _containerTransform;

        public ModalLifecycleHandler(
            RectTransform containerTransform,
            IEnumerable<IModalContainerCallbackReceiver> callbackReceivers,
            IModalBackdropHandler backdropHandler
        )
        {
            _containerTransform = containerTransform;
            _callbackReceivers = callbackReceivers;
            _backdropHandler = backdropHandler;
        }

        public Awaitable AfterLoad(ModalPushContext context)
        {
            return context.EnterModal.AfterLoad(_containerTransform);
        }

        public async Awaitable BeforePush(ModalPushContext context)
        {
            foreach (var receiver in _callbackReceivers)
                receiver.BeforePush(context.EnterModal, context.ExitModal);

            var operations = new List<Awaitable>();
            if (context.ExitModal != null)
                operations.Add(context.ExitModal.BeforeExit(true, context.EnterModal));

            operations.Add(context.EnterModal.BeforeEnter(true, context.ExitModal));
            await AwaitableExtensions.WhenAll(operations.ToArray());
        }

        public async Awaitable Push(ModalPushContext context, bool playAnimation)
        {
            _backdropHandler.PrepareModalEnter(context.EnterModal, context.EnterModalIndex);

            var operations = new List<Awaitable>
            {
                _backdropHandler.PlayModalEnter(context.EnterModal, context.EnterModalIndex, playAnimation)
            };

            if (context.ExitModal != null)
                operations.Add(context.ExitModal.Exit(true, playAnimation, context.EnterModal).LogExceptionsAndContinue());

            operations.Add(context.EnterModal.Enter(true, playAnimation, context.ExitModal).LogExceptionsAndContinue());
            await AwaitableExtensions.WhenAll(operations.ToArray());

            _backdropHandler.AfterModalEnter(context.EnterModal, context.EnterModalIndex, true);
        }

        public void AfterPush(ModalPushContext context)
        {
            if (context.ExitModal != null)
                context.ExitModal.AfterExit(true, context.EnterModal);

            context.EnterModal.AfterEnter(true, context.ExitModal);

            foreach (var receiver in _callbackReceivers)
                receiver.AfterPush(context.EnterModal, context.ExitModal);
        }

        public async Awaitable BeforePop(ModalPopContext context)
        {
            foreach (var receiver in _callbackReceivers)
                receiver.BeforePop(context.EnterModal, context.FirstExitModal);

            var operations = new List<Awaitable>();
            foreach (var exitModal in context.ExitModals)
                operations.Add(exitModal.BeforeExit(false, context.EnterModal));

            if (context.EnterModal != null)
                operations.Add(context.EnterModal.BeforeEnter(false, context.FirstExitModal));

            await AwaitableExtensions.WhenAll(operations.ToArray());
        }

        public async Awaitable Pop(ModalPopContext context, bool playAnimation)
        {
            for (var i = 0; i < context.ExitModals.Count; i++)
                _backdropHandler.PrepareModalExit(
                    context.ExitModals[i],
                    context.ExitModalIndices[i],
                    GetExitPartner(context, i));

            var operations = new List<Awaitable>();

            for (var i = 0; i < context.ExitModals.Count; i++)
            {
                var exitModal = context.ExitModals[i];
                var exitModalIndex = context.ExitModalIndices[i];
                var partner = GetExitPartner(context, i);

                operations.Add(_backdropHandler.PlayModalExit(exitModal, exitModalIndex, playAnimation));
                operations.Add(exitModal.Exit(false, playAnimation, partner).LogExceptionsAndContinue());
            }

            if (context.EnterModal != null)
                operations.Add(context.EnterModal.Enter(false, playAnimation, context.FirstExitModal).LogExceptionsAndContinue());

            await AwaitableExtensions.WhenAll(operations.ToArray());

            for (var i = 0; i < context.ExitModals.Count; i++)
            {
                var exitModal = context.ExitModals[i];
                var exitModalIndex = context.ExitModalIndices[i];
                _backdropHandler.AfterModalExit(exitModal, exitModalIndex, GetExitPartner(context, i), playAnimation);
            }
        }

        // ExitModals is ordered from the top, so the next one is the modal just below.
        private static Modal GetExitPartner(ModalPopContext context, int exitOrder)
        {
            return exitOrder == context.ExitModals.Count - 1 ? context.EnterModal : context.ExitModals[exitOrder + 1];
        }

        public void AfterPop(ModalPopContext context)
        {
            foreach (var exitModal in context.ExitModals)
                exitModal.AfterExit(false, context.EnterModal);
            if (context.EnterModal != null)
                context.EnterModal.AfterEnter(false, context.FirstExitModal);

            foreach (var receiver in _callbackReceivers)
                receiver.AfterPop(context.EnterModal, context.FirstExitModal);
        }

        public async Awaitable AfterPopAsync(ModalPopContext context)
        {
            foreach (var exitModal in context.ExitModals)
            {
                // The container used to own the cleanup coroutine.
                if (_containerTransform == null)
                    return;

                await exitModal.BeforeRelease();
            }
        }
    }
}