using System;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class MonoBehaviourDestroyedEventDispatcher : MonoBehaviour
    {
        private void OnDestroy()
        {
            Dispatch();
        }

        internal void Dispatch()
        {
            var onDispatch = OnDispatch;
            OnDispatch = null;
            onDispatch?.Invoke();
        }

        public event Action OnDispatch;
    }
}
