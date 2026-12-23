using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Sheet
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