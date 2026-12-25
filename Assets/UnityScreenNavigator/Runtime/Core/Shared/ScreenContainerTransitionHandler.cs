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

                SetAllContainersInteractable(false);
            }
            else
            {
                _container.Interactable = false;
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

                SetAllContainersInteractable(true);
            }
            else
            {
                _container.Interactable = true;
            }
        }

        private bool AllContainersFinishedTransition()
        {
            return PageContainer.Instances.All(x => !x.IsInTransition)
                   && ModalContainer.Instances.All(x => !x.IsInTransition)
                   && SheetContainer.Instances.All(x => !x.IsInTransition);
        }

        private void SetAllContainersInteractable(bool value)
        {
            foreach (var container in PageContainer.Instances)
                container.Interactable = value;
            foreach (var container in ModalContainer.Instances)
                container.Interactable = value;
            foreach (var container in SheetContainer.Instances)
                container.Interactable = value;
        }
    }
}