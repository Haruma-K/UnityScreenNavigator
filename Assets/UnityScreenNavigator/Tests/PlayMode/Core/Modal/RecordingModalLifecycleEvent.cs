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

        public Task InitializeCompletion { get; set; } = Task.CompletedTask;
        public Task WillPushEnterCompletion { get; set; } = Task.CompletedTask;
        public Task WillPushExitCompletion { get; set; } = Task.CompletedTask;
        public Task WillPopEnterCompletion { get; set; } = Task.CompletedTask;
        public Task WillPopExitCompletion { get; set; } = Task.CompletedTask;
        public Task CleanupCompletion { get; set; } = Task.CompletedTask;

        /// <summary>
        ///     The recorded event, such as "home.WillPushEnter", that throws an exception.
        /// </summary>
        public string FailingEvent { get; set; }

        public Awaitable Initialize() => RecordAsync(nameof(Initialize), InitializeCompletion);
        public Awaitable WillPushEnter() => RecordAsync(nameof(WillPushEnter), WillPushEnterCompletion);
        public Awaitable WillPushExit() => RecordAsync(nameof(WillPushExit), WillPushExitCompletion);
        public Awaitable WillPopEnter() => RecordAsync(nameof(WillPopEnter), WillPopEnterCompletion);
        public Awaitable WillPopExit() => RecordAsync(nameof(WillPopExit), WillPopExitCompletion);
        public Awaitable Cleanup() => RecordAsync(nameof(Cleanup), CleanupCompletion);
        public void DidPushEnter() => Record(nameof(DidPushEnter));
        public void DidPushExit() => Record(nameof(DidPushExit));
        public void DidPopEnter() => Record(nameof(DidPopEnter));
        public void DidPopExit() => Record(nameof(DidPopExit));

        private async Awaitable RecordAsync(string eventName, Task completion)
        {
            Record(eventName);
            await completion;
            if (eventName == nameof(WillPushEnter))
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
