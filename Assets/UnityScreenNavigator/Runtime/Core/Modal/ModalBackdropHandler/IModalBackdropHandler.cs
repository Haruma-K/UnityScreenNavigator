using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator
{
    /// <summary>
    ///     The Prepare methods create and place the backdrop, and the Play methods only play its animation.
    ///     The After methods reorder or destroy the backdrop after the animation.
    /// </summary>
    internal interface IModalBackdropHandler
    {
        /// <summary>
        ///     Creates or reorders the backdrop for the modal being pushed.
        ///     This is the last step before Push is committed. The caller does not roll back backdrop changes,
        ///     so a failed call must leave no new backdrop and preserve the original drawing order.
        /// </summary>
        void PrepareModalEnter(Modal modal, int modalIndex);

        Awaitable PlayModalEnter(Modal modal, int modalIndex, bool playAnimation);

        void AfterModalEnter(Modal modal, int modalIndex);

        /// <param name="partnerModal">
        ///     The modal directly below <paramref name="modal" />, or null if <paramref name="modal" /> is at the bottom.
        /// </param>
        void PrepareModalExit(Modal modal, int modalIndex, Modal partnerModal);

        Awaitable PlayModalExit(Modal modal, int modalIndex, bool playAnimation);

        /// <param name="partnerModal">
        ///     The modal directly below <paramref name="modal" />, or null if <paramref name="modal" /> is at the bottom.
        /// </param>
        void AfterModalExit(Modal modal, int modalIndex, Modal partnerModal);

        void RemoveDestroyedModals(IReadOnlyList<Modal> destroyedModals, Modal activeModal);

        /// <summary>
        ///     Destroys all the remaining backdrops when the container is destroyed.
        /// </summary>
        void DestroyAllBackdrops();
    }
}