using UnityEngine;

namespace UnityScreenNavigator
{
    public interface ISheetLifecycleEvent
    {
        Awaitable Initialize();

        Awaitable WillEnter();

        void DidEnter();

        Awaitable WillExit();

        void DidExit();

        Awaitable Cleanup();
    }
}