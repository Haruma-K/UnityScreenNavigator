using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityScreenNavigator
{
    internal sealed class ScreenContainerTransitionHandler
    {
        private readonly IScreenContainer _container;
        public bool IsInTransition { get; private set; }

        public ScreenContainerTransitionHandler(IScreenContainer container)
        {
            _container = container;
        }

        internal void InitializeInteractionLock()
        {
            var settings = UnityScreenNavigatorSettings.Instance;
            var shouldLock = !settings.EnableInteractionInTransition && settings.ControlInteractionsOfAllContainers &&
                             !AllContainersFinishedTransition();
            _container.SetInteractionLocked(shouldLock);
        }

        public void Begin()
        {
            // Cast because comparing the interface with null does not detect a destroyed object.
            if (_container is UnityEngine.Object containerObject && containerObject == null)
                throw new InvalidOperationException("Cannot transition because the container has been destroyed.");

            if (IsInTransition)
                throw new InvalidOperationException("Cannot transition because the screen is already in transition.");

            var settings = UnityScreenNavigatorSettings.Instance;
            var controlAllContainers = settings.ControlInteractionsOfAllContainers;
            var shouldLock = !settings.EnableInteractionInTransition &&
                             (!controlAllContainers || AllContainersFinishedTransition());

            IsInTransition = true;
            if (!shouldLock)
                return;

            if (controlAllContainers)
                UpdateAllContainersInteractionLock();
            else
                _container.SetInteractionLocked(true);
        }

        /// <summary>
        ///     Releases the transition lock. It is safe to call during cleanup because it does nothing outside a transition.
        /// </summary>
        public void End()
        {
            if (!IsInTransition)
                return;

            IsInTransition = false;

            if (UnityScreenNavigatorSettings.Instance.EnableInteractionInTransition)
                return;

            if (UnityScreenNavigatorSettings.Instance.ControlInteractionsOfAllContainers)
            {
                if (AllContainersFinishedTransition())
                    UpdateAllContainersInteractionLock();
            }
            else
            {
                _container.SetInteractionLocked(false);
            }
        }

        private static bool AllContainersFinishedTransition()
        {
            return GetRegisteredContainers().All(container => !container.IsInTransition);
        }

        private static IEnumerable<IScreenContainer> GetRegisteredContainers()
        {
            return PageContainer.Instances.Concat<IScreenContainer>(ModalContainer.Instances)
                .Concat(SheetContainer.Instances);
        }

        private static void UpdateAllContainersInteractionLock()
        {
            // CanvasGroup callbacks can change the registry synchronously.
            foreach (var container in GetRegisteredContainers().ToArray())
            {
                if (container is UnityEngine.Object containerObject && containerObject == null)
                    continue;

                // CanvasGroup callbacks can start or end transitions between updates.
                container.SetInteractionLocked(!AllContainersFinishedTransition());
            }
        }
    }
}
