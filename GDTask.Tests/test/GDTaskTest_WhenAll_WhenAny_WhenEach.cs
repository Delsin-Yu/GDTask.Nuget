using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GDTaskTesting;
using Godot;
using GodotTask.Internal;

namespace GodotTask.Tests;

[TestSuite]
public class GDTaskTest_WhenAll_WhenAny_WhenEach
{
    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAll_Params()
    {
        await Constants.WaitForTaskReadyAsync();
        await GDTask.WhenAll(new[] { GDTask.CompletedTask, Constants.Delay() });
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAllT_Params()
    {
        await Constants.WaitForTaskReadyAsync();
        var results = await GDTask.WhenAll(new[] { Constants.DelayWithReturn(), GDTask.FromResult(Constants.ReturnValue) });
        Assertions.AssertThat(results.All(value => value == Constants.ReturnValue));
    }
    
    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAll_ParamsSpan()
    {
        await Constants.WaitForTaskReadyAsync();
        await GDTask.WhenAll((ReadOnlySpan<GDTask>) [GDTask.CompletedTask, Constants.Delay()]);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAllT_ParamsSpan()
    {
        await Constants.WaitForTaskReadyAsync();
        var results = await GDTask.WhenAll((ReadOnlySpan<GDTask<int>>) [Constants.DelayWithReturn(), GDTask.FromResult(Constants.ReturnValue)]);
        Assertions.AssertThat(results.All(value => value == Constants.ReturnValue));
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAll_Enumerable()
    {
        await Constants.WaitForTaskReadyAsync();
        await GDTask.WhenAll((IEnumerable<GDTask>)new[] { GDTask.CompletedTask, Constants.Delay() });
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAllT_Enumerable()
    {
        await Constants.WaitForTaskReadyAsync();
        var results = await GDTask.WhenAll((IEnumerable<GDTask<int>>)new[] { Constants.DelayWithReturn(), GDTask.FromResult(Constants.ReturnValue) });
        Assertions.AssertThat(results.All(value => value == Constants.ReturnValue));
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAllT_Tuple()
    {
        await Constants.WaitForTaskReadyAsync();
        var (resultA, resultB) = await GDTask.WhenAll(Constants.DelayWithReturn(), GDTask.FromResult(Constants.ReturnValue));
        Assertions.AssertThat(resultA).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(resultB).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAll_EmptyInputs_CompleteImmediately()
    {
        await Constants.WaitForTaskReadyAsync();

        await GDTask.WhenAll(Array.Empty<GDTask>());

        var genericResults = await GDTask.WhenAll(Array.Empty<GDTask<int>>());
        Assertions.AssertThat(genericResults).IsNotNull();
        Assertions.AssertThat(genericResults.Length).IsEqual(0);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAllT_AllSuccess_PreservesInputOrder()
    {
        await Constants.WaitForTaskReadyAsync();

        var results = await GDTask.WhenAll(new[]
        {
            GDTask.DelayFrame(3).ContinueWith(() => 3),
            GDTask.DelayFrame(1).ContinueWith(() => 1),
            GDTask.DelayFrame(2).ContinueWith(() => 2),
        });

        Assertions.AssertThat(results).ContainsExactly(new[] { 3, 1, 2 });
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAll_WaitsForRemainingTasksAfterFault()
    {
        await Constants.WaitForTaskReadyAsync();

        var faulted = new GDTaskCompletionSource();
        var delayed = new GDTaskCompletionSource();
        var combinedTask = GDTask.WhenAll(faulted.Task, delayed.Task);

        faulted.TrySetException(new ExpectedException());
        await GDTask.DelayFrame(1);

        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Pending);

        delayed.TrySetResult();

        try
        {
            await combinedTask;
            throw new TestFailedException("ExpectedException not thrown");
        }
        catch (ExpectedException)
        {
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAllT_WaitsForRemainingTasksAfterFault()
    {
        await Constants.WaitForTaskReadyAsync();

        var faulted = new GDTaskCompletionSource<int>();
        var delayed = new GDTaskCompletionSource<int>();
        var combinedTask = GDTask.WhenAll(faulted.Task, delayed.Task);

        faulted.TrySetException(new ExpectedException());
        await GDTask.DelayFrame(1);

        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Pending);

        delayed.TrySetResult(42);

        try
        {
            await combinedTask;
            throw new TestFailedException("ExpectedException not thrown");
        }
        catch (ExpectedException)
        {
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAll_SingleFault_PropagatesAfterAllComplete()
    {
        await Constants.WaitForTaskReadyAsync();

        var delayed = new GDTaskCompletionSource();
        var combinedTask = GDTask.WhenAll(GDTask.FromException(new ExpectedException()), delayed.Task);

        await GDTask.DelayFrame(1);
        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Pending);

        delayed.TrySetResult();

        try
        {
            await combinedTask;
            throw new TestFailedException("ExpectedException not thrown");
        }
        catch (ExpectedException)
        {
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAll_MultipleFaults_AggregatesExceptions()
    {
        await Constants.WaitForTaskReadyAsync();

        var delayed = new GDTaskCompletionSource();
        var exceptionA = new ExpectedException();
        var exceptionB = new InvalidOperationException("boom");
        var combinedTask = GDTask.WhenAll(GDTask.FromException(exceptionA), delayed.Task, GDTask.FromException(exceptionB));

        await GDTask.DelayFrame(1);
        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Pending);

        delayed.TrySetResult();

        try
        {
            await combinedTask;
            throw new TestFailedException("AggregateException not thrown");
        }
        catch (AggregateException ex)
        {
            Assertions.AssertThat(ex.InnerExceptions.Count).IsEqual(2);
            Assertions.AssertThat(ex.InnerExceptions[0]).IsSame(exceptionA);
            Assertions.AssertThat(ex.InnerExceptions[1]).IsSame(exceptionB);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAllT_MultipleFaults_AggregatesExceptions()
    {
        await Constants.WaitForTaskReadyAsync();

        var delayed = new GDTaskCompletionSource<int>();
        var exceptionA = new ExpectedException();
        var exceptionB = new InvalidOperationException("boom");
        var combinedTask = GDTask.WhenAll(
            GDTask.FromException<int>(exceptionA),
            delayed.Task,
            GDTask.FromException<int>(exceptionB));

        await GDTask.DelayFrame(1);
        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Pending);

        delayed.TrySetResult(7);

        try
        {
            await combinedTask;
            throw new TestFailedException("AggregateException not thrown");
        }
        catch (AggregateException ex)
        {
            Assertions.AssertThat(ex.InnerExceptions.Count).IsEqual(2);
            Assertions.AssertThat(ex.InnerExceptions[0]).IsSame(exceptionA);
            Assertions.AssertThat(ex.InnerExceptions[1]).IsSame(exceptionB);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAll_Cancellation_WaitsForAllAndCancels()
    {
        await Constants.WaitForTaskReadyAsync();

        using var cancellationTokenSource = new CancellationTokenSource();
        var delayed = new GDTaskCompletionSource();
        var combinedTask = GDTask.WhenAll(GDTask.FromCanceled(cancellationTokenSource.Token), delayed.Task);

        await GDTask.DelayFrame(1);
        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Pending);

        delayed.TrySetResult();

        try
        {
            await combinedTask;
            throw new TestFailedException("OperationCanceledException not thrown");
        }
        catch (OperationCanceledException ex)
        {
            Assertions.AssertThat(ex.CancellationToken).IsEqual(cancellationTokenSource.Token);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAll_FaultTakesPrecedenceOverCancellation()
    {
        await Constants.WaitForTaskReadyAsync();

        using var cancellationTokenSource = new CancellationTokenSource();
        var delayed = new GDTaskCompletionSource();
        var combinedTask = GDTask.WhenAll(
            GDTask.FromCanceled(cancellationTokenSource.Token),
            GDTask.FromException(new ExpectedException()),
            delayed.Task);

        await GDTask.DelayFrame(1);
        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Pending);

        delayed.TrySetResult();

        try
        {
            await combinedTask;
            throw new TestFailedException("ExpectedException not thrown");
        }
        catch (ExpectedException)
        {
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAllT_FaultTakesPrecedenceOverCancellation()
    {
        await Constants.WaitForTaskReadyAsync();

        using var cancellationTokenSource = new CancellationTokenSource();
        var delayed = new GDTaskCompletionSource<int>();
        var combinedTask = GDTask.WhenAll(
            GDTask.FromCanceled<int>(cancellationTokenSource.Token),
            GDTask.FromException<int>(new ExpectedException()),
            delayed.Task);

        await GDTask.DelayFrame(1);
        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Pending);

        delayed.TrySetResult(7);

        try
        {
            await combinedTask;
            throw new TestFailedException("ExpectedException not thrown");
        }
        catch (ExpectedException)
        {
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAllT_TupleFault_WaitsForAllAndPropagates()
    {
        await Constants.WaitForTaskReadyAsync();

        var faulted = new GDTaskCompletionSource<int>();
        var delayed = new GDTaskCompletionSource<int>();
        var combinedTask = GDTask.WhenAll(faulted.Task, delayed.Task);

        faulted.TrySetException(new ExpectedException());
        await GDTask.DelayFrame(1);

        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Pending);

        delayed.TrySetResult(7);

        try
        {
            await combinedTask;
            throw new TestFailedException("ExpectedException not thrown");
        }
        catch (ExpectedException)
        {
        }
    }
    
    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAny_Params()
    {
        await Constants.WaitForTaskReadyAsync();
        var winArgumentIndex = await GDTask.WhenAny(new[] { GDTask.Never(CancellationToken.None), Constants.Delay() });
        Assertions.AssertThat(winArgumentIndex).IsEqual(1);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAnyT_Params()
    {
        await Constants.WaitForTaskReadyAsync();
        var (winArgumentIndex, result) = await GDTask.WhenAny(new[] { Constants.DelayWithReturn(), GDTask.Never<int>(CancellationToken.None) });
        Assertions.AssertThat(winArgumentIndex).IsEqual(0);
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }
    
    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAny_ParamsSpan()
    {
        await Constants.WaitForTaskReadyAsync();
        var winArgumentIndex = await GDTask.WhenAny((ReadOnlySpan<GDTask>) [GDTask.Never(CancellationToken.None), Constants.Delay()]);
        Assertions.AssertThat(winArgumentIndex).IsEqual(1);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAnyT_ParamsSpan()
    {
        await Constants.WaitForTaskReadyAsync();
        var (winArgumentIndex, result) = await GDTask.WhenAny((ReadOnlySpan<GDTask<int>>) [Constants.DelayWithReturn(), GDTask.Never<int>(CancellationToken.None)]);
        Assertions.AssertThat(winArgumentIndex).IsEqual(0);
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAny_Enumerable()
    {
        await Constants.WaitForTaskReadyAsync();
        var winArgumentIndex = await GDTask.WhenAny((IEnumerable<GDTask>)new[] { GDTask.Never(CancellationToken.None), Constants.Delay() });
        Assertions.AssertThat(winArgumentIndex).IsEqual(1);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAnyT_Enumerable()
    {
        await Constants.WaitForTaskReadyAsync();
        var (winArgumentIndex, result) = await GDTask.WhenAny((IEnumerable<GDTask<int>>)new[] { Constants.DelayWithReturn(), GDTask.Never<int>(CancellationToken.None) });
        Assertions.AssertThat(winArgumentIndex).IsEqual(0);
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAnyT_Tuple()
    {
        await Constants.WaitForTaskReadyAsync();
        var (winArgumentIndex, result1, _) = await GDTask.WhenAny(Constants.DelayWithReturn(), GDTask.Never<int>(CancellationToken.None));
        Assertions.AssertThat(winArgumentIndex).IsEqual(0);
        Assertions.AssertThat(result1).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAny_EmptyInputs_ThrowArgumentException()
    {
        await Constants.WaitForTaskReadyAsync();

        try
        {
            _ = GDTask.WhenAny(Array.Empty<GDTask>());
            throw new TestFailedException("ArgumentException not thrown for non-generic empty input");
        }
        catch (ArgumentException)
        {
        }

        try
        {
            _ = GDTask.WhenAny(Array.Empty<GDTask<int>>());
            throw new TestFailedException("ArgumentException not thrown for generic empty input");
        }
        catch (ArgumentException)
        {
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAny_WinnerFault_CombinatorSucceedsAndWinnerRemainsFaulted()
    {
        await Constants.WaitForTaskReadyAsync();

        var exception = new ExpectedException();
        var winner = GDTask.FromException(exception).Preserve();
        var combinedTask = GDTask.WhenAny(winner, GDTask.Never(CancellationToken.None));

        await GDTask.DelayFrame(1);

        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Succeeded);
        Assertions.AssertThat(await combinedTask).IsEqual(0);
        Assertions.AssertThat(winner.Status).IsEqual(GDTaskStatus.Faulted);

        try
        {
            await winner;
            throw new TestFailedException("ExpectedException not thrown");
        }
        catch (ExpectedException ex)
        {
            Assertions.AssertThat(ex).IsSame(exception);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAnyT_WinnerCancel_CombinatorSucceedsAndWinnerRemainsCanceled()
    {
        await Constants.WaitForTaskReadyAsync();

        using var cancellationTokenSource = new CancellationTokenSource();
        var winner = GDTask.FromCanceled<int>(cancellationTokenSource.Token).Preserve();
        var combinedTask = GDTask.WhenAny(new[] { winner, GDTask.Never<int>(CancellationToken.None) });

        await GDTask.DelayFrame(1);

        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Succeeded);

        var (winArgumentIndex, result) = await combinedTask;
        Assertions.AssertThat(winArgumentIndex).IsEqual(0);
        Assertions.AssertThat(result).IsEqual(default(int));
        Assertions.AssertThat(winner.Status).IsEqual(GDTaskStatus.Canceled);

        try
        {
            await winner;
            throw new TestFailedException("OperationCanceledException not thrown");
        }
        catch (OperationCanceledException ex)
        {
            Assertions.AssertThat(ex.CancellationToken).IsEqual(cancellationTokenSource.Token);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAny_WinnerCancel_CombinatorSucceedsAndWinnerRemainsCanceled()
    {
        await Constants.WaitForTaskReadyAsync();

        using var cancellationTokenSource = new CancellationTokenSource();
        var winner = GDTask.FromCanceled(cancellationTokenSource.Token).Preserve();
        var combinedTask = GDTask.WhenAny(winner, GDTask.Never(CancellationToken.None));

        await GDTask.DelayFrame(1);

        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Succeeded);
        Assertions.AssertThat(await combinedTask).IsEqual(0);
        Assertions.AssertThat(winner.Status).IsEqual(GDTaskStatus.Canceled);

        try
        {
            await winner;
            throw new TestFailedException("OperationCanceledException not thrown");
        }
        catch (OperationCanceledException ex)
        {
            Assertions.AssertThat(ex.CancellationToken).IsEqual(cancellationTokenSource.Token);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAnyT_WinnerFault_CombinatorSucceedsAndWinnerRemainsFaulted()
    {
        await Constants.WaitForTaskReadyAsync();

        var exception = new ExpectedException();
        var winner = GDTask.FromException<int>(exception).Preserve();
        var combinedTask = GDTask.WhenAny(new[] { winner, GDTask.Never<int>(CancellationToken.None) });

        await GDTask.DelayFrame(1);

        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Succeeded);

        var (winArgumentIndex, result) = await combinedTask;
        Assertions.AssertThat(winArgumentIndex).IsEqual(0);
        Assertions.AssertThat(result).IsEqual(default(int));
        Assertions.AssertThat(winner.Status).IsEqual(GDTaskStatus.Faulted);

        try
        {
            await winner;
            throw new TestFailedException("ExpectedException not thrown");
        }
        catch (ExpectedException ex)
        {
            Assertions.AssertThat(ex).IsSame(exception);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAny_NonWinningTask_ContinuesRunning()
    {
        await Constants.WaitForTaskReadyAsync();

        var winner = new GDTaskCompletionSource();
        var nonWinner = new GDTaskCompletionSource();
        var combinedTask = GDTask.WhenAny(winner.Task, nonWinner.Task);

        winner.TrySetResult();

        Assertions.AssertThat(await combinedTask).IsEqual(0);
        Assertions.AssertThat(nonWinner.Task.Status).IsEqual(GDTaskStatus.Pending);

        nonWinner.TrySetResult();
        await nonWinner.Task;

        Assertions.AssertThat(nonWinner.Task.Status).IsEqual(GDTaskStatus.Succeeded);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenAnyT_TupleWinnerFault_CombinatorSucceedsAndWinnerRemainsFaulted()
    {
        await Constants.WaitForTaskReadyAsync();

        var exception = new ExpectedException();
        var winner = GDTask.FromException<int>(exception).Preserve();
        var combinedTask = GDTask.WhenAny(winner, GDTask.Never<int>(CancellationToken.None));

        await GDTask.DelayFrame(1);

        Assertions.AssertThat(combinedTask.Status).IsEqual(GDTaskStatus.Succeeded);

        var (winArgumentIndex, result1, result2) = await combinedTask;
        Assertions.AssertThat(winArgumentIndex).IsEqual(0);
        Assertions.AssertThat(result1).IsEqual(default(int));
        Assertions.AssertThat(result2).IsEqual(default(int));
        Assertions.AssertThat(winner.Status).IsEqual(GDTaskStatus.Faulted);

        try
        {
            await winner;
            throw new TestFailedException("ExpectedException not thrown");
        }
        catch (ExpectedException ex)
        {
            Assertions.AssertThat(ex).IsSame(exception);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEach_Enumerable()
    {
        await Constants.WaitForTaskReadyAsync();
        int counter = 0;
        ulong frameCount = Engine.GetProcessFrames();
        await foreach (WhenEachResult<AsyncUnit> result in GDTask.WhenEach((IEnumerable<GDTask>)new[] {
            GDTask.DelayFrame(5),
            GDTask.DelayFrame(15),
            GDTask.DelayFrame(10),
        }))
        {
            Assertions.AssertThat(result.IsCompletedSuccessfully).IsTrue();
            Assertions.AssertThat(result.GetResult()).IsEqual(AsyncUnit.Default);
            counter++;
        }
        Assertions.AssertThat(counter).IsEqual(3);
        Assertions.AssertThat(frameCount).IsEqual(Engine.GetProcessFrames() - 15);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEachT_Enumerable()
    {
        await Constants.WaitForTaskReadyAsync();
        int counter = 0;
        ulong frameCount = Engine.GetProcessFrames();
        List<int> results = [];
        await foreach (WhenEachResult<int> result in GDTask.WhenEach((IEnumerable<GDTask<int>>)new[] {
            GDTask.DelayFrame(5).ContinueWith(() => 1),
            GDTask.DelayFrame(15).ContinueWith(() => 3),
            GDTask.DelayFrame(10).ContinueWith(() => 2),
        }))
        {
            Assertions.AssertThat(result.IsCompletedSuccessfully).IsTrue();
            counter++;
            results.Add(result.GetResult());
        }
        Assertions.AssertThat(counter).IsEqual(3);
        Assertions.AssertThat(frameCount).IsEqual(Engine.GetProcessFrames() - 15);
        Assertions.AssertThat(string.Join(", ", results)).IsEqual("1, 2, 3");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Channel_ReadAllAsync_Current_IsStableAcrossRepeatedAccess()
    {
        await Constants.WaitForTaskReadyAsync();
        var channel = Channel.CreateSingleConsumerUnbounded<int>();
        channel.Writer.TryWrite(1);
        channel.Writer.TryWrite(2);
        channel.Writer.TryComplete();

        var enumerator = channel.Reader.ReadAllAsync().GetAsyncEnumerator();

        try
        {
            Assertions.AssertThat(await enumerator.MoveNextAsync()).IsTrue();
            Assertions.AssertThat(enumerator.Current).IsEqual(1);
            Assertions.AssertThat(enumerator.Current).IsEqual(1);

            Assertions.AssertThat(await enumerator.MoveNextAsync()).IsTrue();
            Assertions.AssertThat(enumerator.Current).IsEqual(2);
            Assertions.AssertThat(enumerator.Current).IsEqual(2);

            Assertions.AssertThat(await enumerator.MoveNextAsync()).IsFalse();
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEachT_RepeatedCurrentAccess_DoesNotLoseItems()
    {
        await Constants.WaitForTaskReadyAsync();
        var enumerator = GDTask.WhenEach((IEnumerable<GDTask<int>>)new[]
        {
            GDTask.FromResult(1),
            GDTask.FromResult(2),
            GDTask.FromResult(3),
        }).GetAsyncEnumerator();

        var results = new List<int>();

        try
        {
            while (await enumerator.MoveNextAsync())
            {
                var firstRead = enumerator.Current;
                var secondRead = enumerator.Current;

                Assertions.AssertThat(secondRead.GetResult())
                    .IsEqual(firstRead.GetResult());

                results.Add(secondRead.GetResult());
            }
        }
        finally
        {
            await enumerator.DisposeAsync();
        }

        Assertions.AssertThat(results.Count).IsEqual(3);
        Assertions.AssertThat(results.OrderBy(value => value).ToArray())
            .ContainsExactly(new[] { 1, 2, 3 });
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEach_RepeatedCurrentAccess_DoesNotLoseItems()
    {
        await Constants.WaitForTaskReadyAsync();
        var enumerator = GDTask.WhenEach((IEnumerable<GDTask>)new[]
        {
            GDTask.CompletedTask,
            GDTask.CompletedTask,
            GDTask.CompletedTask,
        }).GetAsyncEnumerator();

        var count = 0;

        try
        {
            while (await enumerator.MoveNextAsync())
            {
                var firstRead = enumerator.Current;
                var secondRead = enumerator.Current;

                Assertions.AssertThat(firstRead.IsCompletedSuccessfully).IsTrue();
                Assertions.AssertThat(secondRead.IsCompletedSuccessfully).IsTrue();
                Assertions.AssertThat(secondRead.GetResult()).IsEqual(firstRead.GetResult());
                count++;
            }
        }
        finally
        {
            await enumerator.DisposeAsync();
        }

        Assertions.AssertThat(count).IsEqual(3);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEach_EmptyEnumerable_CompletesImmediately()
    {
        await Constants.WaitForTaskReadyAsync();
        var enumerator = GDTask.WhenEach((IEnumerable<GDTask>)Array.Empty<GDTask>()).GetAsyncEnumerator();

        try
        {
            var (isTimeout, hasItem) = await enumerator.MoveNextAsync().TimeoutWithoutException(Constants.DelayTimeSpan);
            Assertions.AssertThat(isTimeout).IsFalse();
            Assertions.AssertThat(hasItem).IsFalse();
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEachT_EmptyEnumerable_CompletesImmediately()
    {
        await Constants.WaitForTaskReadyAsync();
        var enumerator = GDTask.WhenEach((IEnumerable<GDTask<int>>)Array.Empty<GDTask<int>>()).GetAsyncEnumerator();

        try
        {
            var (isTimeout, hasItem) = await enumerator.MoveNextAsync().TimeoutWithoutException(Constants.DelayTimeSpan);
            Assertions.AssertThat(isTimeout).IsFalse();
            Assertions.AssertThat(hasItem).IsFalse();
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEach_DisposeBeforeMoveNext_DoesNotThrow()
    {
        await Constants.WaitForTaskReadyAsync();
        var enumerator = GDTask.WhenEach((IEnumerable<GDTask>)Array.Empty<GDTask>()).GetAsyncEnumerator();
        await enumerator.DisposeAsync();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEachT_DisposeBeforeMoveNext_DoesNotThrow()
    {
        await Constants.WaitForTaskReadyAsync();
        var enumerator = GDTask.WhenEach((IEnumerable<GDTask<int>>)Array.Empty<GDTask<int>>()).GetAsyncEnumerator();
        await enumerator.DisposeAsync();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEachT_FaultedTask_DoesNotInterruptAndExposesTheException()
    {
        await Constants.WaitForTaskReadyAsync();
        var exception = new ExpectedException();
        var results = new List<WhenEachResult<int>>();

        await foreach (var result in GDTask.WhenEach(
            GDTask.FromException<int>(exception),
            GDTask.DelayFrame(5).ContinueWith(() => 7),
            GDTask.FromResult(3)))
        {
            results.Add(result);
        }

        Assertions.AssertThat(results.Count).IsEqual(3);

        var faulted = results.Single(result => result.IsFaulted);
        Assertions.AssertThat(faulted.IsCompletedSuccessfully).IsFalse();
        Assertions.AssertThat(faulted.Exception).IsSame(exception);
        Assertions.AssertThat(faulted.Result).IsEqual(default(int));
        Check.Throws<ExpectedException>(() => faulted.TryThrow(), "TryThrow should rethrow the captured exception");
        Check.Throws<ExpectedException>(() => faulted.GetResult(), "GetResult should rethrow the captured exception");

        var successes = results.Where(result => result.IsCompletedSuccessfully).Select(result => result.GetResult()).ToArray();
        Assertions.AssertThat(successes).ContainsExactly(new[] { 7, 3 });
        Assertions.AssertThat(results[results.Count - 1].GetResult()).IsEqual(7);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEachT_CanceledTask_IsExposedAsOperationCanceledException()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();
        var results = new List<WhenEachResult<int>>();

        await foreach (var result in GDTask.WhenEach(
            GDTask.FromCanceled<int>(cancellationTokenSource.Token),
            GDTask.FromResult(5)))
        {
            results.Add(result);
        }

        Assertions.AssertThat(results.Count).IsEqual(2);

        var canceled = results.Single(result => result.IsFaulted);
        Assertions.AssertThat(canceled.IsCompletedSuccessfully).IsFalse();
        var exception = canceled.Exception as OperationCanceledException;
        Check.NotNull(exception, "a canceled task should surface an OperationCanceledException");
        Assertions.AssertThat(exception!.CancellationToken).IsEqual(cancellationTokenSource.Token);
        Check.Throws<OperationCanceledException>(() => canceled.TryThrow(), "TryThrow should rethrow the cancellation");
        Check.Throws<OperationCanceledException>(() => canceled.GetResult(), "GetResult should rethrow the cancellation");

        var success = results.Single(result => result.IsCompletedSuccessfully);
        Assertions.AssertThat(success.GetResult()).IsEqual(5);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEachT_CanceledWhilePending_IsExposedAsOperationCanceledException()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        var results = new List<WhenEachResult<int>>();

        await foreach (var result in GDTask.WhenEach(
            GDTask.DelayFrame(10, cancellationToken: cancellationTokenSource.Token).ContinueWith(() => 1),
            GDTask.DelayFrame(2).ContinueWith(cancellationTokenSource.Cancel).ContinueWith(() => 0)))
        {
            results.Add(result);
        }

        Assertions.AssertThat(results.Count).IsEqual(2);
        var canceled = results.Single(result => result.IsFaulted);
        Check.NotNull(canceled.Exception as OperationCanceledException, "a task canceled while pending should surface an OperationCanceledException");
        Assertions.AssertThat(results.Single(result => result.IsCompletedSuccessfully).GetResult()).IsEqual(0);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEach_NonGeneric_FaultedTask_DoesNotInterruptAndExposesTheException()
    {
        await Constants.WaitForTaskReadyAsync();
        var exception = new ExpectedException();
        var results = new List<WhenEachResult<AsyncUnit>>();

        await foreach (var result in GDTask.WhenEach(
            GDTask.FromException(exception),
            GDTask.DelayFrame(5),
            GDTask.CompletedTask))
        {
            results.Add(result);
        }

        Assertions.AssertThat(results.Count).IsEqual(3);

        var faulted = results.Single(result => result.IsFaulted);
        Assertions.AssertThat(faulted.Exception).IsSame(exception);
        Check.Throws<ExpectedException>(() => faulted.TryThrow(), "TryThrow should rethrow the captured exception");
        Check.Throws<ExpectedException>(() => faulted.GetResult(), "GetResult should rethrow the captured exception");

        var successes = results.Where(result => result.IsCompletedSuccessfully).ToArray();
        Assertions.AssertThat(successes.Length).IsEqual(2);
        Assertions.AssertThat(successes[0].GetResult()).IsEqual(AsyncUnit.Default);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_WhenEach_NonGeneric_Enumerable_ExposesResults()
    {
        await Constants.WaitForTaskReadyAsync();
        var results = new List<WhenEachResult<AsyncUnit>>();

        await foreach (var result in GDTask.WhenEach((IEnumerable<GDTask>)new[] {
            GDTask.DelayFrame(5),
            GDTask.FromException(new ExpectedException()),
        }))
        {
            results.Add(result);
        }

        Assertions.AssertThat(results.Count).IsEqual(2);
        Assertions.AssertThat(results.Count(result => result.IsFaulted)).IsEqual(1);
        Assertions.AssertThat(results.Single(result => result.IsCompletedSuccessfully).GetResult()).IsEqual(AsyncUnit.Default);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WhenEachResult_FromResult_ExposesTheResultAndDoesNotThrow()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = new WhenEachResult<int>(42);

        Assertions.AssertThat(result.Result).IsEqual(42);
        Assertions.AssertThat(result.Exception).IsNull();
        Assertions.AssertThat(result.IsCompletedSuccessfully).IsTrue();
        Assertions.AssertThat(result.IsFaulted).IsFalse();
        result.TryThrow();
        Assertions.AssertThat(result.GetResult()).IsEqual(42);
        Assertions.AssertThat(result.ToString()).IsEqual("42");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WhenEachResult_FromException_ExposesTheExceptionAndThrowsIt()
    {
        await Constants.WaitForTaskReadyAsync();
        var exception = new ExpectedException();
        var result = new WhenEachResult<int>(exception);

        Assertions.AssertThat(result.Result).IsEqual(default(int));
        Assertions.AssertThat(result.Exception).IsSame(exception);
        Assertions.AssertThat(result.IsCompletedSuccessfully).IsFalse();
        Assertions.AssertThat(result.IsFaulted).IsTrue();
        Check.Throws<ExpectedException>(() => result.TryThrow(), "TryThrow should rethrow the captured exception");
        Check.Throws<ExpectedException>(() => result.GetResult(), "GetResult should rethrow the captured exception");
        Assertions.AssertThat(result.ToString()).IsEqual($"Exception{{{exception.Message}}}");
        Check.Throws<ArgumentNullException>(() => new WhenEachResult<int>((Exception)null!), "the exception constructor should reject null");
    }
}