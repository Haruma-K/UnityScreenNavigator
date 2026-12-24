using System;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class MonoBehaviourDestroyedEventDispatcher : MonoBehaviour
    {
        private void OnDestroy()
        {
            OnDispatch?.Invoke();
        }

        public event Action OnDispatch;
    }
}
