namespace UnityScreenNavigator
{
    internal interface IScreenContainer
    {
        bool IsInTransition { get; }

        void SetInteractionLocked(bool locked);
    }
}