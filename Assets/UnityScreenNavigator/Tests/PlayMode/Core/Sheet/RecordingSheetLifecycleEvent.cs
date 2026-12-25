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

        public Awaitable Initialize() => RecordAsync(nameof(Initialize), InitializeCompletion);
        public Awaitable WillEnter() => RecordAsync(nameof(WillEnter), WillEnterCompletion);
        public Awaitable WillExit() => RecordAsync(nameof(WillExit), WillExitCompletion);
        public Awaitable Cleanup() => RecordAsync(nameof(Cleanup), CleanupCompletion);
        public void DidEnter() => Record(nameof(DidEnter));
        public void DidExit() => Record(nameof(DidExit));

        private async Awaitable RecordAsync(string eventName, Task completion)
        {
            Record(eventName);
            await completion;
            if (eventName == nameof(WillEnter))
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
