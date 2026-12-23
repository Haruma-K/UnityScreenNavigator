using UnityScreenNavigator.Runtime.Core.Modal;
using UnityScreenNavigator.Runtime.Core.Shared;

namespace UnityScreenNavigator.Tests.PlayMode.Core.Modal
{
    public sealed class RecordingBackdropOrderAnimation : TransitionAnimationBehaviour
    {
        public override float Duration => 0.1f;
        public int BackdropIndexAtSetup { get; private set; } = -1;

        public override void Setup()
        {
            var backdrop = RectTransform.parent.GetComponentInChildren<ModalBackdrop>();
            BackdropIndexAtSetup = backdrop.transform.GetSiblingIndex();
        }

        public override void SetTime(float time)
        {
        }
    }
}
