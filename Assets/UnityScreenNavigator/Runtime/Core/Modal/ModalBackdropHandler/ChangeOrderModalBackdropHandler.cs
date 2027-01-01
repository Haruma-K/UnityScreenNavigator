using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    /// <summary>
    ///     Reuses a single backdrop by changing its position in the drawing order.
    /// </summary>
    internal sealed class ChangeOrderModalBackdropHandler : IModalBackdropHandler
    {
        public enum ChangeTiming
        {
            BeforeAnimation,
            AfterAnimation
        }

        private readonly ChangeTiming _changeTiming;

        private readonly ModalBackdrop _prefab;
        private ModalBackdrop _instance;

        public ChangeOrderModalBackdropHandler(ModalBackdrop prefab, ChangeTiming changeTiming)
        {
            _prefab = prefab;
            _changeTiming = changeTiming;
        }

        public void PrepareModalEnter(Modal modal, int modalIndex)
        {
            if (modalIndex == 0)
            {
                _instance = ModalBackdrop.CreateDirectlyBehind(_prefab, modal, modalIndex);
                return;
            }

            if (_changeTiming == ChangeTiming.BeforeAnimation)
                _instance.PlaceDirectlyBehind(modal);
        }

        public Awaitable PlayModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
            if (modalIndex != 0)
                return AwaitableUtility.Completed();

            return _instance.Enter(playAnimation);
        }

        public void AfterModalEnter(Modal modal, int modalIndex)
        {
            if (_changeTiming == ChangeTiming.AfterAnimation)
                _instance.PlaceDirectlyBehind(modal);
        }

        public void PrepareModalExit(Modal modal, int modalIndex, Modal partnerModal)
        {
            // At the bottom of the stack, there is no modal to move the backdrop to.
            if (modalIndex == 0)
                return;

            if (_changeTiming == ChangeTiming.BeforeAnimation)
                _instance.PlaceDirectlyBehind(partnerModal);
        }

        public Awaitable PlayModalExit(Modal modal, int modalIndex, bool playAnimation)
        {
            if (modalIndex != 0)
                return AwaitableUtility.Completed();

            return _instance.Exit(playAnimation);
        }

        public void AfterModalExit(Modal modal, int modalIndex, Modal partnerModal)
        {
            if (modalIndex == 0)
            {
                Object.Destroy(_instance.gameObject);
                _instance = null;
                return;
            }

            if (_changeTiming == ChangeTiming.AfterAnimation)
                _instance.PlaceDirectlyBehind(partnerModal);
        }

        public void RemoveDestroyedModals(IReadOnlyList<Modal> destroyedModals, Modal activeModal)
        {
            if (activeModal == null)
                DestroyAllBackdrops();
            else if (_instance != null)
                _instance.PlaceDirectlyBehind(activeModal);
        }

        public void DestroyAllBackdrops()
        {
            if (_instance != null)
                Object.Destroy(_instance.gameObject);

            _instance = null;
        }
    }
}