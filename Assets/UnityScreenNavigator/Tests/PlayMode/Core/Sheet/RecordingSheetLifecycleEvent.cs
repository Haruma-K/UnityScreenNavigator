using System.Collections.Generic;
using System.Threading.Tasks;
using UnityScreenNavigator.Runtime.Core.Sheet;
#if USN_USE_ASYNC_METHODS
using LifecycleOperation = System.Threading.Tasks.Task;
#else
using UnityEngine;
using LifecycleOperation = System.Collections.IEnumerator;
#endif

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

        public LifecycleOperation Initialize() => RecordAsync(nameof(Initialize), InitializeCompletion);
        public LifecycleOperation WillEnter() => RecordAsync(nameof(WillEnter), WillEnterCompletion);
        public LifecycleOperation WillExit() => RecordAsync(nameof(WillExit), WillExitCompletion);
        public LifecycleOperation Cleanup() => RecordAsync(nameof(Cleanup), Task.CompletedTask);
        public void DidEnter() => Record(nameof(DidEnter));
        public void DidExit() => Record(nameof(DidExit));

#if USN_USE_ASYNC_METHODS
        private async LifecycleOperation RecordAsync(string eventName, Task completion)
#else
        private LifecycleOperation RecordAsync(string eventName, Task completion)
#endif
        {
            Record(eventName);
#if USN_USE_ASYNC_METHODS
            await completion;
#else
            if (!completion.IsCompleted)
                yield return new WaitUntil(() => completion.IsCompleted);
#endif
            if (eventName == nameof(WillEnter))
                Record("WillEnterCompleted");
        }

        private void Record(string eventName)
        {
            _eventLog.Add($"{_listenerName}.{eventName}");
        }
    }
}
