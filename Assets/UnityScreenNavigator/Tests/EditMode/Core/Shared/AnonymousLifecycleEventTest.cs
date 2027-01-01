#nullable enable

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace UnityScreenNavigator.Tests.EditMode.Core.Shared
{
    public sealed class AnonymousLifecycleEventTest
    {
        public sealed class ExecuteAsyncCallbacks
        {
            private static IEnumerable<AsyncCallbacksCase> AsyncCallbacksCases()
            {
                yield return PageCase("Initialize", x => x.OnInitialize, x => x.InitializeAsync());
                yield return PageCase("WillPushEnter", x => x.OnWillPushEnter, x => x.WillPushEnterAsync());
                yield return PageCase("WillPushExit", x => x.OnWillPushExit, x => x.WillPushExitAsync());
                yield return PageCase("WillPopEnter", x => x.OnWillPopEnter, x => x.WillPopEnterAsync());
                yield return PageCase("WillPopExit", x => x.OnWillPopExit, x => x.WillPopExitAsync());
                yield return PageCase("Cleanup", x => x.OnCleanup, x => x.CleanupAsync());

                yield return ModalCase("Initialize", x => x.OnInitialize, x => x.InitializeAsync());
                yield return ModalCase("WillPushEnter", x => x.OnWillPushEnter, x => x.WillPushEnterAsync());
                yield return ModalCase("WillPushExit", x => x.OnWillPushExit, x => x.WillPushExitAsync());
                yield return ModalCase("WillPopEnter", x => x.OnWillPopEnter, x => x.WillPopEnterAsync());
                yield return ModalCase("WillPopExit", x => x.OnWillPopExit, x => x.WillPopExitAsync());
                yield return ModalCase("Cleanup", x => x.OnCleanup, x => x.CleanupAsync());

                yield return SheetCase("Initialize", x => x.OnInitialize, x => x.InitializeAsync());
                yield return SheetCase("WillEnter", x => x.OnWillEnter, x => x.WillEnterAsync());
                yield return SheetCase("WillExit", x => x.OnWillExit, x => x.WillExitAsync());
                yield return SheetCase("Cleanup", x => x.OnCleanup, x => x.CleanupAsync());
            }

            [Test]
            public async Task 途中のコールバックが同期的に例外を投げる_残りも開始し全員の完了を待ってから同じ例外を投げる(
                [ValueSource(nameof(AsyncCallbacksCases))] AsyncCallbacksCase asyncCallbacksCase)
            {
                var firstCompletionSource = new AwaitableCompletionSource();
                var expectedException = new InvalidOperationException("synchronous-failure");
                var isThirdStarted = false;
                var callbacks = new Func<Awaitable>[]
                {
                    () => firstCompletionSource.Awaitable,
                    () => throw expectedException,
                    () =>
                    {
                        isThirdStarted = true;
                        return AwaitableUtility.Completed();
                    }
                };

                var executionTask = asyncCallbacksCase.RegisterAndExecute(callbacks).AsTask();

                await Task.Yield();
                Assert.That(isThirdStarted, Is.True);
                Assert.That(executionTask.IsCompleted, Is.False);

                firstCompletionSource.SetResult();

                Exception? caughtException = null;
                try
                {
                    await executionTask;
                }
                catch (Exception exception)
                {
                    caughtException = exception;
                }

                Assert.That(caughtException, Is.SameAs(expectedException));
            }

            private static AsyncCallbacksCase PageCase(string eventName,
                Func<AnonymousPageLifecycleEvent, List<Func<Awaitable>>> getCallbacks,
                Func<IPageLifecycleEvent, Awaitable> execute)
            {
                return new AsyncCallbacksCase($"Page.{eventName}", callbacks =>
                {
                    var lifecycleEvent = new AnonymousPageLifecycleEvent();
                    getCallbacks(lifecycleEvent).AddRange(callbacks);
                    return execute(lifecycleEvent);
                });
            }

            private static AsyncCallbacksCase ModalCase(string eventName,
                Func<AnonymousModalLifecycleEvent, List<Func<Awaitable>>> getCallbacks,
                Func<IModalLifecycleEvent, Awaitable> execute)
            {
                return new AsyncCallbacksCase($"Modal.{eventName}", callbacks =>
                {
                    var lifecycleEvent = new AnonymousModalLifecycleEvent();
                    getCallbacks(lifecycleEvent).AddRange(callbacks);
                    return execute(lifecycleEvent);
                });
            }

            private static AsyncCallbacksCase SheetCase(string eventName,
                Func<AnonymousSheetLifecycleEvent, List<Func<Awaitable>>> getCallbacks,
                Func<ISheetLifecycleEvent, Awaitable> execute)
            {
                return new AsyncCallbacksCase($"Sheet.{eventName}", callbacks =>
                {
                    var lifecycleEvent = new AnonymousSheetLifecycleEvent();
                    getCallbacks(lifecycleEvent).AddRange(callbacks);
                    return execute(lifecycleEvent);
                });
            }
        }

        public sealed class ExecuteDidCallbacks
        {
            [Test]
            public void Pageの途中のコールバックが例外を投げる_残りを実行せずに同じ例外を投げる()
            {
                var expectedException = new InvalidOperationException("callback-failure");
                var executionLog = new List<string>();
                var lifecycleEvent = new AnonymousPageLifecycleEvent(onDidPushEnter: () => executionLog.Add("first"));
                lifecycleEvent.OnDidPushEnter += () => throw expectedException;
                lifecycleEvent.OnDidPushEnter += () => executionLog.Add("third");

                Assert.That(
                    () => ((IPageLifecycleEvent)lifecycleEvent).DidPushEnter(),
                    Throws.Exception.SameAs(expectedException));
                Assert.That(executionLog, Is.EqualTo(new[] { "first" }));
            }

            [Test]
            public void Modalの途中のコールバックが例外を投げる_残りを実行せずに同じ例外を投げる()
            {
                var expectedException = new InvalidOperationException("callback-failure");
                var executionLog = new List<string>();
                var lifecycleEvent = new AnonymousModalLifecycleEvent(onDidPushEnter: () => executionLog.Add("first"));
                lifecycleEvent.OnDidPushEnter += () => throw expectedException;
                lifecycleEvent.OnDidPushEnter += () => executionLog.Add("third");

                Assert.That(
                    () => ((IModalLifecycleEvent)lifecycleEvent).DidPushEnter(),
                    Throws.Exception.SameAs(expectedException));
                Assert.That(executionLog, Is.EqualTo(new[] { "first" }));
            }

            [Test]
            public void Sheetの途中のコールバックが例外を投げる_残りを実行せずに同じ例外を投げる()
            {
                var expectedException = new InvalidOperationException("callback-failure");
                var executionLog = new List<string>();
                var lifecycleEvent = new AnonymousSheetLifecycleEvent(onDidEnter: () => executionLog.Add("first"));
                lifecycleEvent.OnDidEnter += () => throw expectedException;
                lifecycleEvent.OnDidEnter += () => executionLog.Add("third");

                Assert.That(
                    () => ((ISheetLifecycleEvent)lifecycleEvent).DidEnter(),
                    Throws.Exception.SameAs(expectedException));
                Assert.That(executionLog, Is.EqualTo(new[] { "first" }));
            }
        }

        public sealed class AsyncCallbacksCase
        {
            private readonly string _name;

            public AsyncCallbacksCase(string name, Func<IEnumerable<Func<Awaitable>>, Awaitable> registerAndExecute)
            {
                _name = name;
                RegisterAndExecute = registerAndExecute;
            }

            public Func<IEnumerable<Func<Awaitable>>, Awaitable> RegisterAndExecute { get; }

            public override string ToString()
            {
                return _name;
            }
        }
    }
}
