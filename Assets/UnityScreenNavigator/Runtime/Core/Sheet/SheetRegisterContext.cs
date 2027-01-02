namespace UnityScreenNavigator
{
    internal sealed class SheetRegisterContext
    {
        public string ResourceKey { get; }
        public string SheetId { get; }
        public Sheet Sheet { get; private set; }

        public SheetRegisterContext(string resourceKey, string sheetId, Sheet sheet)
        {
            ResourceKey = resourceKey;
            SheetId = sheetId;
            Sheet = sheet;
        }
    }
}