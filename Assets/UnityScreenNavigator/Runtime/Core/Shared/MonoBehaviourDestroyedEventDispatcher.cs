using System;
using UnityEngine;

namespace UnityScreenNavigator
{
    internal sealed class MonoBehaviourDestroyedEventDispatcher : MonoBehaviour
    {
        internal static void WatchBeforeAwake(MonoBehaviour target, Action onDestroyed)
        {
            if (target != null && !target.didAwake)
                WatchAsync().Forget();

            async Awaitable WatchAsync()
            {
                // Unity skips OnDestroy for objects that have never been active.
                var exitCancellationToken = Application.exitCancellationToken;
                while (target != null && !target.didAwake)
                    await Awaitable.NextFrameAsync(exitCancellationToken);

                if (target == null)
                    onDestroyed();
            }
        }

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
