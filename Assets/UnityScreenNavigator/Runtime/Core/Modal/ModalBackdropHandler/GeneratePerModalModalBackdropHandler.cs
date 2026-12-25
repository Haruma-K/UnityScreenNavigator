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
            var parent = (RectTransform)modal.transform.parent;
            var backdrop = Object.Instantiate(_prefab);
            _backdropsByModal.Add(modal, backdrop);
            backdrop.Setup(parent, modalIndex);
            backdrop.PlaceDirectlyBehind(modal);
        }

        public Awaitable PlayModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
            return _backdropsByModal[modal].Enter(playAnimation).LogExceptionsAndContinue();
        }

        public void AfterModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
        }

        public void PrepareModalExit(Modal modal, int modalIndex, Modal partnerModal)
        {
        }

        public Awaitable PlayModalExit(Modal modal, int modalIndex, bool playAnimation)
        {
            return _backdropsByModal[modal].Exit(playAnimation).LogExceptionsAndContinue();
        }

        public void AfterModalExit(Modal modal, int modalIndex, Modal partnerModal, bool playAnimation)
        {
            var backdrop = _backdropsByModal[modal];
            _backdropsByModal.Remove(modal);
            Object.Destroy(backdrop.gameObject);
        }
    }
}