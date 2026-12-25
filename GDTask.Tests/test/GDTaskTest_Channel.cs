using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GDTaskTesting;

namespace GodotTask.Tests;

/// <summary>
/// The channel is the hand off point between a worker thread and the player loop: the writer side takes items
/// from anywhere, the reader side hands them back on the main loop.
/// </summary>
[TestSuite]
public class GDTaskTest_Channel
{
    [TestCase, RequireGodotRuntime]
    public static async Task Channel_ReadAllAsync_ReadsEveryItemInOrder()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        channel.Writer.TryWrite(1);
        channel.Writer.TryWrite(2);
        channel.Writer.TryWrite(3);
        channel.Writer.Complete();

        var items = new List<int>();
        await foreach (var item in channel.Reader.ReadAllAsync()) items.Add(item);

        Assertions.AssertThat(string.Join(", ", items)).IsEqual("1, 2, 3");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_WaitToReadAsync_WakesUpOnWrite()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        var wait = channel.Reader.WaitToReadAsync().AsTask();

        Assertions.AssertThat(wait.IsCompleted).IsFalse();

        channel.Writer.TryWrite(Constants.ReturnValue);

        Assertions.AssertThat(await wait).IsTrue();
        Assertions.AssertThat(channel.Reader.TryRead(out var item)).IsTrue();
        Assertions.AssertThat(item).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_TryRead_ReturnsFalseWhenEmpty()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        Assertions.AssertThat(channel.Reader.TryRead(out _)).IsFalse();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_WaitToReadAsync_ReturnsFalseAfterCompletionAndDrain()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        channel.Writer.TryWrite(Constants.ReturnValue);
        channel.Writer.Complete();

        Assertions.AssertThat(channel.Reader.TryRead(out var item)).IsTrue();
        Assertions.AssertThat(item).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(await channel.Reader.WaitToReadAsync()).IsFalse();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_TryWrite_ReturnsFalseAfterCompletion()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        Assertions.AssertThat(channel.Writer.TryWrite(1)).IsTrue();
        Assertions.AssertThat(channel.Writer.TryComplete()).IsTrue();
        Assertions.AssertThat(channel.Writer.TryWrite(2)).IsFalse();
        Assertions.AssertThat(channel.Writer.TryComplete()).IsFalse();
    }

    [TestCase, RequireGodotRuntime]
    public static void Channel_Complete_ThrowsWhenAlreadyCompleted()
    {
        var channel = Channel.CreateSingleConsumerUnbounded<int>();
        channel.Writer.Complete();

        Check.Throws<ChannelClosedException>(
            () => channel.Writer.Complete(),
            "completing a channel twice should report the channel as closed"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_ReadAsync_ThrowsWhenCompletedAndEmpty()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();
        channel.Writer.Complete();

        await Check.ThrowsAsync<ChannelClosedException>(
            async () => { await channel.Reader.ReadAsync(); },
            "reading from a completed channel that holds no item should report the channel as closed"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_CompleteWithError_IsObservedByPendingRead()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        var wait = channel.Reader.WaitToReadAsync().AsTask();
        var completion = channel.Reader.Completion.AsTask();

        Assertions.AssertThat(channel.Writer.TryComplete(new ExpectedException())).IsTrue();

        await Check.ThrowsAsync<ExpectedException>(async () => await wait, "the pending wait should observe the error the channel completed with");
        await Check.ThrowsAsync<ExpectedException>(async () => await completion, "the completion of the channel should observe the error it completed with");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_CanceledToken_CancelsTheWait()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await channel.Reader.WaitToReadAsync(cancellationTokenSource.Token),
            "an already cancelled token should cancel the wait instead of handing out an item"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_CanceledToken_CancelsTheReadAllAsyncEnumeration()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () =>
            {
                await foreach (var _ in channel.Reader.ReadAllAsync(cancellationTokenSource.Token)) { }
            },
            "an already cancelled token should cancel the enumeration before it waits for an item"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_CancelMidway_CancelsThePendingEnumeration()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        var enumerator = channel.Reader.ReadAllAsync(cancellationTokenSource.Token).GetAsyncEnumerator();
        var moveNext = enumerator.MoveNextAsync().AsTask();

        Assertions.AssertThat(moveNext.IsCompleted).IsFalse();

        cancellationTokenSource.Cancel();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await moveNext,
            "cancelling the token while the enumeration waits should cancel the wait"
        );
        await enumerator.DisposeAsync();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_IsConvertibleToItsReaderAndWriter()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();

        ChannelWriter<int> writer = channel;
        ChannelReader<int> reader = channel;

        Assertions.AssertThat(writer.TryWrite(Constants.ReturnValue)).IsTrue();
        Assertions.AssertThat(reader.TryRead(out var item)).IsTrue();
        Assertions.AssertThat(item).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_ItemsFromTheThreadPool_AreReadInOrder()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();
        var mainThreadId = Environment.CurrentManagedThreadId;

        GDTask.RunOnThreadPool(
                () =>
                {
                    for (var index = 0; index < 3; index++) channel.Writer.TryWrite(index);
                    channel.Writer.Complete();
                },
                configureAwait: true
            )
            .Forget();

        var items = new List<int>();
        var consumerThreadIds = new List<int>();

        await foreach (var item in channel.Reader.ReadAllAsync())
        {
            // The wait resumes on the thread that wrote the item, so the reader switches back before it touches
            // the scene tree.
            await GDTask.SwitchToMainThread();
            consumerThreadIds.Add(Environment.CurrentManagedThreadId);
            items.Add(item);
        }

        Assertions.AssertThat(string.Join(", ", items)).IsEqual("0, 1, 2");
        Assertions.AssertThat(consumerThreadIds).ContainsExactly(mainThreadId, mainThreadId, mainThreadId);
    }
}
