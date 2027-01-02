using System;
using System.Collections.Generic;

namespace UnityScreenNavigator
{
    internal readonly struct ModalPopContext
    {
        public IReadOnlyList<string> ExitModalIds { get; }
        public IReadOnlyList<Modal> ExitModals { get; }
        public IReadOnlyList<int> ExitModalIndices { get; }

        public Modal EnterModal { get; }

        public Modal FirstExitModal => ExitModals[0];

        private ModalPopContext(
            List<string> exitModalIds,
            List<Modal> exitModals,
            List<int> exitModalIndices,
            Modal enterModal
        )
        {
            ExitModalIds = exitModalIds;
            ExitModals = exitModals;
            ExitModalIndices = exitModalIndices;
            EnterModal = enterModal;
        }

        public static ModalPopContext Create(
            List<string> orderedModalIds,
            Dictionary<string, Modal> modals,
            int popCount
        )
        {
            var exitIds = new List<string>();
            var exitModals = new List<Modal>();
            var indices = new List<int>();

            for (var i = orderedModalIds.Count - 1; i >= orderedModalIds.Count - popCount; i--)
            {
                var id = orderedModalIds[i];
                exitIds.Add(id);
                exitModals.Add(modals[id]);
                indices.Add(i);
            }

            var enterIndex = orderedModalIds.Count - popCount - 1;
            var enterId = enterIndex >= 0 ? orderedModalIds[enterIndex] : null;
            var enterModal = enterId != null ? modals[enterId] : null;

            return new ModalPopContext(exitIds, exitModals, indices, enterModal);
        }

        internal static int CalculatePopCount(IReadOnlyList<string> orderedModalIds, string destinationModalId)
        {
            var popCount = 0;
            for (var i = orderedModalIds.Count - 1; i >= 0; i--)
            {
                var modalId = orderedModalIds[i];
                if (modalId == destinationModalId)
                    break;

                popCount++;
            }

            if (popCount == orderedModalIds.Count)
                throw new ArgumentException($"The modal with id '{destinationModalId}' is not found.",
                    nameof(destinationModalId));

            if (popCount == 0)
                throw new ArgumentException($"The modal with id '{destinationModalId}' is already the top modal.",
                    nameof(destinationModalId));

            return popCount;
        }
    }
}