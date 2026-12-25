namespace UnityScreenNavigator
{
    internal interface IScreenContainer
    {
        bool IsInTransition { get; }

        bool Interactable { get; set; }
    }
}