using System;
using System.Collections.Generic;

namespace UnityScreenNavigator
{
    internal readonly struct SheetShowContext
    {
        public string SheetId { get; }
        public Sheet EnterSheet { get; }

        public Sheet ExitSheet { get; }

        private SheetShowContext(string sheetId, Sheet enterSheet, Sheet exitSheet)
        {
            SheetId = sheetId;
            EnterSheet = enterSheet;
            ExitSheet = exitSheet;
        }

        public static SheetShowContext Create(
            string sheetId,
            string currentSheetId,
            Dictionary<string, Sheet> sheets
        )
        {
            if (!sheets.TryGetValue(sheetId, out var enterSheet))
                throw new ArgumentException($"The sheet with id '{sheetId}' is not found.", nameof(sheetId));

            var exitSheet = currentSheetId != null ? sheets[currentSheetId] : null;

            return new SheetShowContext(sheetId, enterSheet, exitSheet);
        }
    }
}