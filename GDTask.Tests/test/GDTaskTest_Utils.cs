using System;
using System.Threading;
using System.Threading.Tasks;
using GDTaskTesting;

namespace GodotTask.Tests;

[TestSuite]
public class GDTaskTest_Utils
{
    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_AttachExternalCancellation()
    {
        using var neverCts = new CancellationTokenSource();
        using var otherCts = new CancellationTokenSource();

        await Constants.WaitForTaskReadyAsync();
        try
        {
            await Constants.Delay().AttachExternalCancellation(neverCts.Token);
            _ = Constants.DelayHalf().ContinueWith(otherCts.Cancel);
            await Constants.Delay().AttachExternalCancellation(otherCts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        throw new TestFailedException("Operation not cancelled");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_AttachExternalCancellation()
    {
        using var neverCts = new CancellationTokenSource();
        using var otherCts = new CancellationTokenSource();

        await Constants.WaitForTaskReadyAsync();
        try
        {
            await Constants.DelayWithReturn().AttachExternalCancellation(neverCts.Token);
            _ = Constants.DelayHalfWithReturn().ContinueWith(otherCts.Cancel);
            await Constants.DelayWithReturn().AttachExternalCancellation(otherCts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        throw new TestFailedException("Operation not cancelled");
    } 
    
    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_AttachExternalCancellation_None()
    {
        await Constants.WaitForTaskReadyAsync();
        try
        {
            await Constants.Delay().AttachExternalCancellation(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            throw new TestFailedException("Operation cancelled with None token");
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_AttachExternalCancellation_None()
    {
        await Constants.WaitForTaskReadyAsync();
        try
        {
            await Constants.DelayWithReturn().AttachExternalCancellation(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            throw new TestFailedException("Operation cancelled with None token");
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_AttachExternalCancellation_AlreadyCanceled_ObservesTheAbandonedTask()
    {
        var original = new ExpectedException();
        var source = new GDTaskCompletionSource();
        source.TrySetException(original);

        Exception observed = null!;
        void Observe(Exception exception) => observed = exception;

        GDTaskExceptionHandler.UnobservedTaskException += Observe;
        try
        {
            var task = source.Task.AttachExternalCancellation(Constants.CreateCanceledToken());
            await Check.ThrowsAsync<OperationCanceledException>(
                async () => await task,
                "an already cancelled token should surface as cancellation"
            );
        }
        finally
        {
            GDTaskExceptionHandler.UnobservedTaskException -= Observe;
        }

        // Returning cancelled abandons the original task, so its exception has to be routed to the
        // unobserved handler instead of being dropped on the floor.
        Assertions.AssertThat(observed).IsSame(original);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_AttachExternalCancellation_AlreadyCanceled_ObservesTheAbandonedTask()
    {
        var original = new ExpectedException();
        var source = new GDTaskCompletionSource<int>();
        source.TrySetException(original);

        Exception observed = null!;
        void Observe(Exception exception) => observed = exception;

        GDTaskExceptionHandler.UnobservedTaskException += Observe;
        try
        {
            var task = source.Task.AttachExternalCancellation(Constants.CreateCanceledToken());
            await Check.ThrowsAsync<OperationCanceledException>(
                async () => await task,
                "an already cancelled token should surface as cancellation"
            );
        }
        finally
        {
            GDTaskExceptionHandler.UnobservedTaskException -= Observe;
        }

        Assertions.AssertThat(observed).IsSame(original);
    }

    [TestCase, RequireGodotRuntime]
    public static void Exception_IsOperationCanceledException()
    {
        Assertions.AssertThat(new OperationCanceledException().IsOperationCanceledException()).IsTrue();
        Assertions.AssertThat(new TaskCanceledException().IsOperationCanceledException()).IsTrue();
        Assertions.AssertThat(new ExpectedException().IsOperationCanceledException()).IsFalse();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_AttachExternalCancellation_CancelTokenAfterUse()
    {
        await Constants.WaitForTaskReadyAsync();
        var source = new CancellationTokenSource();
        try
        {
            await Constants.Delay().AttachExternalCancellation(source.Token);
        }
        catch (OperationCanceledException)
        {
            throw new TestFailedException("Operation cancelled with Valid token");
        }
        await source.CancelAsync();
        source = new CancellationTokenSource();
        try
        {
            await Constants.Delay().AttachExternalCancellation(source.Token);
        }
        catch (OperationCanceledException)
        {
            throw new TestFailedException("Operation cancelled with Valid token");
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_AttachExternalCancellation_CancelTokenAfterUse()
    {
        await Constants.WaitForTaskReadyAsync();
        var source = new CancellationTokenSource();
        try
        {
            await Constants.DelayWithReturn().AttachExternalCancellation(source.Token);
        }
        catch (OperationCanceledException)
        {
            throw new TestFailedException("Operation cancelled with Valid token");
        }
        await source.CancelAsync();
        source = new CancellationTokenSource();
        try
        {
            await Constants.DelayWithReturn().AttachExternalCancellation(source.Token);
        }
        catch (OperationCanceledException)
        {
            throw new TestFailedException("Operation cancelled with Valid token");
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_Timeout()
    {
        await Constants.WaitForTaskReadyAsync();
        using (new ScopedStopwatch())
        {
            try
            {
                await GDTask.Never(CancellationToken.None).Timeout(Constants.DelayTimeSpan);
            }
            catch (TimeoutException)
            {
                return;
            }
        }

        throw new TestFailedException("Operation not cancelled");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_Timeout_CustomPlayerLoop()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var task = GDTask.Never(CancellationToken.None)
            .Timeout(TimeSpan.FromSeconds(1), DelayType.DeltaTime, playerLoop)
            .AsTask();

        playerLoop.Tick(0.4);
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        playerLoop.Tick(0.7);

        try
        {
            await task;
        }
        catch (TimeoutException)
        {
            return;
        }

        throw new TestFailedException("Operation not cancelled");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_Timeout()
    {
        await Constants.WaitForTaskReadyAsync();
        using (new ScopedStopwatch())
        {
            try
            {
                await GDTask.Never<int>(CancellationToken.None).Timeout(Constants.DelayTimeSpan);
            }
            catch (TimeoutException)
            {
                return;
            }
        }

        throw new TestFailedException("Operation not cancelled");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_TimeoutWithoutException()
    {
        await Constants.WaitForTaskReadyAsync();
        using (new ScopedStopwatch())
        {
            var isTimeout = await GDTask.Never(CancellationToken.None).TimeoutWithoutException(Constants.DelayTimeSpan);
            Assertions.AssertThat(isTimeout);
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_TimeoutWithoutException_SuccessReturnsFalse()
    {
        await Constants.WaitForTaskReadyAsync();

        var isTimeout = await Constants.Delay().TimeoutWithoutException(TimeSpan.FromSeconds(1));

        Assertions.AssertThat(isTimeout).IsFalse();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_TimeoutWithoutException_FaultedTaskRethrows()
    {
        await Constants.WaitForTaskReadyAsync();

        try
        {
            await GDTask.FromException(new ExpectedException()).TimeoutWithoutException(Constants.DelayTimeSpan);
        }
        catch (ExpectedException)
        {
            return;
        }

        throw new TestFailedException("ExpectedException not thrown");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_TimeoutWithoutException_CanceledTaskReturnsTimeoutIndicator()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        var isTimeout = await GDTask.FromCanceled(cancellationTokenSource.Token).TimeoutWithoutException(Constants.DelayTimeSpan);

        Assertions.AssertThat(isTimeout).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_TimeoutWithoutException_CustomPlayerLoop()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var task = GDTask.Never(CancellationToken.None)
            .TimeoutWithoutException(TimeSpan.FromSeconds(1), DelayType.DeltaTime, playerLoop)
            .AsTask();

        playerLoop.Tick(0.4);
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        playerLoop.Tick(0.7);
        Assertions.AssertThat(await task).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_TimeoutWithoutException()
    {
        await Constants.WaitForTaskReadyAsync();
        using (new ScopedStopwatch())
        {
            var (isTimeout, _) = await GDTask.Never<int>(CancellationToken.None).TimeoutWithoutException(Constants.DelayTimeSpan);
            Assertions.AssertThat(isTimeout).IsTrue();
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_TimeoutWithoutException_SuccessReturnsFalseAndPreservesResult()
    {
        await Constants.WaitForTaskReadyAsync();

        var (isTimeout, result) = await Constants.DelayWithReturn().TimeoutWithoutException(TimeSpan.FromSeconds(1));

        Assertions.AssertThat(isTimeout).IsFalse();
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_TimeoutWithoutException_FaultedTaskRethrows()
    {
        await Constants.WaitForTaskReadyAsync();

        try
        {
            await GDTask.FromException<int>(new ExpectedException()).TimeoutWithoutException(Constants.DelayTimeSpan);
        }
        catch (ExpectedException)
        {
            return;
        }

        throw new TestFailedException("ExpectedException not thrown");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_TimeoutWithoutException_CanceledTaskReturnsTimeoutIndicator()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        var (isTimeout, result) = await GDTask.FromCanceled<int>(cancellationTokenSource.Token).TimeoutWithoutException(Constants.DelayTimeSpan);

        Assertions.AssertThat(isTimeout).IsTrue();
        Assertions.AssertThat(result).IsEqual(0);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_TimeoutWithoutException_CustomPlayerLoop()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var task = GDTask.Never<int>(CancellationToken.None)
            .TimeoutWithoutException(TimeSpan.FromSeconds(1), DelayType.DeltaTime, playerLoop)
            .AsTask();

        playerLoop.Tick(0.4);
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        playerLoop.Tick(0.7);

        var (isTimeout, result) = await task;
        Assertions.AssertThat(isTimeout).IsTrue();
        Assertions.AssertThat(result).IsEqual(0);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_Forget()
    {
        await Constants.WaitForTaskReadyAsync();

        var finished = false;
        Constants.Delay().ContinueWith(() => finished = true).Forget();
        using (new ScopedStopwatch()) await GDTask.WaitUntil(() => finished);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_ForgetT()
    {
        await Constants.WaitForTaskReadyAsync();

        var finished = false;
        var result = 0;
        Constants.DelayWithReturn().ContinueWith(
            returnValue =>
            {
                result = returnValue;
                finished = true;
            }
        ).Forget();
        using (new ScopedStopwatch())
        {
            await GDTask.WaitUntil(() => finished);
        }

        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_Forget_Exception()
    {
        await Constants.WaitForTaskReadyAsync();

        Exception? exception = null;
        Constants.Throw().Forget(exp => exception = exp);
        await GDTask.WaitUntil(() => exception != null);
        Assertions.AssertThat(exception is ExpectedException);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_ForgetT_Exception()
    {
        await Constants.WaitForTaskReadyAsync();

        Exception? exception = null;
        Constants.ThrowT().Forget(exp => exception = exp);
        await GDTask.WaitUntil(() => exception != null);
        Assertions.AssertThat(exception is ExpectedException);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_ContinueWith()
    {
        await Constants.WaitForTaskReadyAsync();
        var finished = false;
        await Constants.Delay().ContinueWith((Action)(() => finished = true));
        Assertions.AssertThat(finished).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_ContinueWithT()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = await Constants.Delay().ContinueWith(() => Constants.ReturnValue);
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_ContinueWith_GDTask()
    {
        await Constants.WaitForTaskReadyAsync();
        await Constants.Delay().ContinueWith(() => Constants.Delay());
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_ContinueWith_GDTaskT()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = await Constants.Delay().ContinueWith(() => Constants.DelayWithReturn());
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_ContinueWith()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = -1;
        await Constants.DelayWithReturn().ContinueWith((Action<int>)(value => result = value));
        await Constants.DelayWithReturn().ContinueWith(() => { });
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_ContinueWithT()
    {
        await Constants.WaitForTaskReadyAsync();
        var result1 = await Constants.DelayWithReturn().ContinueWith(value => value);
        var result2 = await Constants.DelayWithReturn().ContinueWith(() => Constants.ReturnValue);
        Assertions.AssertThat(result1).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(result2).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_ContinueWith_GDTask()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = -1;
        await Constants.DelayWithReturn().ContinueWith(
            value =>
            {
                result = value;
                return Constants.Delay();
            }
        );
        await Constants.DelayWithReturn().ContinueWith(() => Constants.Delay());
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_ContinueWith_GDTaskT()
    {
        await Constants.WaitForTaskReadyAsync();
        var result1 = -1;
        var result2 = await Constants.DelayWithReturn().ContinueWith(
            value =>
            {
                result1 = value;
                return Constants.DelayWithReturn();
            }
        );
        Assertions.AssertThat(result1).IsEqual(result2);
        Assertions.AssertThat(result1).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_ContinueWithVoid()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = false;
        Constants.DelayHalf().ContinueWithVoid(() => result = true);
        await Constants.Delay();
        Assertions.AssertThat(result).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_ContinueWithVoid_GDTaskVoid()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = false;
        Constants.DelayHalf().ContinueWithVoid(async () =>
        {
            await GDTask.NextFrame();
            result = true;
        });
        await Constants.Delay();
        Assertions.AssertThat(result).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_ContinueWithVoid_T()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = false;
        Constants.DelayHalfWithReturn().ContinueWithVoid(value =>
        {
            if (value == Constants.ReturnValue)
            {
                result = true;
            }
        });
        await Constants.Delay();
        Assertions.AssertThat(result).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_ContinueWithVoid()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = false;
        Constants.DelayHalfWithReturn().ContinueWithVoid(() => result = true);
        await Constants.Delay();
        Assertions.AssertThat(result).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_ContinueWithVoid_T_GDTaskVoid()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = false;
        Constants.DelayHalfWithReturn().ContinueWithVoid(async value =>
        {
            await GDTask.NextFrame();
            if (value == Constants.ReturnValue)
            {
                await GDTask.NextFrame();
                result = true;
            }
        });
        await Constants.Delay();
        Assertions.AssertThat(result).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_ContinueWithVoid_GDTaskVoid()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = false;
        Constants.DelayHalfWithReturn().ContinueWithVoid(async () =>
        {
            await GDTask.NextFrame();
            result = true;
        });
        await Constants.Delay();
        Assertions.AssertThat(result).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_Unwrap_GDTask_GDTask()
    {
        await Constants.WaitForTaskReadyAsync();
        await GDTask.FromResult(GDTask.CompletedTask).Unwrap();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTask_Unwrap_GDTask_GDTaskT()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = await GDTask.FromResult(GDTask.FromResult(Constants.ReturnValue)).Unwrap();
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_Unwrap_Task_GDTask()
    {
        await Constants.WaitForTaskReadyAsync();
        await Task.FromResult(GDTask.CompletedTask).Unwrap();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_Unwrap_Task_GDTaskT()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = await Task.FromResult(GDTask.FromResult(Constants.ReturnValue)).Unwrap();
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_Unwrap_Task_GDTask_Captured()
    {
        await GDTask.SwitchToThreadPool();
        await Task.FromResult(GDTask.CompletedTask).Unwrap(true);
        Assertions.AssertThat(Thread.CurrentThread.IsThreadPoolThread).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GDTaskT_Unwrap_Task_GDTaskT_Captured()
    {
        await GDTask.SwitchToThreadPool();
        var result = await Task.FromResult(GDTask.FromResult(Constants.ReturnValue)).Unwrap(true);
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(Thread.CurrentThread.IsThreadPoolThread).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Task_Unwrap_GDTask_Task()
    {
        await Constants.WaitForTaskReadyAsync();
        await GDTask.FromResult(Task.CompletedTask).Unwrap();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Task_Unwrap_GDTask_Task_Captured()
    {
        await GDTask.SwitchToThreadPool();
        await GDTask.FromResult(Task.CompletedTask).Unwrap(true);
        Assertions.AssertThat(Thread.CurrentThread.IsThreadPoolThread).IsTrue();
    }
    
    [TestCase, RequireGodotRuntime]
    public static async Task Task_Unwrap_GDTask_TaskT()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = await GDTask.FromResult(Task.FromResult(Constants.ReturnValue)).Unwrap();
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Task_Unwrap_GDTask_TaskT_Captured()
    {
        await GDTask.SwitchToThreadPool();
        var result = await GDTask.FromResult(Task.FromResult(Constants.ReturnValue)).Unwrap(true);
        Assertions.AssertThat(result).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(Thread.CurrentThread.IsThreadPoolThread).IsTrue();
    }
}