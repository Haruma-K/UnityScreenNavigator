using UnityEngine;

namespace UnityScreenNavigator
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