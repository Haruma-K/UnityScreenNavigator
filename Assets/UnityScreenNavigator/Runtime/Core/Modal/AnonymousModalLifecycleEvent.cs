using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator
{
    public sealed class AnonymousModalLifecycleEvent : IModalLifecycleEvent
    {
        public AnonymousModalLifecycleEvent(Func<Awaitable> onInitialize = null,
            Func<Awaitable> onWillPushEnter = null, Action onDidPushEnter = null,
            Func<Awaitable> onWillPushExit = null, Action onDidPushExit = null,
            Func<Awaitable> onWillPopEnter = null, Action onDidPopEnter = null,
            Func<Awaitable> onWillPopExit = null, Action onDidPopExit = null,
            Func<Awaitable> onCleanup = null)
        {
            if (onInitialize != null)
                OnInitialize.Add(onInitialize);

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

        Awaitable IModalLifecycleEvent.InitializeAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnInitialize, x => x.Invoke());
        }

        Awaitable IModalLifecycleEvent.WillPushEnterAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnWillPushEnter, x => x.Invoke());
        }

        void IModalLifecycleEvent.DidPushEnter()
        {
            OnDidPushEnter?.Invoke();
        }

        Awaitable IModalLifecycleEvent.WillPushExitAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnWillPushExit, x => x.Invoke());
        }

        void IModalLifecycleEvent.DidPushExit()
        {
            OnDidPushExit?.Invoke();
        }

        Awaitable IModalLifecycleEvent.WillPopEnterAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnWillPopEnter, x => x.Invoke());
        }

        void IModalLifecycleEvent.DidPopEnter()
        {
            OnDidPopEnter?.Invoke();
        }

        Awaitable IModalLifecycleEvent.WillPopExitAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnWillPopExit, x => x.Invoke());
        }

        void IModalLifecycleEvent.DidPopExit()
        {
            OnDidPopExit?.Invoke();
        }

        Awaitable IModalLifecycleEvent.CleanupAsync()
        {
            return LifecycleEventExecutor.ExecuteInParallel(OnCleanup, x => x.Invoke());
        }

        public event Action OnDidPushEnter;
        public event Action OnDidPushExit;
        public event Action OnDidPopEnter;
        public event Action OnDidPopExit;
    }
}
