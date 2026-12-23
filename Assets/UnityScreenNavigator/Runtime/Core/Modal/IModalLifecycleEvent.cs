using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Modal
{
    public interface IModalLifecycleEvent
    {
        Awaitable Initialize();

        Awaitable WillPushEnter();

        void DidPushEnter();

        Awaitable WillPushExit();

        void DidPushExit();

        Awaitable WillPopEnter();

        void DidPopEnter();

        Awaitable WillPopExit();

        void DidPopExit();

        Awaitable Cleanup();
    }
}