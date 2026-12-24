using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Modal
{
    public sealed class AnonymousModalLifecycleEvent : IModalLifecycleEvent
    {
        public AnonymousModalLifecycleEvent(Func<Awaitable> initialize = null,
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

        Awaitable IModalLifecycleEvent.Initialize()
        {
            return AwaitableExtensions.WhenAll(OnInitialize.Select(x => x.Invoke()).ToArray());
        }

        Awaitable IModalLifecycleEvent.WillPushEnter()
        {
            return AwaitableExtensions.WhenAll(OnWillPushEnter.Select(x => x.Invoke()).ToArray());
        }

        void IModalLifecycleEvent.DidPushEnter()
        {
            OnDidPushEnter?.Invoke();
        }

        Awaitable IModalLifecycleEvent.WillPushExit()
        {
            return AwaitableExtensions.WhenAll(OnWillPushExit.Select(x => x.Invoke()).ToArray());
        }

        void IModalLifecycleEvent.DidPushExit()
        {
            OnDidPushExit?.Invoke();
        }

        Awaitable IModalLifecycleEvent.WillPopEnter()
        {
            return AwaitableExtensions.WhenAll(OnWillPopEnter.Select(x => x.Invoke()).ToArray());
        }

        void IModalLifecycleEvent.DidPopEnter()
        {
            OnDidPopEnter?.Invoke();
        }

        Awaitable IModalLifecycleEvent.WillPopExit()
        {
            return AwaitableExtensions.WhenAll(OnWillPopExit.Select(x => x.Invoke()).ToArray());
        }

        void IModalLifecycleEvent.DidPopExit()
        {
            OnDidPopExit?.Invoke();
        }

        Awaitable IModalLifecycleEvent.Cleanup()
        {
            return AwaitableExtensions.WhenAll(OnCleanup.Select(x => x.Invoke()).ToArray());
        }

        public event Action OnDidPushEnter;
        public event Action OnDidPushExit;
        public event Action OnDidPopEnter;
        public event Action OnDidPopExit;
    }
}
