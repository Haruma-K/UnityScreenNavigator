using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using RuntimePage = UnityScreenNavigator.Page;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Page
{
    public sealed class RecordingPageCallbackReceiver : MonoBehaviour, IPageContainerCallbackReceiver
    {
        internal List<(string eventName, RuntimePage enterPage, RuntimePage exitPage)> Calls { get; } = new();
        internal List<string> EventLog { get; set; }
        internal string FailingEvent { get; set; }
        internal PageContainer ObservedContainer { get; set; }
        internal string[] PageIdsAtCallback { get; private set; }
        internal string[] OrderedPageIdsAtCallback { get; private set; }
        internal bool IsInTransitionAtCallback { get; private set; }

        public void BeforePush(RuntimePage enterPage, RuntimePage exitPage) =>
            Record(nameof(BeforePush), enterPage, exitPage);

        public void AfterPush(RuntimePage enterPage, RuntimePage exitPage) =>
            Record(nameof(AfterPush), enterPage, exitPage);

        public void BeforePop(RuntimePage enterPage, RuntimePage exitPage) =>
            Record(nameof(BeforePop), enterPage, exitPage);

        public void AfterPop(RuntimePage enterPage, RuntimePage exitPage) =>
            Record(nameof(AfterPop), enterPage, exitPage);

        private void Record(string eventName, RuntimePage enterPage, RuntimePage exitPage)
        {
            Calls.Add((eventName, enterPage, exitPage));
            EventLog?.Add(eventName);
            if (ObservedContainer != null)
            {
                PageIdsAtCallback = ObservedContainer.Pages.Keys.ToArray();
                OrderedPageIdsAtCallback = ObservedContainer.OrderedPagesIds.ToArray();
                IsInTransitionAtCallback = ObservedContainer.IsInTransition;
            }

            if (eventName == FailingEvent)
                throw new InvalidOperationException($"{eventName} failed.");
        }
    }
}
