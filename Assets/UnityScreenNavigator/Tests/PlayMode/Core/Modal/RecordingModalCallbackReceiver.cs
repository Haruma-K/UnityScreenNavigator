using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using RuntimeModal = UnityScreenNavigator.Modal;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    public sealed class RecordingModalCallbackReceiver : MonoBehaviour, IModalContainerCallbackReceiver
    {
        internal List<(string eventName, RuntimeModal enterModal, RuntimeModal exitModal)> Calls { get; } = new();
        internal List<string> EventLog { get; set; }
        internal string FailingEvent { get; set; }
        internal ModalContainer ObservedContainer { get; set; }
        internal string[] ModalIdsAtCallback { get; private set; }
        internal string[] OrderedModalIdsAtCallback { get; private set; }
        internal bool IsInTransitionAtCallback { get; private set; }

        public void BeforePush(RuntimeModal enterModal, RuntimeModal exitModal) =>
            Record(nameof(BeforePush), enterModal, exitModal);

        public void AfterPush(RuntimeModal enterModal, RuntimeModal exitModal) =>
            Record(nameof(AfterPush), enterModal, exitModal);

        public void BeforePop(RuntimeModal enterModal, RuntimeModal exitModal) =>
            Record(nameof(BeforePop), enterModal, exitModal);

        public void AfterPop(RuntimeModal enterModal, RuntimeModal exitModal) =>
            Record(nameof(AfterPop), enterModal, exitModal);

        private void Record(string eventName, RuntimeModal enterModal, RuntimeModal exitModal)
        {
            Calls.Add((eventName, enterModal, exitModal));
            EventLog?.Add(eventName);
            if (ObservedContainer != null)
            {
                ModalIdsAtCallback = ObservedContainer.Modals.Keys.ToArray();
                OrderedModalIdsAtCallback = ObservedContainer.OrderedModalIds.ToArray();
                IsInTransitionAtCallback = ObservedContainer.IsInTransition;
            }

            if (eventName == FailingEvent)
                throw new InvalidOperationException($"{eventName} failed.");
        }
    }
}
