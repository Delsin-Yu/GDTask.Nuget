using System;
using System.Threading;
using GodotTask;

namespace GDTaskSmoke;

internal static class ThreadingCases
{
    public static readonly SmokeCase[] All =
    [
        new("Threading.RunOnThreadPool", RunOnThreadPool),
        new("Threading.SwitchToThreadPoolAndBack", SwitchToThreadPoolAndBack),
        new("Threading.SwitchToSynchronizationContext", SwitchToSynchronizationContext),
    ];

    private static async GDTask RunOnThreadPool()
    {
        var workerThreadId = -1;

        await GDTask.RunOnThreadPool(() => workerThreadId = Environment.CurrentManagedThreadId);

        SmokeCheck.True(workerThreadId != SmokeEnv.MainThreadId, $"RunOnThreadPool ran on the main thread ({workerThreadId})");
        SmokeCheck.True(SmokeEnv.IsMainThread, "RunOnThreadPool did not resume on the main thread");
    }

    private static async GDTask SwitchToThreadPoolAndBack()
    {
        await GDTask.SwitchToThreadPool();

        var leftMainThread = !SmokeEnv.IsMainThread;

        await GDTask.SwitchToMainThread();

        SmokeCheck.True(leftMainThread, "SwitchToThreadPool did not leave the main thread");
        SmokeCheck.True(SmokeEnv.IsMainThread, "SwitchToMainThread did not resume on the main thread");
    }

    private static async GDTask SwitchToSynchronizationContext()
    {
        var context = SynchronizationContext.Current;

        SmokeCheck.NotNull(context, "no SynchronizationContext on the main thread");

        await GDTask.SwitchToThreadPool();

        var leftMainThread = !SmokeEnv.IsMainThread;

        await GDTask.SwitchToSynchronizationContext(context!);

        SmokeCheck.True(leftMainThread, "SwitchToThreadPool did not leave the main thread");
        SmokeCheck.True(SmokeEnv.IsMainThread, "SwitchToSynchronizationContext did not resume on the main thread");
    }
}
