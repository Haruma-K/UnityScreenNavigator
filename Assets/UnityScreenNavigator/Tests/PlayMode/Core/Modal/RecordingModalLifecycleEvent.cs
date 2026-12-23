using System.Collections.Generic;
using System.Threading.Tasks;
using UnityScreenNavigator.Runtime.Core.Modal;
#if USN_USE_ASYNC_METHODS
using LifecycleOperation = System.Threading.Tasks.Task;
#else
using UnityEngine;
using LifecycleOperation = System.Collections.IEnumerator;
#endif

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

        public LifecycleOperation Initialize() => RecordAsync(nameof(Initialize), InitializeCompletion);
        public LifecycleOperation WillPushEnter() => RecordAsync(nameof(WillPushEnter), WillPushEnterCompletion);
        public LifecycleOperation WillPushExit() => RecordAsync(nameof(WillPushExit), WillPushExitCompletion);
        public LifecycleOperation WillPopEnter() => RecordAsync(nameof(WillPopEnter), WillPopEnterCompletion);
        public LifecycleOperation WillPopExit() => RecordAsync(nameof(WillPopExit), WillPopExitCompletion);
        public LifecycleOperation Cleanup() => RecordAsync(nameof(Cleanup), CleanupCompletion);
        public void DidPushEnter() => Record(nameof(DidPushEnter));
        public void DidPushExit() => Record(nameof(DidPushExit));
        public void DidPopEnter() => Record(nameof(DidPopEnter));
        public void DidPopExit() => Record(nameof(DidPopExit));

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
            if (eventName == nameof(WillPushEnter))
                Record("WillPushEnterCompleted");
        }

        private void Record(string eventName)
        {
            _eventLog.Add($"{_listenerName}.{eventName}");
        }
    }
}
