using System.Collections.Generic;
using UnityEngine;
using RuntimeSheet = UnityScreenNavigator.Runtime.Core.Sheet.Sheet;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Sheet
{
    public sealed class TestSheet : RuntimeSheet
    {
        internal List<string> EventLog { get; } = new();

        public override Awaitable Initialize()
        {
            EventLog.Add("sheet.Initialize");
            return base.Initialize();
        }

        public override Awaitable WillEnter()
        {
            EventLog.Add("sheet.WillEnter");
            return base.WillEnter();
        }

        public override void DidEnter() => EventLog.Add("sheet.DidEnter");

        public override Awaitable WillExit()
        {
            EventLog.Add("sheet.WillExit");
            return base.WillExit();
        }

        public override void DidExit() => EventLog.Add("sheet.DidExit");

        public override Awaitable Cleanup()
        {
            EventLog.Add("sheet.Cleanup");
            return base.Cleanup();
        }
    }
}
