using System;
using System.Collections.Generic;

namespace UnityScreenNavigator
{
    internal readonly struct PagePopContext
    {
        public IReadOnlyList<string> ExitPageIds { get; }
        public IReadOnlyList<Page> ExitPages { get; }

        public string ExitPageId => ExitPageIds[0];
        public Page ExitPage => ExitPages[0];

        public Page EnterPage { get; }

        private PagePopContext(
            IReadOnlyList<string> exitPageIds,
            IReadOnlyList<Page> exitPages,
            Page enterPage
        )
        {
            ExitPageIds = exitPageIds;
            ExitPages = exitPages;
            EnterPage = enterPage;
        }

        public static PagePopContext Create(
            IReadOnlyList<string> orderedPageIds,
            IReadOnlyDictionary<string, Page> pages,
            int popCount
        )
        {
            var exitPageIds = new List<string>();
            var exitPages = new List<Page>();

            for (var i = orderedPageIds.Count - 1; i >= orderedPageIds.Count - popCount; i--)
            {
                var id = orderedPageIds[i];
                exitPageIds.Add(id);
                exitPages.Add(pages[id]);
            }

            var enterIndex = orderedPageIds.Count - popCount - 1;
            var enterId = enterIndex >= 0 ? orderedPageIds[enterIndex] : null;
            var enter = enterId != null ? pages[enterId] : null;

            return new PagePopContext(exitPageIds, exitPages, enter);
        }

        internal static int CalculatePopCount(IReadOnlyList<string> orderedPageIds, string destinationPageId)
        {
            var popCount = 0;
            for (var i = orderedPageIds.Count - 1; i >= 0; i--)
            {
                var pageId = orderedPageIds[i];
                if (pageId == destinationPageId)
                    break;

                popCount++;
            }

            if (popCount == orderedPageIds.Count)
                throw new ArgumentException($"The page with id '{destinationPageId}' is not found.",
                    nameof(destinationPageId));

            if (popCount == 0)
                throw new ArgumentException($"The page with id '{destinationPageId}' is already the top page.",
                    nameof(destinationPageId));

            return popCount;
        }
    }
}