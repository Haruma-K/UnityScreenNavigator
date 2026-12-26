using System;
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

        public void ApplyExistingGlobalInteractionLock()
        {
            var settings = UnityScreenNavigatorSettings.Instance;
            if (!settings.EnableInteractionInTransition && settings.ControlInteractionsOfAllContainers &&
                !AllContainersFinishedTransition())
                _container.SetInteractionLocked(true);
        }

        public void Begin()
        {
            // Cast because comparing the interface with null does not detect a destroyed object.
            if (_container is UnityEngine.Object containerObject && containerObject == null)
                throw new InvalidOperationException("Cannot transition because the container has been destroyed.");

            if (IsInTransition)
                throw new InvalidOperationException("Transition already in progress.");

            if (UnityScreenNavigatorSettings.Instance.EnableInteractionInTransition)
            {
                IsInTransition = true;
                return;
            }

            if (UnityScreenNavigatorSettings.Instance.ControlInteractionsOfAllContainers)
            {
                if (!AllContainersFinishedTransition())
                {
                    IsInTransition = true;
                    return;
                }

                SetAllContainersInteractionLocked(true);
            }
            else
            {
                _container.SetInteractionLocked(true);
            }

            IsInTransition = true;
        }

        /// <summary>
        ///     Release the transition lock. Does nothing if not in transition, so it is safe to call as cleanup.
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
                if (!AllContainersFinishedTransition())
                    return;

                SetAllContainersInteractionLocked(false);
            }
            else
            {
                _container.SetInteractionLocked(false);
            }
        }

        private static bool AllContainersFinishedTransition()
        {
            return PageContainer.Instances.All(x => !x.IsInTransition)
                   && ModalContainer.Instances.All(x => !x.IsInTransition)
                   && SheetContainer.Instances.All(x => !x.IsInTransition);
        }

        private static void SetAllContainersInteractionLocked(bool locked)
        {
            foreach (IScreenContainer container in PageContainer.Instances)
                container.SetInteractionLocked(locked);
            foreach (IScreenContainer container in ModalContainer.Instances)
                container.SetInteractionLocked(locked);
            foreach (IScreenContainer container in SheetContainer.Instances)
                container.SetInteractionLocked(locked);
        }
    }
}