using System.Collections.Generic;
using RuntimeSheet = UnityScreenNavigator.Runtime.Core.Sheet.Sheet;
#if USN_USE_ASYNC_METHODS
using LifecycleOperation = System.Threading.Tasks.Task;
#else
using LifecycleOperation = System.Collections.IEnumerator;
#endif

namespace UnityScreenNavigator.Tests.PlayMode.Core.Sheet
{
    public sealed class TestSheet : RuntimeSheet
    {
        internal List<string> EventLog { get; } = new();

        public override LifecycleOperation Initialize()
        {
            EventLog.Add("sheet.Initialize");
            return base.Initialize();
        }

        public override LifecycleOperation WillEnter()
        {
            EventLog.Add("sheet.WillEnter");
            return base.WillEnter();
        }

        public override void DidEnter() => EventLog.Add("sheet.DidEnter");

        public override LifecycleOperation WillExit()
        {
            EventLog.Add("sheet.WillExit");
            return base.WillExit();
        }

        public override void DidExit() => EventLog.Add("sheet.DidExit");

        public override LifecycleOperation Cleanup()
        {
            EventLog.Add("sheet.Cleanup");
            return base.Cleanup();
        }
    }
}
