using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator
{
    /// <summary>
    ///     Implementation of <see cref="IModalBackdropHandler" /> that generates a backdrop only for the first modal
    /// </summary>
    internal sealed class OnlyFirstBackdropModalBackdropHandler : IModalBackdropHandler
    {
        private readonly ModalBackdrop _prefab;
        private ModalBackdrop _instance;

        public OnlyFirstBackdropModalBackdropHandler(ModalBackdrop prefab)
        {
            _prefab = prefab;
        }

        public void PrepareModalEnter(Modal modal, int modalIndex)
        {
            // Generate a backdrop only for the first modal
            if (modalIndex != 0)
                return;

            _instance = ModalBackdrop.CreateDirectlyBehind(_prefab, modal, modalIndex);
            // This strategy keeps the backdrop at the very back of the container, not just behind the modal.
            _instance.transform.SetAsFirstSibling();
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
        }

        public void PrepareModalExit(Modal modal, int modalIndex, Modal partnerModal)
        {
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
            // Remove the backdrop only with the first modal
            if (modalIndex != 0)
                return;

            Object.Destroy(_instance.gameObject);
            _instance = null;
        }

        public void RemoveDestroyedModals(IReadOnlyList<Modal> destroyedModals, Modal activeModal)
        {
            if (activeModal == null)
                DestroyAllBackdrops();
        }

        public void DestroyAllBackdrops()
        {
            if (_instance != null)
                Object.Destroy(_instance.gameObject);

            _instance = null;
        }
    }
}