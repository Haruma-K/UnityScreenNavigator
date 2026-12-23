using System.Collections.Generic;
using RuntimePage = UnityScreenNavigator.Runtime.Core.Page.Page;
#if USN_USE_ASYNC_METHODS
using LifecycleOperation = System.Threading.Tasks.Task;
#else
using LifecycleOperation = System.Collections.IEnumerator;
#endif

namespace UnityScreenNavigator.Tests.PlayMode.Core.Page
{
    public sealed class TestPage : RuntimePage
    {
        internal List<string> EventLog { get; set; }

        public override LifecycleOperation Initialize()
        {
            EventLog?.Add("page.Initialize");
            return base.Initialize();
        }

        public override LifecycleOperation WillPushEnter()
        {
            EventLog?.Add("page.WillPushEnter");
            return base.WillPushEnter();
        }

        public override void DidPushEnter()
        {
            EventLog?.Add("page.DidPushEnter");
        }
    }
}
