using UnityEngine;

namespace UnityScreenNavigator
{
    internal interface IModalBackdropHandler
    {
        Awaitable BeforeModalEnter(Modal modal, int modalIndex, bool playAnimation);

        void AfterModalEnter(Modal modal, int modalIndex, bool playAnimation);

        Awaitable BeforeModalExit(Modal modal, int modalIndex, bool playAnimation);

        void AfterModalExit(Modal modal, int modalIndex, bool playAnimation);
    }
}