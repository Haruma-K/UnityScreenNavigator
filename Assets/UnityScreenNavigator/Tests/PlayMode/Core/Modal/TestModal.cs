using System.Collections.Generic;
using UnityEngine;
using RuntimeModal = UnityScreenNavigator.Runtime.Core.Modal.Modal;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    public sealed class TestModal : RuntimeModal
    {
        internal List<string> EventLog { get; set; }

        public override Awaitable Initialize()
        {
            EventLog?.Add("modal.Initialize");
            return base.Initialize();
        }

        public override Awaitable WillPushEnter()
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
