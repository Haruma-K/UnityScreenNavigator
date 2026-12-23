using System.Collections.Generic;
using RuntimeModal = UnityScreenNavigator.Runtime.Core.Modal.Modal;
#if USN_USE_ASYNC_METHODS
using LifecycleOperation = System.Threading.Tasks.Task;
#else
using LifecycleOperation = System.Collections.IEnumerator;
#endif

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    public sealed class TestModal : RuntimeModal
    {
        internal List<string> EventLog { get; set; }

        public override LifecycleOperation Initialize()
        {
            EventLog?.Add("modal.Initialize");
            return base.Initialize();
        }

        public override LifecycleOperation WillPushEnter()
        {
            EventLog?.Add("modal.WillPushEnter");
            return base.WillPushEnter();
        }

        public override void DidPushEnter()
        {
            EventLog?.Add("modal.DidPushEnter");
        }
    }
}
