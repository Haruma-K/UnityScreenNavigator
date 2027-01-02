using System;

namespace UnityScreenNavigator
{
    public static class SheetContainerExtensions
    {
        public static void AddCallbackReceiver(this SheetContainer self,
            Action<(Sheet enterSheet, Sheet exitSheet)> onBeforeShow = null,
            Action<(Sheet enterSheet, Sheet exitSheet)> onAfterShow = null,
            Action<Sheet> onBeforeHide = null, Action<Sheet> onAfterHide = null)
        {
            var callbackReceiver =
                new AnonymousSheetContainerCallbackReceiver(onBeforeShow, onAfterShow, onBeforeHide, onAfterHide);
            self.AddCallbackReceiver(callbackReceiver);
        }
    }
}