using System.Collections.Generic;
using UnityEngine;
using RuntimeModal = UnityScreenNavigator.Modal;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    public sealed class TestModal : RuntimeModal
    {
        internal List<string> EventLog { get; set; }

        public override Awaitable InitializeAsync()
        {
            EventLog?.Add("modal.Initialize");
            return base.InitializeAsync();
        }

        public override Awaitable WillPushEnterAsync()
        {
            EventLog?.Add("modal.WillPushEnter");
            return base.WillPushEnterAsync();
        }

        public override void DidPushEnter()
        {
            EventLog?.Add("modal.DidPushEnter");
        }
    }
}
