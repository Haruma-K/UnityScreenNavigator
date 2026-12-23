using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Page
{
    public sealed class AnonymousPageLifecycleEvent : IPageLifecycleEvent
    {
        public AnonymousPageLifecycleEvent(Func<Awaitable> initialize = null,
            Func<Awaitable> onWillPushEnter = null, Action onDidPushEnter = null,
            Func<Awaitable> onWillPushExit = null, Action onDidPushExit = null,
            Func<Awaitable> onWillPopEnter = null, Action onDidPopEnter = null,
            Func<Awaitable> onWillPopExit = null, Action onDidPopExit = null,
            Func<Awaitable> onCleanup = null)
        {
            if (initialize != null)
                OnInitialize.Add(initialize);

            if (onWillPushEnter != null)
                OnWillPushEnter.Add(onWillPushEnter);

            OnDidPushEnter = onDidPushEnter;

            if (onWillPushExit != null)
                OnWillPushExit.Add(onWillPushExit);

            OnDidPushExit = onDidPushExit;

            if (onWillPopEnter != null)
                OnWillPopEnter.Add(onWillPopEnter);

            OnDidPopEnter = onDidPopEnter;

            if (onWillPopExit != null)
                OnWillPopExit.Add(onWillPopExit);

            OnDidPopExit = onDidPopExit;

            if (onCleanup != null)
                OnCleanup.Add(onCleanup);
        }

        public List<Func<Awaitable>> OnInitialize { get; } = new List<Func<Awaitable>>();
        public List<Func<Awaitable>> OnWillPushEnter { get; } = new List<Func<Awaitable>>();
        public List<Func<Awaitable>> OnWillPushExit { get; } = new List<Func<Awaitable>>();
        public List<Func<Awaitable>> OnWillPopEnter { get; } = new List<Func<Awaitable>>();
        public List<Func<Awaitable>> OnWillPopExit { get; } = new List<Func<Awaitable>>();
        public List<Func<Awaitable>> OnCleanup { get; } = new List<Func<Awaitable>>();

        Awaitable IPageLifecycleEvent.Initialize()
        {
            return AwaitableExtensions.WhenAll(OnInitialize.Select(x => x.Invoke()).ToArray());
        }

        Awaitable IPageLifecycleEvent.WillPushEnter()
        {
            return AwaitableExtensions.WhenAll(OnWillPushEnter.Select(x => x.Invoke()).ToArray());
        }

        void IPageLifecycleEvent.DidPushEnter()
        {
            OnDidPushEnter?.Invoke();
        }

        Awaitable IPageLifecycleEvent.WillPushExit()
        {
            return AwaitableExtensions.WhenAll(OnWillPushExit.Select(x => x.Invoke()).ToArray());
        }

        void IPageLifecycleEvent.DidPushExit()
        {
            OnDidPushExit?.Invoke();
        }

        Awaitable IPageLifecycleEvent.WillPopEnter()
        {
            return AwaitableExtensions.WhenAll(OnWillPopEnter.Select(x => x.Invoke()).ToArray());
        }

        void IPageLifecycleEvent.DidPopEnter()
        {
            OnDidPopEnter?.Invoke();
        }

        Awaitable IPageLifecycleEvent.WillPopExit()
        {
            return AwaitableExtensions.WhenAll(OnWillPopExit.Select(x => x.Invoke()).ToArray());
        }

        void IPageLifecycleEvent.DidPopExit()
        {
            OnDidPopExit?.Invoke();
        }

        Awaitable IPageLifecycleEvent.Cleanup()
        {
            return AwaitableExtensions.WhenAll(OnCleanup.Select(x => x.Invoke()).ToArray());
        }

        public event Action OnDidPushEnter;
        public event Action OnDidPushExit;
        public event Action OnDidPopEnter;
        public event Action OnDidPopExit;
    }
}
