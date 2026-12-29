using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator
{
    /// <summary>
    ///     Implementation of <see cref="IModalBackdropHandler" /> that generates a backdrop for each modal
    /// </summary>
    internal sealed class GeneratePerModalModalBackdropHandler : IModalBackdropHandler
    {
        private readonly Dictionary<Modal, ModalBackdrop> _backdropsByModal = new();
        private readonly ModalBackdrop _prefab;

        public GeneratePerModalModalBackdropHandler(ModalBackdrop prefab)
        {
            _prefab = prefab;
        }

        public void PrepareModalEnter(Modal modal, int modalIndex)
        {
            _backdropsByModal.Add(modal, ModalBackdrop.CreateDirectlyBehind(_prefab, modal, modalIndex));
        }

        public Awaitable PlayModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
            return _backdropsByModal[modal].Enter(playAnimation);
        }

        public void AfterModalEnter(Modal modal, int modalIndex)
        {
        }

        public void PrepareModalExit(Modal modal, int modalIndex, Modal partnerModal)
        {
        }

        public Awaitable PlayModalExit(Modal modal, int modalIndex, bool playAnimation)
        {
            return _backdropsByModal[modal].Exit(playAnimation);
        }

        public void AfterModalExit(Modal modal, int modalIndex, Modal partnerModal)
        {
            DestroyBackdrop(modal);
        }

        public void RemoveDestroyedModals(IReadOnlyList<Modal> destroyedModals, Modal activeModal)
        {
            foreach (var modal in destroyedModals)
                DestroyBackdrop(modal);
        }

        private void DestroyBackdrop(Modal modal)
        {
            var backdrop = _backdropsByModal[modal];
            _backdropsByModal.Remove(modal);
            Object.Destroy(backdrop.gameObject);
        }

        public void DestroyAllBackdrops()
        {
            foreach (var backdrop in _backdropsByModal.Values)
                if (backdrop != null)
                    Object.Destroy(backdrop.gameObject);

            _backdropsByModal.Clear();
        }
    }
}