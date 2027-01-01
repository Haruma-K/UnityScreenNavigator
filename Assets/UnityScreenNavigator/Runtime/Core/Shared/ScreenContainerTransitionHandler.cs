using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class ScreenContainerTransitionHandler
    {
        private static readonly Dictionary<CanvasGroup, bool> InteractableDuringDestroy = new();
        private static int _globalInteractionLockGeneration;
        private readonly IScreenContainer _container;
        private readonly Func<IEnumerable<IScreenContainer>> _getContainers;
        public bool IsInTransition { get; private set; }

        public ScreenContainerTransitionHandler(IScreenContainer container,
            Func<IEnumerable<IScreenContainer>> getContainers = null)
        {
            _container = container;
            _getContainers = getContainers ?? GetRegisteredContainers;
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
                throw new InvalidOperationException("Transition already in progress.");

            var settings = UnityScreenNavigatorSettings.Instance;
            var controlAllContainers = settings.ControlInteractionsOfAllContainers;
            var shouldLock = !settings.EnableInteractionInTransition &&
                             (!controlAllContainers || AllContainersFinishedTransition());

            IsInTransition = true;
            if (!shouldLock)
                return;

            try
            {
                if (controlAllContainers)
                    SetAllContainersInteractionLocked(true, continueOnFailure: false);
                else
                    _container.SetInteractionLocked(true);
            }
            catch (Exception beginException)
            {
                try
                {
                    End(restoreGlobalLock: true);
                }
                catch (Exception rollbackException)
                {
                    throw new AggregateException(beginException, rollbackException).Flatten();
                }

                throw;
            }
        }

        /// <summary>
        ///     Releases the transition lock. It is safe to call during cleanup because it does nothing outside a transition.
        /// </summary>
        public void End()
        {
            End(restoreGlobalLock: false);
        }

        internal void End(List<Exception> exceptions)
        {
            try
            {
                End();
            }
            catch (Exception exception)
            {
                exceptions.Add(exception);
            }
        }

        private void End(bool restoreGlobalLock)
        {
            if (!IsInTransition)
                return;

            IsInTransition = false;

            if (UnityScreenNavigatorSettings.Instance.EnableInteractionInTransition)
                return;

            if (UnityScreenNavigatorSettings.Instance.ControlInteractionsOfAllContainers)
            {
                var allContainersFinished = AllContainersFinishedTransition();
                if (allContainersFinished || restoreGlobalLock)
                    SetAllContainersInteractionLocked(!allContainersFinished, continueOnFailure: true);
            }
            else
            {
                _container.SetInteractionLocked(false);
            }
        }

        private bool AllContainersFinishedTransition()
        {
            return _getContainers().All(container => !container.IsInTransition);
        }

        internal static bool GetInitialInteractable(CanvasGroup canvasGroup)
        {
            var lockedInteractable = GetLockedContainerInteractable(canvasGroup);
            if (lockedInteractable.HasValue)
                return lockedInteractable.Value;

            if (InteractableDuringDestroy.TryGetValue(canvasGroup, out var interactable) &&
                !HasRegisteredContainerUsingCanvasGroup(canvasGroup))
                return interactable;

            return canvasGroup.interactable;
        }

        internal static void PreserveInteractableOnDestroy(CanvasGroup canvasGroup, bool? lockedInteractable, Action cleanup)
        {
            if (canvasGroup == null || !lockedInteractable.HasValue)
            {
                cleanup();
                return;
            }

            // Load cancellation and lock release can add a container after the lock holder is removed from Instances.
            var hadPreviousInteractable =
                InteractableDuringDestroy.TryGetValue(canvasGroup, out var previousInteractable);
            InteractableDuringDestroy[canvasGroup] = lockedInteractable.Value;
            try
            {
                cleanup();
            }
            finally
            {
                if (hadPreviousInteractable)
                    InteractableDuringDestroy[canvasGroup] = previousInteractable;
                else
                    InteractableDuringDestroy.Remove(canvasGroup);
            }
        }

        internal static bool IsCanvasGroupInteractionLocked(CanvasGroup canvasGroup) =>
            GetLockedContainerInteractable(canvasGroup).HasValue;

        private static bool? GetLockedContainerInteractable(CanvasGroup canvasGroup)
        {
            // A container can still hold the lock while its screens run Cleanup in OnDestroy.
            return PageContainer.Instances.FirstOrDefault(container => container.LocksCanvasGroup(canvasGroup))
                       ?.Interactable
                   ?? ModalContainer.Instances.FirstOrDefault(container => container.LocksCanvasGroup(canvasGroup))
                       ?.Interactable
                   ?? SheetContainer.Instances.FirstOrDefault(container => container.LocksCanvasGroup(canvasGroup))
                       ?.Interactable;
        }

        internal static bool HasRegisteredContainerUsingCanvasGroup(CanvasGroup canvasGroup)
        {
            return canvasGroup != null &&
                   (PageContainer.Instances.Any(container => container.UsesCanvasGroup(canvasGroup)) ||
                    ModalContainer.Instances.Any(container => container.UsesCanvasGroup(canvasGroup)) ||
                    SheetContainer.Instances.Any(container => container.UsesCanvasGroup(canvasGroup)));
        }

        private static IEnumerable<IScreenContainer> GetRegisteredContainers()
        {
            return PageContainer.Instances.Concat<IScreenContainer>(ModalContainer.Instances)
                .Concat(SheetContainer.Instances);
        }

        private void SetAllContainersInteractionLocked(bool locked, bool continueOnFailure)
        {
            // CanvasGroup callbacks can change the registry synchronously.
            var containers = _getContainers().ToArray();
            var generation = ++_globalInteractionLockGeneration;
            List<Exception> exceptions = null;
            foreach (var container in containers)
            {
                // A callback may have already applied a newer global lock state.
                if (generation != _globalInteractionLockGeneration)
                    break;

                if (container is UnityEngine.Object containerObject && containerObject == null)
                    continue;

                try
                {
                    container.SetInteractionLocked(locked);
                }
                catch (Exception exception) when (continueOnFailure)
                {
                    exceptions ??= new List<Exception>();
                    exceptions.Add(exception);
                }
            }

            if (exceptions == null)
                return;

            if (exceptions.Count == 1)
                ExceptionDispatchInfo.Capture(exceptions[0]).Throw();

            throw new AggregateException(exceptions).Flatten();
        }
    }
}
