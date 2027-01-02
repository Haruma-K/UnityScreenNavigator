using System;
using UnityEngine;

namespace UnityScreenNavigator
{
    public static class PageExtensions
    {
        public static void AddLifecycleEvent(this Page self, Func<Awaitable> onInitialize = null,
            Func<Awaitable> onWillPushEnter = null, Action onDidPushEnter = null,
            Func<Awaitable> onWillPushExit = null, Action onDidPushExit = null,
            Func<Awaitable> onWillPopEnter = null, Action onDidPopEnter = null,
            Func<Awaitable> onWillPopExit = null, Action onDidPopExit = null, Func<Awaitable> onCleanup = null,
            int priority = 0)
        {
            var lifecycleEvent = new AnonymousPageLifecycleEvent(onInitialize, onWillPushEnter, onDidPushEnter,
                onWillPushExit, onDidPushExit, onWillPopEnter, onDidPopEnter, onWillPopExit, onDidPopExit,
                onCleanup);
            self.AddLifecycleEvent(lifecycleEvent, priority);
        }
    }
}
