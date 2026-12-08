using System;
using System.Threading;
using System.Threading.Tasks;
using GDTaskTesting;
using GodotTask;

namespace GDTaskSmoke;

internal static class FactoryCases
{
    public static readonly TestCaseInfo[] All =
    [
        new("Factory.CompletedAndFromResult", CompletedAndFromResult),
        new("Factory.FromException", FromException),
        new("Factory.FromCanceled", FromCanceled),
        new("Factory.CompletionSource", CompletionSource),
        new("Factory.AutoResetCompletionSource", AutoResetCompletionSource),
        new("Factory.AsyncLazy", AsyncLazy),
        new("Factory.TaskInterop", TaskInterop),
    ];

    private static async GDTask CompletedAndFromResult()
    {
        Check.True(GDTask.CompletedTask.Status == GDTaskStatus.Succeeded, "CompletedTask is not in the succeeded state");

        var value = await GDTask.FromResult(42);

        Check.Equal(42, value, "FromResult returned an unexpected value");
    }

    private static async GDTask FromException()
    {
        await Check.ThrowsAsync<InvalidOperationException>(() => GDTask.FromException(new InvalidOperationException("boom")), "FromException did not throw");
    }

    private static async GDTask FromCanceled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Check.ThrowsAsync<OperationCanceledException>(() => GDTask.FromCanceled(source.Token), "FromCanceled did not throw");
    }

    private static async GDTask CompletionSource()
    {
        var succeeded = new GDTaskCompletionSource();
        var succeededTask = succeeded.Task;

        Check.True(succeededTask.Status == GDTaskStatus.Pending, "a fresh completion source is not pending");
        Check.True(succeeded.TrySetResult(), "TrySetResult returned false");
        await succeededTask;
        Check.True(succeededTask.Status == GDTaskStatus.Succeeded, "the completion source did not succeed");

        var faulted = new GDTaskCompletionSource();
        var faultedTask = faulted.Task;

        Check.True(faulted.TrySetException(new InvalidOperationException("boom")), "TrySetException returned false");
        await Check.ThrowsAsync<InvalidOperationException>(() => faultedTask, "a faulted completion source did not throw");

        var canceled = new GDTaskCompletionSource();
        var canceledTask = canceled.Task;

        Check.True(canceled.TrySetCanceled(), "TrySetCanceled returned false");
        await Check.ThrowsAsync<OperationCanceledException>(() => canceledTask, "a canceled completion source did not throw");
    }

    private static async GDTask AutoResetCompletionSource()
    {
        var source = AutoResetGDTaskCompletionSource.Create();
        var task = source.Task;

        Check.True(task.Status == GDTaskStatus.Pending, "a fresh auto reset completion source is not pending");
        Check.True(source.TrySetResult(), "TrySetResult returned false");

        await task;
    }

    private static async GDTask AsyncLazy()
    {
        var calls = 0;

        var lazy = GDTask.Lazy(async () =>
        {
            calls++;
            await GDTask.NextFrame();
            return 7;
        });

        var first = await lazy;
        var second = await lazy;

        Check.Equal(7, first, "AsyncLazy returned an unexpected value");
        Check.Equal(first, second, "AsyncLazy returned a different value on the second await");
        Check.Equal(1, calls, $"AsyncLazy factory ran {calls} times");
    }

    private static async GDTask TaskInterop()
    {
        var fromTask = await Task.FromResult(5).AsGDTask();

        Check.Equal(5, fromTask, "AsGDTask lost the result");

        var asTask = GDTask.FromResult(6).AsTask();

        Check.Equal(6, asTask.GetAwaiter().GetResult(), "AsTask lost the result");
    }
}
