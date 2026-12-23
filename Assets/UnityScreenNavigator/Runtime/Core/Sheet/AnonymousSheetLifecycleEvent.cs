using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityScreenNavigator.Runtime.Core.Sheet
{
    public sealed class AnonymousSheetLifecycleEvent : ISheetLifecycleEvent
    {
        public AnonymousSheetLifecycleEvent(Func<Awaitable> initialize = null,
            Func<Awaitable> onWillEnter = null, Action onDidEnter = null,
            Func<Awaitable> onWillExit = null, Action onDidExit = null,
            Func<Awaitable> onCleanup = null)
        {
            if (initialize != null)
                OnInitialize.Add(initialize);

            if (onWillEnter != null)
                OnWillEnter.Add(onWillEnter);

            OnDidEnter = onDidEnter;

            if (onWillExit != null)
                OnWillExit.Add(onWillExit);

            OnDidExit = onDidExit;

            if (onCleanup != null)
                OnCleanup.Add(onCleanup);
        }

        public List<Func<Awaitable>> OnInitialize { get; } = new List<Func<Awaitable>>();
        public List<Func<Awaitable>> OnWillEnter { get; } = new List<Func<Awaitable>>();
        public List<Func<Awaitable>> OnWillExit { get; } = new List<Func<Awaitable>>();
        public List<Func<Awaitable>> OnCleanup { get; } = new List<Func<Awaitable>>();

        Awaitable ISheetLifecycleEvent.Initialize()
        {
            return AwaitableExtensions.WhenAll(OnInitialize.Select(x => x.Invoke()).ToArray());
        }


        Awaitable ISheetLifecycleEvent.WillEnter()
        {
            return AwaitableExtensions.WhenAll(OnWillEnter.Select(x => x.Invoke()).ToArray());
        }

        void ISheetLifecycleEvent.DidEnter()
        {
            OnDidEnter?.Invoke();
        }


        Awaitable ISheetLifecycleEvent.WillExit()
        {
            return AwaitableExtensions.WhenAll(OnWillExit.Select(x => x.Invoke()).ToArray());
        }

        void ISheetLifecycleEvent.DidExit()
        {
            OnDidExit?.Invoke();
        }


        Awaitable ISheetLifecycleEvent.Cleanup()
        {
            return AwaitableExtensions.WhenAll(OnCleanup.Select(x => x.Invoke()).ToArray());
        }

        public event Action OnDidEnter;
        public event Action OnDidExit;
    }
}
