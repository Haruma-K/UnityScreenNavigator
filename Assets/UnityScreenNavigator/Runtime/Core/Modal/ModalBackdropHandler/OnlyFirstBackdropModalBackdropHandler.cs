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

            var parent = (RectTransform)modal.transform.parent;
            _instance = Object.Instantiate(_prefab);
            _instance.Setup(parent, modalIndex);
            // This strategy keeps the backdrop at the very back of the container, not just behind the modal.
            _instance.transform.SetAsFirstSibling();
        }

        public Awaitable PlayModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
            // The backdrop enters only with the first modal
            if (modalIndex != 0)
                return AwaitableUtility.Completed();

            return _instance.Enter(playAnimation).LogExceptionsAndContinue();
        }

        public void AfterModalEnter(Modal modal, int modalIndex, bool playAnimation)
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

            return _instance.Exit(playAnimation).LogExceptionsAndContinue();
        }

        public void AfterModalExit(Modal modal, int modalIndex, Modal partnerModal, bool playAnimation)
        {
            // Remove the backdrop only with the first modal
            if (modalIndex != 0)
                return;

            Object.Destroy(_instance.gameObject);
            _instance = null;
        }
    }
}