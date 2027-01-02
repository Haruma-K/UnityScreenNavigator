using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator
{
    public sealed class AnonymousSheetLifecycleEvent : ISheetLifecycleEvent
    {
        public AnonymousSheetLifecycleEvent(Func<Awaitable> onInitialize = null,
            Func<Awaitable> onWillEnter = null, Action onDidEnter = null,
            Func<Awaitable> onWillExit = null, Action onDidExit = null,
            Func<Awaitable> onCleanup = null)
        {
            if (onInitialize != null)
                OnInitialize.Add(onInitialize);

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

        Awaitable ISheetLifecycleEvent.InitializeAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnInitialize, x => x.Invoke());
        }


        Awaitable ISheetLifecycleEvent.WillEnterAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnWillEnter, x => x.Invoke());
        }

        void ISheetLifecycleEvent.DidEnter()
        {
            OnDidEnter?.Invoke();
        }


        Awaitable ISheetLifecycleEvent.WillExitAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnWillExit, x => x.Invoke());
        }

        void ISheetLifecycleEvent.DidExit()
        {
            OnDidExit?.Invoke();
        }


        Awaitable ISheetLifecycleEvent.CleanupAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnCleanup, x => x.Invoke());
        }

        public event Action OnDidEnter;
        public event Action OnDidExit;
    }
}
