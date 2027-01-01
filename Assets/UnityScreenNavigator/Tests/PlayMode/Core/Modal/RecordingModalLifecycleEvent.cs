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

        public Awaitable InitializeAsync() => RecordAsync("Initialize", InitializeCompletion);
        public Awaitable WillPushEnterAsync() => RecordAsync("WillPushEnter", WillPushEnterCompletion);
        public Awaitable WillPushExitAsync() => RecordAsync("WillPushExit", WillPushExitCompletion);
        public Awaitable WillPopEnterAsync() => RecordAsync("WillPopEnter", WillPopEnterCompletion);
        public Awaitable WillPopExitAsync() => RecordAsync("WillPopExit", WillPopExitCompletion);
        public Awaitable CleanupAsync() => RecordAsync("Cleanup", CleanupCompletion);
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
