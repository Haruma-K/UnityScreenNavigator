using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityScreenNavigator.Runtime.Core.Modal
{
    /// <summary>
    ///     Implementation of <see cref="IModalBackdropHandler" /> that generates a backdrop only for the first modal
    /// </summary>
    internal sealed class OnlyFirstBackdropModalBackdropHandler : IModalBackdropHandler
    {
        private readonly ModalBackdrop _prefab;

        public OnlyFirstBackdropModalBackdropHandler(ModalBackdrop prefab)
        {
            _prefab = prefab;
        }

        public async Awaitable BeforeModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
            var parent = (RectTransform)modal.transform.parent;

            // Do not generate a backdrop for the first modal
            if (modalIndex != 0)
                return;

            var backdrop = Object.Instantiate(_prefab);
            backdrop.Setup(parent, modalIndex);
            backdrop.transform.SetSiblingIndex(0);
            await backdrop.Enter(playAnimation).LogExceptionsAndContinue();
        }

        public void AfterModalEnter(Modal modal, int modalIndex, bool playAnimation)
        {
        }

        public async Awaitable BeforeModalExit(Modal modal, int modalIndex, bool playAnimation)
        {
            // Do not remove the backdrop for the first modal
            if (modalIndex != 0)
                return;

            var backdrop = modal.transform.parent.GetChild(0).GetComponent<ModalBackdrop>();
            await backdrop.Exit(playAnimation).LogExceptionsAndContinue();
        }

        public void AfterModalExit(Modal modal, int modalIndex, bool playAnimation)
        {
            // Do not remove the backdrop for the first modal
            if (modalIndex != 0)
                return;

            var backdrop = modal.transform.parent.GetChild(0).GetComponent<ModalBackdrop>();
            Object.Destroy(backdrop.gameObject);
        }
    }
}