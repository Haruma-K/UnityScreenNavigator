using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Page
{
    public interface IPageLifecycleEvent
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
