using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GDTaskTesting;

namespace GodotTask.Tests;

/// <summary>
/// The reactive properties are the multicast value source of the library: a value that publishes every change to
/// <c>await foreach</c> consumers and to <see cref="IReadOnlyAsyncReactiveProperty{T}.WaitAsync" /> callers. They are
/// the GDTask port of UniTask's <c>AsyncReactiveProperty</c>, <c>ReadOnlyAsyncReactiveProperty</c> and
/// <c>TriggerEvent</c>.
/// </summary>
[TestSuite]
public class GDTaskTest_AsyncReactiveProperty
{
    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_Constructor_HoldsTheInitialValue()
    {
        await Constants.WaitForTaskReadyAsync();
        using var property = new AsyncReactiveProperty<int>(Constants.ReturnValue);

        Assertions.AssertThat(property.Value).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_ImplicitConversion_ReadsTheCurrentValue()
    {
        await Constants.WaitForTaskReadyAsync();
        using var property = new AsyncReactiveProperty<int>(Constants.ReturnValue);

        int value = property;

        Assertions.AssertThat(value).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(property.Value).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(property.ToString()).IsEqual(Constants.ReturnValue.ToString());
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_Value_SetBeforeEnumerating_IsTheFirstValueReceived()
    {
        await Constants.WaitForTaskReadyAsync();
        using var property = new AsyncReactiveProperty<int>(0);
        var items = new List<int>();

        property.Value = Constants.ReturnValue;

        var iteration = CollectAsync(property, items);

        Assertions.AssertThat(string.Join(", ", items)).IsEqual("5");

        property.Dispose();

        await iteration;

        Assertions.AssertThat(string.Join(", ", items)).IsEqual("5");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_WaitAsync_CompletesWithTheNextChange()
    {
        await Constants.WaitForTaskReadyAsync();
        using var property = new AsyncReactiveProperty<int>(0);

        var wait = property.WaitAsync();

        Assertions.AssertThat(wait.GetAwaiter().IsCompleted).IsFalse();

        property.Value = Constants.ReturnValue;

        Assertions.AssertThat(await wait).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_WaitAsync_CanceledToken_CancelsTheWait()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        using var property = new AsyncReactiveProperty<int>(0);

        var wait = property.WaitAsync(cancellationTokenSource.Token);
        cancellationTokenSource.Cancel();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await wait,
            "cancelling the token should cancel the wait"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_WaitAsync_Dispose_CancelsTheWait()
    {
        await Constants.WaitForTaskReadyAsync();
        var property = new AsyncReactiveProperty<int>(0);

        var wait = property.WaitAsync();
        property.Dispose();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await wait,
            "disposing the property should cancel a wait that can never be satisfied"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_AwaitForeach_ReceivesTheCurrentValueThenEveryChange()
    {
        await Constants.WaitForTaskReadyAsync();
        using var property = new AsyncReactiveProperty<int>(0);
        var items = new List<int>();

        // Enumerated through the concrete type: `await foreach` binds to the class, not to the interface.
        var iteration = IterateAsync();

        // The current value is handed out by the first MoveNextAsync without waiting for a change.
        Assertions.AssertThat(string.Join(", ", items)).IsEqual("0");

        property.Value = 1;
        property.Value = 2;
        property.Dispose();

        await iteration;

        Assertions.AssertThat(string.Join(", ", items)).IsEqual("0, 1, 2");

        async GDTask IterateAsync()
        {
            await foreach (var item in property) items.Add(item);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_WithoutCurrent_SkipsTheCurrentValue()
    {
        await Constants.WaitForTaskReadyAsync();
        using var property = new AsyncReactiveProperty<int>(0);
        var items = new List<int>();

        var iteration = CollectAsync(property.WithoutCurrent(), items);

        // Nothing is handed out until the value actually changes.
        Assertions.AssertThat(items).IsEmpty();

        property.Value = Constants.ReturnValue;
        property.Value = Constants.ReturnValue + 1;
        property.Dispose();

        await iteration;

        Assertions.AssertThat(string.Join(", ", items)).IsEqual("5, 6");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_AwaitForeach_MultipleSubscribers_AllReceiveTheChanges()
    {
        await Constants.WaitForTaskReadyAsync();
        using var property = new AsyncReactiveProperty<int>(0);
        var first = new List<int>();
        var second = new List<int>();

        var firstIteration = CollectAsync(property, first);
        var secondIteration = CollectAsync(property, second);

        property.Value = 1;
        property.Value = 2;
        property.Dispose();

        await GDTask.WhenAll(firstIteration, secondIteration);

        Assertions.AssertThat(string.Join(", ", first)).IsEqual("0, 1, 2");
        Assertions.AssertThat(string.Join(", ", second)).IsEqual("0, 1, 2");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_WaitAsync_MultipleWaiters_AllReceiveTheNextChange()
    {
        await Constants.WaitForTaskReadyAsync();
        using var property = new AsyncReactiveProperty<int>(0);

        var first = property.WaitAsync();
        var second = property.WaitAsync();

        property.Value = Constants.ReturnValue;

        Assertions.AssertThat(await first).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(await second).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_Dispose_EndsThePendingEnumeration()
    {
        await Constants.WaitForTaskReadyAsync();
        var property = new AsyncReactiveProperty<int>(Constants.ReturnValue);
        IGDTaskAsyncEnumerable<int> source = property;
        var enumerator = source.GetAsyncEnumerator();

        Assertions.AssertThat(await enumerator.MoveNextAsync()).IsTrue();
        Assertions.AssertThat(enumerator.Current).IsEqual(Constants.ReturnValue);

        var pending = enumerator.MoveNextAsync();

        Assertions.AssertThat(pending.GetAwaiter().IsCompleted).IsFalse();

        property.Dispose();

        Assertions.AssertThat(await pending).IsFalse();

        await enumerator.DisposeAsync();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task AsyncReactiveProperty_EnumeratorDispose_CancelsThePendingWait()
    {
        await Constants.WaitForTaskReadyAsync();
        using var property = new AsyncReactiveProperty<int>(Constants.ReturnValue);
        IGDTaskAsyncEnumerable<int> source = property;
        var enumerator = source.GetAsyncEnumerator();

        Assertions.AssertThat(await enumerator.MoveNextAsync()).IsTrue();

        var pending = enumerator.MoveNextAsync();
        await enumerator.DisposeAsync();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await pending,
            "disposing the enumerator should cancel the wait it was in"
        );

        // The disposed enumerator is unsubscribed: a later change no longer reaches it.
        property.Value = Constants.ReturnValue + 1;

        Assertions.AssertThat(enumerator.Current).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task ReadOnlyAsyncReactiveProperty_PublishesEveryItemOfTheSource()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();
        var property = channel.Reader
            .ReadAllAsync()
            .ToReadOnlyAsyncReactiveProperty(Constants.ReturnValue, CancellationToken.None);
        var items = new List<int>();

        var iteration = CollectAsync(property, items);

        Assertions.AssertThat(property.Value).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(string.Join(", ", items)).IsEqual("5");

        channel.Writer.TryWrite(1);
        channel.Writer.TryWrite(2);
        channel.Writer.Complete();
        property.Dispose();

        await iteration;

        Assertions.AssertThat(string.Join(", ", items)).IsEqual("5, 1, 2");
        Assertions.AssertThat(property.Value).IsEqual(2);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task ReadOnlyAsyncReactiveProperty_WaitAsync_CompletesWithTheNextItem()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();
        var property = channel.Reader
            .ReadAllAsync()
            .ToReadOnlyAsyncReactiveProperty(0, CancellationToken.None);

        var wait = property.WaitAsync();

        Assertions.AssertThat(wait.GetAwaiter().IsCompleted).IsFalse();

        channel.Writer.TryWrite(Constants.ReturnValue);
        channel.Writer.Complete();
        property.Dispose();

        Assertions.AssertThat(await wait).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task ReadOnlyAsyncReactiveProperty_ImplicitConversion_ReadsTheCurrentValue()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();
        var property = channel.Reader
            .ReadAllAsync()
            .ToReadOnlyAsyncReactiveProperty(Constants.ReturnValue, CancellationToken.None);

        int value = property;

        channel.Writer.Complete();
        property.Dispose();

        Assertions.AssertThat(value).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(property.ToString()).IsEqual(Constants.ReturnValue.ToString());
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TriggerEvent_SetResult_NotifiesEveryHandler()
    {
        await Constants.WaitForTaskReadyAsync();
        var triggerEvent = new TriggerEvent<int>();
        var first = new RecordingHandler();
        var second = new RecordingHandler();

        triggerEvent.Add(first);
        triggerEvent.Add(second);
        triggerEvent.SetResult(Constants.ReturnValue);
        triggerEvent.SetResult(Constants.ReturnValue + 1);

        Assertions.AssertThat(string.Join(", ", first.Values)).IsEqual("5, 6");
        Assertions.AssertThat(string.Join(", ", second.Values)).IsEqual("5, 6");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TriggerEvent_Remove_StopsNotifyingTheRemovedHandler()
    {
        await Constants.WaitForTaskReadyAsync();
        var triggerEvent = new TriggerEvent<int>();
        var removed = new RecordingHandler();
        var kept = new RecordingHandler();

        triggerEvent.Add(removed);
        triggerEvent.Add(kept);
        triggerEvent.Remove(removed);
        triggerEvent.SetResult(Constants.ReturnValue);

        Assertions.AssertThat(removed.Values).IsEmpty();
        Assertions.AssertThat(string.Join(", ", kept.Values)).IsEqual("5");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TriggerEvent_Add_RejectsNullHandler()
    {
        await Constants.WaitForTaskReadyAsync();
        var triggerEvent = new TriggerEvent<int>();

        Check.Throws<ArgumentNullException>(
            () => triggerEvent.Add(null!),
            "adding a null handler should throw"
        );

        Check.Throws<ArgumentNullException>(
            () => triggerEvent.Remove(null!),
            "removing a null handler should throw"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TriggerEvent_AddWhileNotifying_SubscribesTheHandlerOnTheNextRound()
    {
        await Constants.WaitForTaskReadyAsync();
        var triggerEvent = new TriggerEvent<int>();
        var late = new RecordingHandler();
        // The lambda captures the local, so the deferred subscription is applied to the list the test publishes on.
        var subscribing = new SubscribingHandler(() => triggerEvent.Add(late));

        triggerEvent.Add(subscribing);
        triggerEvent.SetResult(Constants.ReturnValue);

        Assertions.AssertThat(string.Join(", ", subscribing.Values)).IsEqual("5");
        Assertions.AssertThat(late.Values).IsEmpty();

        triggerEvent.SetResult(Constants.ReturnValue + 1);

        Assertions.AssertThat(string.Join(", ", late.Values)).IsEqual("6");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TriggerEvent_ThrowingHandler_IsRemovedAndTheRestKeepBeingNotified()
    {
        await Constants.WaitForTaskReadyAsync();
        var triggerEvent = new TriggerEvent<int>();
        var throwing = new ThrowingHandler();
        var surviving = new RecordingHandler();

        triggerEvent.Add(throwing);
        triggerEvent.Add(surviving);

        var published = new List<Exception>();
        Action<Exception> observer = published.Add;
        GDTaskExceptionHandler.UnobservedTaskException += observer;
        try
        {
            triggerEvent.SetResult(Constants.ReturnValue);
            triggerEvent.SetResult(Constants.ReturnValue + 1);
        }
        finally
        {
            GDTaskExceptionHandler.UnobservedTaskException -= observer;
        }

        Assertions.AssertThat(throwing.OnNextCount).IsEqual(1);
        Assertions.AssertThat(string.Join(", ", surviving.Values)).IsEqual("5, 6");
        Assertions.AssertThat(published.Count).IsEqual(1);
        Assertions.AssertThat(published[0] is InvalidOperationException).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TriggerEvent_SetError_NotifiesEveryHandlerAndClearsThem()
    {
        await Constants.WaitForTaskReadyAsync();
        var triggerEvent = new TriggerEvent<int>();
        var first = new RecordingHandler();
        var second = new RecordingHandler();
        var error = new InvalidOperationException("source failed");

        triggerEvent.Add(first);
        triggerEvent.Add(second);
        triggerEvent.SetError(error);
        triggerEvent.SetResult(Constants.ReturnValue);

        Assertions.AssertThat(first.Error).IsSame(error);
        Assertions.AssertThat(second.Error).IsSame(error);
        Assertions.AssertThat(first.Values).IsEmpty();
        Assertions.AssertThat(second.Values).IsEmpty();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TriggerEvent_SetCompleted_NotifiesEveryHandlerAndClearsThem()
    {
        await Constants.WaitForTaskReadyAsync();
        var triggerEvent = new TriggerEvent<int>();
        var first = new RecordingHandler();
        var second = new RecordingHandler();

        triggerEvent.Add(first);
        triggerEvent.Add(second);
        triggerEvent.SetCompleted();
        triggerEvent.SetResult(Constants.ReturnValue);

        Assertions.AssertThat(first.CompletedCount).IsEqual(1);
        Assertions.AssertThat(second.CompletedCount).IsEqual(1);
        Assertions.AssertThat(first.Values).IsEmpty();
        Assertions.AssertThat(second.Values).IsEmpty();
    }

    private static async GDTask CollectAsync(IGDTaskAsyncEnumerable<int> source, List<int> items)
    {
        await foreach (var item in source) items.Add(item);
    }

    private sealed class RecordingHandler : ITriggerHandler<int>
    {
        public List<int> Values { get; } = [];
        public Exception? Error { get; private set; }
        public int CompletedCount { get; private set; }
        public int CanceledCount { get; private set; }

        public ITriggerHandler<int>? Prev { get; set; }
        public ITriggerHandler<int>? Next { get; set; }

        public void OnNext(int value) => Values.Add(value);

        public void OnError(Exception ex) => Error = ex;

        public void OnCompleted() => CompletedCount++;

        public void OnCanceled(CancellationToken cancellationToken) => CanceledCount++;
    }

    private sealed class ThrowingHandler : ITriggerHandler<int>
    {
        public int OnNextCount { get; private set; }

        public ITriggerHandler<int>? Prev { get; set; }
        public ITriggerHandler<int>? Next { get; set; }

        public void OnNext(int value)
        {
            OnNextCount++;
            throw new InvalidOperationException("handler failed");
        }

        public void OnError(Exception ex) { }

        public void OnCompleted() { }

        public void OnCanceled(CancellationToken cancellationToken) { }
    }

    /// <summary>
    /// Subscribes another handler while it is being notified, which is what <c>await foreach</c> does when its body
    /// starts a new enumeration.
    /// </summary>
    private sealed class SubscribingHandler(Action subscribe) : ITriggerHandler<int>
    {
        private readonly Action _subscribe = subscribe;
        private bool _subscribed;

        public List<int> Values { get; } = [];

        public ITriggerHandler<int>? Prev { get; set; }
        public ITriggerHandler<int>? Next { get; set; }

        public void OnNext(int value)
        {
            Values.Add(value);

            if (_subscribed) return;

            _subscribed = true;
            _subscribe();
        }

        public void OnError(Exception ex) { }

        public void OnCompleted() { }

        public void OnCanceled(CancellationToken cancellationToken) { }
    }
}
