using System;
using UnityEngine;
using UnityScreenNavigator.Runtime.Foundation.AssetLoader;

namespace UnityScreenNavigator.Runtime.Foundation.Coroutine
{
    internal sealed class AwaitableProcess
    {
        private readonly CoroutineManager _manager;
        private readonly bool _throwException;
        private bool _stopped;

        internal AwaitableProcess(CoroutineManager manager)
        {
            _manager = manager;
            _throwException = manager.ThrowException;
        }

        private bool IsStopped => _stopped || _manager == null;

        internal void Stop()
        {
            _stopped = true;
        }

        internal async Awaitable RunAsync<T>(Func<AwaitableProcess, Awaitable<T>> start, IAsyncProcessHandleSetter handle)
        {
            T result;
            try
            {
                result = await start(this);
            }
            catch (Exception exception)
            {
                if (IsStopped)
                    return;

                handle.Error(exception);
                if (_throwException)
                    Debug.LogException(exception);
                return;
            }

            if (!IsStopped)
                handle.Complete(result);
        }

        internal async Awaitable WaitForNestedOperation(Awaitable operation)
        {
            try
            {
                await operation;
            }
            catch (Exception exception) when (_throwException && !IsStopped)
            {
                // Unity logged nested iterator failures outside ProcessRoutine and left the parent handle pending.
                Stop();
                Debug.LogException(exception);
                throw;
            }

            if (IsStopped)
                throw new OperationCanceledException();
        }

        internal async Awaitable<WaitUntil> WaitForLoad(AssetLoadHandle handle)
        {
            // Preload exposes the last yield instruction as its result for pending loads.
            WaitUntil wait = null;
            if (!handle.IsDone)
            {
                wait = new WaitUntil(() => handle.IsDone);
                while (wait.keepWaiting)
                {
                    await Awaitable.NextFrameAsync();
                    if (IsStopped)
                        throw new OperationCanceledException();
                }
            }

            if (handle.Status == AssetLoadStatus.Failed)
                throw handle.OperationException;

            return wait;
        }
    }
}
