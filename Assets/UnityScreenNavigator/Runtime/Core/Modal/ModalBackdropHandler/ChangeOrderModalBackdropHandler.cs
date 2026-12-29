using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    /// <summary>
    ///     Implementation of <see cref="IModalBackdropHandler" /> that changes the drawing order of a single backdrop and
    ///     reuses it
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
            // If it is the first modal, generate a new backdrop
            if (modalIndex == 0)
            {
                _instance = ModalBackdrop.CreateDirectlyBehind(_prefab, modal, modalIndex);
                return;
            }

            // For the second and subsequent modals, change the drawing order of the backdrop
            if (_changeTiming == ChangeTiming.BeforeAnimation)
                _instance.PlaceDirectlyBehind(modal);
        }

        public Awaitable PlayModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
            // The backdrop enters only with the first modal
            if (modalIndex != 0)
                return AwaitableUtility.Completed();

            return _instance.Enter(playAnimation);
        }

        public void AfterModalEnter(Modal modal, int modalIndex)
        {
            // For the second and subsequent modals, change the drawing order of the backdrop
            if (_changeTiming == ChangeTiming.AfterAnimation)
                _instance.PlaceDirectlyBehind(modal);
        }

        public void PrepareModalExit(Modal modal, int modalIndex, Modal partnerModal)
        {
            // The first modal has no modal below it to move the backdrop to
            if (modalIndex == 0)
                return;

            // For the second and subsequent modals, change the drawing order of the backdrop
            if (_changeTiming == ChangeTiming.BeforeAnimation)
                _instance.PlaceDirectlyBehind(partnerModal);
        }

        public Awaitable PlayModalExit(Modal modal, int modalIndex, bool playAnimation)
        {
            // The backdrop exits only with the first modal
            if (modalIndex != 0)
                return AwaitableUtility.Completed();

            return _instance.Exit(playAnimation);
        }

        public void AfterModalExit(Modal modal, int modalIndex, Modal partnerModal)
        {
            // If it is the first modal, remove the backdrop
            if (modalIndex == 0)
            {
                Object.Destroy(_instance.gameObject);
                _instance = null;
                return;
            }

            // For the second and subsequent modals, change the drawing order of the backdrop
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