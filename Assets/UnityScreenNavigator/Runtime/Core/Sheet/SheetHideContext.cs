namespace UnityScreenNavigator
{
    internal sealed class SheetHideContext
    {
        private SheetHideContext(string exitSheetId, Sheet exitSheet)
        {
            ExitSheetId = exitSheetId;
            ExitSheet = exitSheet;
        }

        public string ExitSheetId { get; }
        public Sheet ExitSheet { get; }

        public static SheetHideContext Create(string exitSheetId, Sheet exitSheet)
        {
            return new SheetHideContext(exitSheetId, exitSheet);
        }
    }
}