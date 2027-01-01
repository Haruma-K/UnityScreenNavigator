using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Sheet
{
    internal sealed class RecordingSheetLifecycleEvent : ISheetLifecycleEvent
    {
        private readonly List<string> _eventLog;
        private readonly string _listenerName;

        public RecordingSheetLifecycleEvent(List<string> eventLog, string listenerName)
        {
            _eventLog = eventLog;
            _listenerName = listenerName;
        }

        public Task InitializeCompletion { get; set; } = Task.CompletedTask;
        public Task WillEnterCompletion { get; set; } = Task.CompletedTask;
        public Task WillExitCompletion { get; set; } = Task.CompletedTask;
        public Task CleanupCompletion { get; set; } = Task.CompletedTask;

        /// <summary>
        ///     The recorded event, such as "home.Initialize", that throws an exception.
        /// </summary>
        public string FailingEvent { get; set; }

        public Awaitable InitializeAsync() => RecordAsync("Initialize", InitializeCompletion);
        public Awaitable WillEnterAsync() => RecordAsync("WillEnter", WillEnterCompletion);
        public Awaitable WillExitAsync() => RecordAsync("WillExit", WillExitCompletion);
        public Awaitable CleanupAsync() => RecordAsync("Cleanup", CleanupCompletion);
        public void DidEnter() => Record(nameof(DidEnter));
        public void DidExit() => Record(nameof(DidExit));

        private async Awaitable RecordAsync(string eventName, Task completion)
        {
            Record(eventName);
            await completion;
            if (eventName == "WillEnter")
                Record("WillEnterCompleted");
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
