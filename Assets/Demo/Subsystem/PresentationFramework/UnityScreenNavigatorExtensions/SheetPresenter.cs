using UnityEngine;
using UnityScreenNavigator;
using UnityScreenNavigator.Runtime.Core.Sheet;

namespace Demo.Subsystem.PresentationFramework.UnityScreenNavigatorExtensions
{
    public abstract class SheetPresenter<TSheet> : Presenter<TSheet>, ISheetPresenter
        where TSheet : Sheet
    {
        protected SheetPresenter(TSheet view) : base(view)
        {
            View = view;
        }

        private TSheet View { get; }

        Awaitable ISheetLifecycleEvent.Initialize()
        {
            return ViewDidLoad(View);
        }

        Awaitable ISheetLifecycleEvent.WillEnter()
        {
            return ViewWillEnter(View);
        }

        void ISheetLifecycleEvent.DidEnter()
        {
            ViewDidEnter(View);
        }

        Awaitable ISheetLifecycleEvent.WillExit()
        {
            return ViewWillExit(View);
        }

        void ISheetLifecycleEvent.DidExit()
        {
            ViewDidExit(View);
        }

        Awaitable ISheetLifecycleEvent.Cleanup()
        {
            return ViewWillDestroy(View);
        }

        protected virtual Awaitable ViewDidLoad(TSheet view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual Awaitable ViewWillEnter(TSheet view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidEnter(TSheet view)
        {
        }

        protected virtual Awaitable ViewWillExit(TSheet view)
        {
            return AwaitableUtility.Completed();
        }

        protected virtual void ViewDidExit(TSheet view)
        {
        }

        protected virtual Awaitable ViewWillDestroy(TSheet view)
        {
            return AwaitableUtility.Completed();
        }

        protected override void Initialize(TSheet view)
        {
            // The lifecycle event of the view will be added with priority 0.
            // Presenters should be processed after the view so set the priority to 1.
            view.AddLifecycleEvent(this, 1);
        }

        protected override void Dispose(TSheet view)
        {
            view.RemoveLifecycleEvent(this);
        }
    }
}
