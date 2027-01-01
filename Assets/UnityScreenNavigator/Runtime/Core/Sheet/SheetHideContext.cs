namespace UnityScreenNavigator
{
    internal sealed class SheetHideContext
    {
        public SheetHideContext(Sheet exitSheet)
        {
            ExitSheet = exitSheet;
        }

        public Sheet ExitSheet { get; }
    }
}