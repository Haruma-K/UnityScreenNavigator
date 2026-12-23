using System;
using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Sheet
{
    public static class SheetExtensions
    {
        public static void AddLifecycleEvent(this Sheet self, Func<Awaitable> initialize = null,
            Func<Awaitable> onWillEnter = null, Action onDidEnter = null, Func<Awaitable> onWillExit = null,
            Action onDidExit = null, Func<Awaitable> onCleanup = null, int priority = 0)
        {
            var lifecycleEvent = new AnonymousSheetLifecycleEvent(initialize, onWillEnter, onDidEnter, onWillExit,
                onDidExit, onCleanup);
            self.AddLifecycleEvent(lifecycleEvent, priority);
        }
    }
}
