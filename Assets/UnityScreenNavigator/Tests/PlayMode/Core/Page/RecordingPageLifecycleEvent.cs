using System.Collections.Generic;
using System.Threading.Tasks;
using UnityScreenNavigator.Runtime.Core.Page;
#if USN_USE_ASYNC_METHODS
using LifecycleOperation = System.Threading.Tasks.Task;
#else
using UnityEngine;
using LifecycleOperation = System.Collections.IEnumerator;
#endif

namespace UnityScreenNavigator.Tests.PlayMode.Core.Page
{
    internal sealed class RecordingPageLifecycleEvent : IPageLifecycleEvent
    {
        private readonly List<string> _eventLog;
        private readonly string _listenerName;
        private readonly Task _willPushEnterCompletion;

        public RecordingPageLifecycleEvent(List<string> eventLog, string listenerName, Task willPushEnterCompletion = null)
        {
            _eventLog = eventLog;
            _listenerName = listenerName;
            _willPushEnterCompletion = willPushEnterCompletion ?? Task.CompletedTask;
        }

        public LifecycleOperation Initialize() => RecordCompleted(nameof(Initialize));
        public LifecycleOperation WillPushExit() => RecordCompleted(nameof(WillPushExit));
        public LifecycleOperation WillPopEnter() => RecordCompleted(nameof(WillPopEnter));
        public LifecycleOperation WillPopExit() => RecordCompleted(nameof(WillPopExit));
        public LifecycleOperation Cleanup() => RecordCompleted(nameof(Cleanup));
        public void DidPushEnter() => Record(nameof(DidPushEnter));
        public void DidPushExit() => Record(nameof(DidPushExit));
        public void DidPopEnter() => Record(nameof(DidPopEnter));
        public void DidPopExit() => Record(nameof(DidPopExit));

#if USN_USE_ASYNC_METHODS
        public async LifecycleOperation WillPushEnter()
        {
            Record(nameof(WillPushEnter));
            await _willPushEnterCompletion;
            Record("WillPushEnterCompleted");
        }

        private LifecycleOperation RecordCompleted(string eventName)
        {
            Record(eventName);
            return Task.CompletedTask;
        }
#else
        public LifecycleOperation WillPushEnter()
        {
            Record(nameof(WillPushEnter));
            if (!_willPushEnterCompletion.IsCompleted)
                yield return new WaitUntil(() => _willPushEnterCompletion.IsCompleted);
            Record("WillPushEnterCompleted");
        }

        private LifecycleOperation RecordCompleted(string eventName)
        {
            Record(eventName);
            yield break;
        }
#endif

        private void Record(string eventName)
        {
            _eventLog.Add($"{_listenerName}.{eventName}");
        }
    }
}
