using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityScreenNavigator.Runtime.Foundation.Coroutine
{
    internal class CoroutineManager : MonoBehaviour
    {
        private static CoroutineManager _instance;

        private readonly Dictionary<int, UnityEngine.Coroutine> _runningCoroutines =
            new Dictionary<int, UnityEngine.Coroutine>();

        private readonly Dictionary<int, AwaitableProcess> _runningAwaitables = new();

        private int _currentId;

        public static CoroutineManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    var gameObj = new GameObject($"{nameof(UnityScreenNavigator)}.{nameof(CoroutineManager)}");
                    DontDestroyOnLoad(gameObj);
                    _instance = gameObj.AddComponent<CoroutineManager>();
                }

                return _instance;
            }
        }

        public bool ThrowException { get; set; } = true;

        /// <summary>
        ///     コルーチンを開始します。
        /// </summary>
        /// <param name="routine"></param>
        /// <returns></returns>
        public AsyncProcessHandle Run(IEnumerator routine)
        {
            if (routine == null)
            {
                throw new ArgumentNullException(nameof(routine));
            }

            var id = _currentId++;
            var handle = new AsyncProcessHandle(id);
            var handleSetter = (IAsyncProcessHandleSetter)handle;

            void OnComplete(object result)
            {
                handleSetter.Complete(result);
            }

            void OnError(Exception ex)
            {
                handleSetter.Error(ex);
            }

            void OnTerminate()
            {
                _runningCoroutines.Remove(id);
            }

            var coroutine = StartCoroutineInternal(routine, ThrowException, OnComplete,
                OnError, OnTerminate);
            _runningCoroutines.Add(id, coroutine);
            return handle;
        }

        internal AsyncProcessHandle RunTransition(Func<AwaitableProcess, Awaitable> start)
        {
            return RunAwaitable(RunAsync);

            async Awaitable<IEnumerator> RunAsync(AwaitableProcess process)
            {
                await start(process);
                // The last yield of a v1 transition was an exhausted nested iterator.
                return CompletedTransition();
            }

            static IEnumerator CompletedTransition()
            {
                yield break;
            }
        }

        internal AsyncProcessHandle RunAwaitable<T>(Func<AwaitableProcess, Awaitable<T>> start)
        {
            var handle = new AsyncProcessHandle(_currentId++);
            var process = new AwaitableProcess(this);
            _runningAwaitables.Add(handle.Id, process);
            CompleteAsync().Forget();
            return handle;

            async Awaitable CompleteAsync()
            {
                try
                {
                    await process.RunAsync(start, handle);
                }
                finally
                {
                    _runningAwaitables.Remove(handle.Id);
                }
            }
        }

#if !USN_USE_ASYNC_METHODS
        internal Awaitable RunAsAwaitable(IEnumerator routine)
        {
            if (routine == null)
                throw new ArgumentNullException(nameof(routine));

            var completion = new AwaitableCompletionSource();
            var awaitable = completion.Awaitable;
            StartCoroutineInternal(EnumerateNestedRoutines(routine), false, _ => completion.SetResult(),
                completion.SetException);
            return awaitable;
        }

        // Keep nested lifecycle iterators inside ProcessRoutine's exception boundary.
        private static IEnumerator EnumerateNestedRoutines(IEnumerator routine)
        {
            var routines = new Stack<IEnumerator>();
            routines.Push(routine);
            while (routines.Count > 0)
            {
                var currentRoutine = routines.Peek();
                if (!currentRoutine.MoveNext())
                {
                    routines.Pop();
                    continue;
                }

                var instruction = currentRoutine.Current;
                if (instruction is IEnumerator nestedRoutine)
                    routines.Push(nestedRoutine);
                else
                    yield return instruction;
            }
        }
#endif

        public void Stop(AsyncProcessHandle handle)
        {
            if (_runningAwaitables.TryGetValue(handle.Id, out var process))
            {
                process.Stop();
                _runningAwaitables.Remove(handle.Id);
                return;
            }

            var coroutine = _runningCoroutines[handle.Id];
            StopCoroutine(coroutine);
            _runningCoroutines.Remove(handle.Id);
        }

        private UnityEngine.Coroutine StartCoroutineInternal(IEnumerator routine, bool throwException = true,
            Action<object> onComplete = null, Action<Exception> onError = null, Action onTerminate = null)
        {
            return StartCoroutine(ProcessRoutine(routine, throwException, onComplete, onError, onTerminate));
        }

        private IEnumerator ProcessRoutine(IEnumerator routine, bool throwException = true,
            Action<object> onComplete = null, Action<Exception> onError = null, Action onTerminate = null)
        {
            object current = null;
            while (true)
            {
                Exception ex = null;
                try
                {
                    if (!routine.MoveNext())
                    {
                        break;
                    }

                    current = routine.Current;
                }
                catch (Exception e)
                {
                    ex = e;
                    onError?.Invoke(e);
                    onTerminate?.Invoke();
                    if (throwException)
                    {
                        throw;
                    }
                }

                if (ex != null)
                {
                    yield return ex;
                    yield break;
                }

                yield return current;
            }

            onComplete?.Invoke(current);
            onTerminate?.Invoke();
        }
    }
}