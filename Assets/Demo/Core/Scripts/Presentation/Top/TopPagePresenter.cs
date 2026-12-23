using Demo.Core.Scripts.Presentation.Shared;
using Demo.Core.Scripts.View.Top;
using Demo.Subsystem.Misc;
using R3;
using UnityEngine;

namespace Demo.Core.Scripts.Presentation.Top
{
    public sealed class TopPagePresenter : PagePresenterBase<TopPage, TopView, TopViewState>
    {
        public TopPagePresenter(TopPage view, ITransitionService transitionService) : base(view, transitionService)
        {
        }

        protected override Awaitable ViewDidLoad(TopPage view, TopViewState viewState)
        {
            viewState.OnClicked.Subscribe(_ => TransitionService.TopPageClicked()).AddTo(this);

            return base.ViewDidLoad(view, viewState);
        }
    }
}
