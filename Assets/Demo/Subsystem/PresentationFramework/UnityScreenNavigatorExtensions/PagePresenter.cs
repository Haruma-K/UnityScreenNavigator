using UnityEngine;
using UnityScreenNavigator;
using UnityScreenNavigator.Runtime.Core.Page;

namespace Demo.Subsystem.PresentationFramework.UnityScreenNavigatorExtensions
{
    public abstract class PagePresenter<TPage> : Presenter<TPage>, IPagePresenter where TPage : Page
    {
        protected PagePresenter(TPage view) : base(view)
        {
            View = view;
        }

        private TPage View { get; }

        Awaitable IPageLifecycleEvent.Initialize()
        {
            return ViewDidLoad(View);
        }

        Awaitable IPageLifecycleEvent.WillPushEnter()
        {
            return ViewWillPushEnter(View);
        }

        void IPageLifecycleEvent.DidPushEnter()
        {
            ViewDidPushEnter(View);
        }

        Awaitable IPageLifecycleEvent.WillPushExit()
        {
            return ViewWillPushExit(View);
        }

        void IPageLifecycleEvent.DidPushExit()
        {
            ViewDidPushExit(View);
        }

        Awaitable IPageLifecycleEvent.WillPopEnter()
        {
            return ViewWillPopEnter(View);
        }

        void IPageLifecycleEvent.DidPopEnter()
        {
            ViewDidPopEnter(View);
        }

        Awaitable IPageLifecycleEvent.WillPopExit()
        {
            return ViewWillPopExit(View);
        }

        void IPageLifecycleEvent.DidPopExit()
        {
            ViewDidPopExit(View);
        }

        Awaitable IPageLifecycleEvent.Cleanup()
        {
            return ViewWillDestroy(View);
        }

        protected virtual Awaitable ViewDidLoad(TPage view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual Awaitable ViewWillPushEnter(TPage view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidPushEnter(TPage view)
        {
        }

        protected virtual Awaitable ViewWillPushExit(TPage view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidPushExit(TPage view)
        {
        }

        protected virtual Awaitable ViewWillPopEnter(TPage view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidPopEnter(TPage view)
        {
        }

        protected virtual Awaitable ViewWillPopExit(TPage view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidPopExit(TPage view)
        {
        }

        protected virtual Awaitable ViewWillDestroy(TPage view)
        {
            return AwaitableUtility.Completed();
        }

        protected override void Initialize(TPage view)
        {
            // The lifecycle event of the view will be added with priority 0.
            // Presenters should be processed after the view so set the priority to 1.
            view.AddLifecycleEvent(this, 1);
        }

        protected override void Dispose(TPage view)
        {
            view.RemoveLifecycleEvent(this);
        }
    }
}
