using System.Collections.Generic;
using UnityEngine;
using RuntimeSheet = UnityScreenNavigator.Sheet;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Sheet
{
    public sealed class TestSheet : RuntimeSheet
    {
        internal List<string> EventLog { get; } = new();

        public override Awaitable InitializeAsync()
        {
            EventLog.Add("sheet.Initialize");
            return base.InitializeAsync();
        }

        public override Awaitable WillEnterAsync()
        {
            EventLog.Add("sheet.WillEnter");
            return base.WillEnterAsync();
        }

        public override void DidEnter() => EventLog.Add("sheet.DidEnter");

        public override Awaitable WillExitAsync()
        {
            EventLog.Add("sheet.WillExit");
            return base.WillExitAsync();
        }

        public override void DidExit() => EventLog.Add("sheet.DidExit");

        public override Awaitable CleanupAsync()
        {
            EventLog.Add("sheet.Cleanup");
            return base.CleanupAsync();
        }
    }
}
