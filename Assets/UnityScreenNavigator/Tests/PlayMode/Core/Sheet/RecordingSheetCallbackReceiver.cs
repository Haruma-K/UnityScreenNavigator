using System;
using System.Collections.Generic;
using UnityEngine;
using RuntimeSheet = UnityScreenNavigator.Sheet;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Sheet
{
    public sealed class RecordingSheetCallbackReceiver : MonoBehaviour, ISheetContainerCallbackReceiver
    {
        internal List<(string eventName, RuntimeSheet enterSheet, RuntimeSheet exitSheet)> Calls { get; } = new();
        internal List<string> EventLog { get; } = new();
        internal string FailingEvent { get; set; }
        internal SheetContainer ObservedContainer { get; set; }
        internal List<(string activeId, RuntimeSheet activeSheet, bool inTransition)> StatesAtCallback { get; } = new();

        public void BeforeShow(RuntimeSheet enterSheet, RuntimeSheet exitSheet) =>
            Record(nameof(BeforeShow), enterSheet, exitSheet);

        public void AfterShow(RuntimeSheet enterSheet, RuntimeSheet exitSheet) =>
            Record(nameof(AfterShow), enterSheet, exitSheet);

        public void BeforeHide(RuntimeSheet exitSheet) => Record(nameof(BeforeHide), null, exitSheet);

        public void AfterHide(RuntimeSheet exitSheet) => Record(nameof(AfterHide), null, exitSheet);

        private void Record(string eventName, RuntimeSheet enterSheet, RuntimeSheet exitSheet)
        {
            Calls.Add((eventName, enterSheet, exitSheet));
            EventLog.Add(eventName);
            if (ObservedContainer != null)
                StatesAtCallback.Add((ObservedContainer.ActiveSheetId, ObservedContainer.ActiveSheet,
                    ObservedContainer.IsInTransition));

            if (eventName == FailingEvent)
                throw new InvalidOperationException($"{eventName} failed.");
        }
    }
}
