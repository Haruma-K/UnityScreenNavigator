using System.Collections.Generic;

namespace UnityScreenNavigator
{
    internal readonly struct PagePushContext
    {
        public string EnterPageId { get; }
        public Page EnterPage { get; }

        public string ExitPageId { get; }
        public Page ExitPage { get; }

        public bool IsExitPageStacked { get; }
        public bool ShouldRemoveExitPage => ExitPageId != null && (!IsExitPageStacked || ExitPage == null);

        private PagePushContext(
            string enterPageId,
            Page enterPage,
            string exitPageId,
            Page exitPage,
            bool isExitPageStacked
        )
        {
            EnterPageId = enterPageId;
            EnterPage = enterPage;
            ExitPageId = exitPageId;
            ExitPage = exitPage;
            IsExitPageStacked = isExitPageStacked;
        }

        public static PagePushContext Create(
            string pageId,
            Page enterPage,
            List<string> orderedPageIds,
            Dictionary<string, Page> pages,
            bool isExitPageStacked
        )
        {
            var hasExit = orderedPageIds.Count > 0;
            var exitPageId = hasExit ? orderedPageIds[orderedPageIds.Count - 1] : null;

            var exitPage = hasExit ? pages[exitPageId] : null;

            return new PagePushContext(pageId, enterPage, exitPageId, exitPage, isExitPageStacked);
        }
    }
}