using System;
using System.Threading;
using GDTaskTesting;
using GodotTask;

namespace GDTaskSmoke;

internal static class CancellationCases
{
    public static readonly TestCaseInfo[] All =
    [
        new("Cancellation.Delay", CancelDelay),
        new("Cancellation.NextFramePreCanceled", NextFramePreCanceled),
        new("Cancellation.AttachExternal", AttachExternal),
        new("Cancellation.Timeout", TimeoutThrows),
        new("Cancellation.TimeoutWithoutException", TimeoutWithoutException),
        new("Cancellation.SuppressThrow", SuppressCancellationThrow),
    ];

    private static async GDTask CancelDelay()
    {
        using var source = new CancellationTokenSource();
        using var timer = new System.Threading.Timer(_ => source.Cancel(), null, 20, Timeout.Infinite);

        await Check.ThrowsAsync<OperationCanceledException>(() => GDTask.Delay(2000, source.Token), "a canceled delay did not throw");
    }

    private static async GDTask NextFramePreCanceled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Check.ThrowsAsync<OperationCanceledException>(() => GDTask.NextFrame(PlayerLoopTiming.PhysicsProcess, source.Token), "a pre-canceled NextFrame did not throw");
    }

    private static async GDTask AttachExternal()
    {
        using var source = new CancellationTokenSource();
        using var timer = new System.Threading.Timer(_ => source.Cancel(), null, 20, Timeout.Infinite);

        var inner = GDTask.Delay(2000);

        await Check.ThrowsAsync<OperationCanceledException>(() => inner.AttachExternalCancellation(source.Token), "AttachExternalCancellation did not throw");
    }

    private static async GDTask TimeoutThrows()
    {
        await Check.ThrowsAsync<TimeoutException>(() => GDTask.Never().Timeout(TimeSpan.FromMilliseconds(50)), "Timeout did not throw");
    }

    private static async GDTask TimeoutWithoutException()
    {
        var isTimeout = await GDTask.Never().TimeoutWithoutException(TimeSpan.FromMilliseconds(50));

        Check.True(isTimeout, "TimeoutWithoutException did not report a timeout");
    }

    private static async GDTask SuppressCancellationThrow()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        var isCanceled = await GDTask.DelayFrame(1, source.Token).SuppressCancellationThrow();

        Check.True(isCanceled, "SuppressCancellationThrow did not report cancellation");
    }
}
