using UnityEngine;

namespace UnityScreenNavigator
{
    public interface ITransitionAnimation : IAnimation
    {
        void SetPartner(RectTransform partnerRectTransform);

        void Setup(RectTransform rectTransform);
    }
}
