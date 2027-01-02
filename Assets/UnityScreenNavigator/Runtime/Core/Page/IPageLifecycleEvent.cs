using UnityEngine;

namespace UnityScreenNavigator
{
    public interface IPageLifecycleEvent
    {
        Awaitable InitializeAsync();

        Awaitable WillPushEnterAsync();

        void DidPushEnter();

        Awaitable WillPushExitAsync();

        void DidPushExit();

        Awaitable WillPopEnterAsync();

        void DidPopEnter();

        Awaitable WillPopExitAsync();

        void DidPopExit();

        Awaitable CleanupAsync();
    }
}
