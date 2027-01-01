using UnityEngine;

namespace UnityScreenNavigator
{
    public interface ISheetLifecycleEvent
    {
        Awaitable InitializeAsync();

        Awaitable WillEnterAsync();

        void DidEnter();

        Awaitable WillExitAsync();

        void DidExit();

        Awaitable CleanupAsync();
    }
}