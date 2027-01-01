using System.Collections.Generic;
using UnityEngine;
using RuntimePage = UnityScreenNavigator.Page;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Page
{
    public sealed class TestPage : RuntimePage
    {
        internal List<string> EventLog { get; set; }

        public override Awaitable InitializeAsync()
        {
            EventLog?.Add("page.Initialize");
            return base.InitializeAsync();
        }

        public override Awaitable WillPushEnterAsync()
        {
            EventLog?.Add("page.WillPushEnter");
            return base.WillPushEnterAsync();
        }

        public override void DidPushEnter()
        {
            EventLog?.Add("page.DidPushEnter");
        }
    }
}
