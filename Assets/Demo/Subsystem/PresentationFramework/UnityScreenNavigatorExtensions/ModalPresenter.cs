using UnityEngine;
using UnityScreenNavigator;

namespace Demo.Subsystem.PresentationFramework.UnityScreenNavigatorExtensions
{
    public abstract class ModalPresenter<TModal> : Presenter<TModal>, IModalPresenter where TModal : Modal
    {
        protected ModalPresenter(TModal view) : base(view)
        {
            View = view;
        }

        private TModal View { get; }

        Awaitable IModalLifecycleEvent.InitializeAsync()
        {
            return ViewDidLoad(View);
        }

        Awaitable IModalLifecycleEvent.WillPushEnterAsync()
        {
            return ViewWillPushEnter(View);
        }

        void IModalLifecycleEvent.DidPushEnter()
        {
            ViewDidPushEnter(View);
        }

        Awaitable IModalLifecycleEvent.WillPushExitAsync()
        {
            return ViewWillPushExit(View);
        }

        void IModalLifecycleEvent.DidPushExit()
        {
            ViewDidPushExit(View);
        }

        Awaitable IModalLifecycleEvent.WillPopEnterAsync()
        {
            return ViewWillPopEnter(View);
        }

        void IModalLifecycleEvent.DidPopEnter()
        {
            ViewDidPopEnter(View);
        }

        Awaitable IModalLifecycleEvent.WillPopExitAsync()
        {
            return ViewWillPopExit(View);
        }

        void IModalLifecycleEvent.DidPopExit()
        {
            ViewDidPopExit(View);
        }

        Awaitable IModalLifecycleEvent.CleanupAsync()
        {
            return ViewWillDestroy(View);
        }

        protected virtual Awaitable ViewDidLoad(TModal view)
        {
            return AwaitableUtility.Completed();
        }


        protected virtual Awaitable ViewWillPushEnter(TModal view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidPushEnter(TModal view)
        {
        }

        protected virtual Awaitable ViewWillPushExit(TModal view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidPushExit(TModal view)
        {
        }

        protected virtual Awaitable ViewWillPopEnter(TModal view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidPopEnter(TModal view)
        {
        }

        protected virtual Awaitable ViewWillPopExit(TModal view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidPopExit(TModal view)
        {
        }

        protected virtual Awaitable ViewWillDestroy(TModal view)
        {
            return AwaitableUtility.Completed();
        }

        protected override void Initialize(TModal view)
        {
            // The lifecycle event of the view will be added with priority 0.
            // Presenters should be processed after the view so set the priority to 1.
            view.AddLifecycleEvent(this, 1);
        }

        protected override void Dispose(TModal view)
        {
            view.RemoveLifecycleEvent(this);
        }
    }
}
