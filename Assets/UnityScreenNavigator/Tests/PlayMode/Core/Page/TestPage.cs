using System.Collections.Generic;
using UnityEngine;
using RuntimePage = UnityScreenNavigator.Runtime.Core.Page.Page;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Page
{
    public sealed class TestPage : RuntimePage
    {
        internal List<string> EventLog { get; set; }

        public override Awaitable Initialize()
        {
            EventLog?.Add("page.Initialize");
            return base.Initialize();
        }

        public override Awaitable WillPushEnter()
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
