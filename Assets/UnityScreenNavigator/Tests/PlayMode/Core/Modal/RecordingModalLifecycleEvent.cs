using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    internal sealed class RecordingModalLifecycleEvent : IModalLifecycleEvent
    {
        private readonly List<string> _eventLog;
        private readonly string _listenerName;

        public RecordingModalLifecycleEvent(List<string> eventLog, string listenerName)
        {
            _eventLog = eventLog;
            _listenerName = listenerName;
        }

        /// <summary>
        ///     The recorded event, such as "home.WillPushEnter", that throws an exception.
        /// </summary>
        public string FailingEvent { get; set; }

        public Awaitable InitializeAsync() => RecordAsync("Initialize", Task.CompletedTask);
        public Awaitable WillPushEnterAsync() => RecordAsync("WillPushEnter", Task.CompletedTask);
        public Awaitable WillPushExitAsync() => RecordAsync("WillPushExit", Task.CompletedTask);
        public Awaitable WillPopEnterAsync() => RecordAsync("WillPopEnter", Task.CompletedTask);
        public Awaitable WillPopExitAsync() => RecordAsync("WillPopExit", Task.CompletedTask);
        public Awaitable CleanupAsync() => RecordAsync("Cleanup", Task.CompletedTask);
        public void DidPushEnter() => Record(nameof(DidPushEnter));
        public void DidPushExit() => Record(nameof(DidPushExit));
        public void DidPopEnter() => Record(nameof(DidPopEnter));
        public void DidPopExit() => Record(nameof(DidPopExit));

        private async Awaitable RecordAsync(string eventName, Task completion)
        {
            Record(eventName);
            await completion;
            if (eventName == "WillPushEnter")
                Record("WillPushEnterCompleted");
        }

        private void Record(string eventName)
        {
            var recordedEvent = $"{_listenerName}.{eventName}";
            _eventLog.Add(recordedEvent);
            if (recordedEvent == FailingEvent)
                throw new InvalidOperationException($"{recordedEvent} failed.");
        }
    }
}
