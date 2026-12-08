using System;
using System.Threading;
using GDTaskTesting;
using GodotTask;

namespace GDTaskSmoke;

internal static class ThreadingCases
{
    public static readonly TestCaseInfo[] All =
    [
        new("Threading.RunOnThreadPool", RunOnThreadPool),
        new("Threading.SwitchToThreadPoolAndBack", SwitchToThreadPoolAndBack),
        new("Threading.SwitchToSynchronizationContext", SwitchToSynchronizationContext),
    ];

    private static async GDTask RunOnThreadPool()
    {
        var workerThreadId = -1;

        await GDTask.RunOnThreadPool(() => workerThreadId = Environment.CurrentManagedThreadId);

        Check.True(workerThreadId != TestEnv.MainThreadId, $"RunOnThreadPool ran on the main thread ({workerThreadId})");
        Check.True(TestEnv.IsMainThread, "RunOnThreadPool did not resume on the main thread");
    }

    private static async GDTask SwitchToThreadPoolAndBack()
    {
        await GDTask.SwitchToThreadPool();

        var leftMainThread = !TestEnv.IsMainThread;

        await GDTask.SwitchToMainThread();

        Check.True(leftMainThread, "SwitchToThreadPool did not leave the main thread");
        Check.True(TestEnv.IsMainThread, "SwitchToMainThread did not resume on the main thread");
    }

    private static async GDTask SwitchToSynchronizationContext()
    {
        var context = SynchronizationContext.Current;

        Check.NotNull(context, "no SynchronizationContext on the main thread");

        await GDTask.SwitchToThreadPool();

        var leftMainThread = !TestEnv.IsMainThread;

        await GDTask.SwitchToSynchronizationContext(context!);

        Check.True(leftMainThread, "SwitchToThreadPool did not leave the main thread");
        Check.True(TestEnv.IsMainThread, "SwitchToSynchronizationContext did not resume on the main thread");
    }
}
