using System;
using System.Threading;
using System.Threading.Tasks;
using GodotTask;

namespace GDTaskSmoke;

internal static class FactoryCases
{
    public static readonly SmokeCase[] All =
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
        SmokeCheck.True(GDTask.CompletedTask.Status == GDTaskStatus.Succeeded, "CompletedTask is not in the succeeded state");

        var value = await GDTask.FromResult(42);

        SmokeCheck.Equal(42, value, "FromResult returned an unexpected value");
    }

    private static async GDTask FromException()
    {
        await SmokeCheck.ThrowsAsync<InvalidOperationException>(() => GDTask.FromException(new InvalidOperationException("boom")), "FromException did not throw");
    }

    private static async GDTask FromCanceled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        await SmokeCheck.ThrowsAsync<OperationCanceledException>(() => GDTask.FromCanceled(source.Token), "FromCanceled did not throw");
    }

    private static async GDTask CompletionSource()
    {
        var succeeded = new GDTaskCompletionSource();
        var succeededTask = succeeded.Task;

        SmokeCheck.True(succeededTask.Status == GDTaskStatus.Pending, "a fresh completion source is not pending");
        SmokeCheck.True(succeeded.TrySetResult(), "TrySetResult returned false");
        await succeededTask;
        SmokeCheck.True(succeededTask.Status == GDTaskStatus.Succeeded, "the completion source did not succeed");

        var faulted = new GDTaskCompletionSource();
        var faultedTask = faulted.Task;

        SmokeCheck.True(faulted.TrySetException(new InvalidOperationException("boom")), "TrySetException returned false");
        await SmokeCheck.ThrowsAsync<InvalidOperationException>(() => faultedTask, "a faulted completion source did not throw");

        var canceled = new GDTaskCompletionSource();
        var canceledTask = canceled.Task;

        SmokeCheck.True(canceled.TrySetCanceled(), "TrySetCanceled returned false");
        await SmokeCheck.ThrowsAsync<OperationCanceledException>(() => canceledTask, "a canceled completion source did not throw");
    }

    private static async GDTask AutoResetCompletionSource()
    {
        var source = AutoResetGDTaskCompletionSource.Create();
        var task = source.Task;

        SmokeCheck.True(task.Status == GDTaskStatus.Pending, "a fresh auto reset completion source is not pending");
        SmokeCheck.True(source.TrySetResult(), "TrySetResult returned false");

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

        SmokeCheck.Equal(7, first, "AsyncLazy returned an unexpected value");
        SmokeCheck.Equal(first, second, "AsyncLazy returned a different value on the second await");
        SmokeCheck.Equal(1, calls, $"AsyncLazy factory ran {calls} times");
    }

    private static async GDTask TaskInterop()
    {
        var fromTask = await Task.FromResult(5).AsGDTask();

        SmokeCheck.Equal(5, fromTask, "AsGDTask lost the result");

        var asTask = GDTask.FromResult(6).AsTask();

        SmokeCheck.Equal(6, asTask.GetAwaiter().GetResult(), "AsTask lost the result");
    }
}
