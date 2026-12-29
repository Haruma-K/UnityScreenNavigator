using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator
{
    /// <summary>
    ///     Manages the backdrops of the modals.
    ///     The Prepare methods create and place the backdrop, and the Play methods only play its animation.
    ///     The After methods reorder or destroy the backdrop after the animation.
    /// </summary>
    internal interface IModalBackdropHandler
    {
        /// <summary>
        ///     Creates or reorders the backdrop for the modal being pushed.
        ///     This is the last step before Push is committed. If it fails, it must leave no trace,
        ///     neither a new backdrop nor a change of the order, because it is not rolled back afterward.
        /// </summary>
        void PrepareModalEnter(Modal modal, int modalIndex);

        Awaitable PlayModalEnter(Modal modal, int modalIndex, bool playAnimation);

        void AfterModalEnter(Modal modal, int modalIndex);

        /// <param name="modal"></param>
        /// <param name="modalIndex"></param>
        /// <param name="partnerModal">The modal stacked just below <paramref name="modal" />. Null if it is the first modal.</param>
        void PrepareModalExit(Modal modal, int modalIndex, Modal partnerModal);

        Awaitable PlayModalExit(Modal modal, int modalIndex, bool playAnimation);

        /// <param name="modal"></param>
        /// <param name="modalIndex"></param>
        /// <param name="partnerModal">The modal stacked just below <paramref name="modal" />. Null if it is the first modal.</param>
        void AfterModalExit(Modal modal, int modalIndex, Modal partnerModal);

        void RemoveDestroyedModals(IReadOnlyList<Modal> destroyedModals, Modal activeModal);

        /// <summary>
        ///     Destroys all the remaining backdrops when the container is destroyed.
        /// </summary>
        void DestroyAllBackdrops();
    }
}