using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Modal
{
    /// <summary>
    ///     Implementation of <see cref="IModalBackdropHandler" /> that generates a backdrop for each modal
    /// </summary>
    internal sealed class GeneratePerModalModalBackdropHandler : IModalBackdropHandler
    {
        private readonly ModalBackdrop _prefab;

        public GeneratePerModalModalBackdropHandler(ModalBackdrop prefab)
        {
            _prefab = prefab;
        }

        public Awaitable BeforeModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
            var parent = (RectTransform)modal.transform.parent;
            var backdrop = Object.Instantiate(_prefab);
            backdrop.Setup(parent, modalIndex);
            var backdropSiblingIndex = modalIndex * 2;
            backdrop.transform.SetSiblingIndex(backdropSiblingIndex);
            return backdrop.Enter(playAnimation).LogExceptionsAndContinue();
        }

        public void AfterModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
        }

        public Awaitable BeforeModalExit(Modal modal, int modalIndex, bool playAnimation)
        {
            var backdropSiblingIndex = modalIndex * 2;
            var backdrop = modal.transform.parent.GetChild(backdropSiblingIndex).GetComponent<ModalBackdrop>();
            return backdrop.Exit(playAnimation).LogExceptionsAndContinue();
        }

        public void AfterModalExit(Modal modal, int modalIndex, bool playAnimation)
        {
            var backdropSiblingIndex = modalIndex * 2;
            var backdrop = modal.transform.parent.GetChild(backdropSiblingIndex).GetComponent<ModalBackdrop>();
            Object.Destroy(backdrop.gameObject);
        }
    }
}