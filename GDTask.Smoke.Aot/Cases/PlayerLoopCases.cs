using System;
using Godot;
using GodotTask;

namespace GDTaskSmoke;

internal static class PlayerLoopCases
{
    public static readonly SmokeCase[] All =
    [
        new("PlayerLoop.NextFrame.Process", NextFrameProcess),
        new("PlayerLoop.NextFrame.PhysicsProcess", NextFramePhysicsProcess),
        new("PlayerLoop.NextFrame.IsolatedProcess", NextFrameIsolatedProcess),
        new("PlayerLoop.NextFrame.IsolatedPhysicsProcess", NextFrameIsolatedPhysicsProcess),
        new("PlayerLoop.NextFrame.DeferredProcess", NextFrameDeferredProcess),
        new("PlayerLoop.Yield", YieldProcess),
        new("PlayerLoop.WaitForPhysicsProcess", WaitForPhysicsProcess),
        new("PlayerLoop.Deferred", Deferred),
        new("PlayerLoop.Post", Post),
        new("PlayerLoop.CustomLoop", CustomLoop),
    ];

    private static async GDTask NextFrameProcess()
    {
        var before = Engine.GetProcessFrames();

        await GDTask.NextFrame();

        var after = Engine.GetProcessFrames();

        SmokeCheck.True(after > before, $"process frame did not advance ({before} -> {after})");
        SmokeCheck.True(SmokeEnv.IsMainThread, "NextFrame(Process) did not resume on the main thread");
    }

    private static async GDTask NextFramePhysicsProcess()
    {
        var before = Engine.GetPhysicsFrames();

        await GDTask.NextFrame(PlayerLoopTiming.PhysicsProcess);

        var after = Engine.GetPhysicsFrames();

        SmokeCheck.True(after > before, $"physics frame did not advance ({before} -> {after})");
        SmokeCheck.True(SmokeEnv.IsMainThread, "NextFrame(PhysicsProcess) did not resume on the main thread");
    }

    private static async GDTask NextFrameIsolatedProcess()
    {
        var before = Engine.GetProcessFrames();

        await GDTask.NextFrame(PlayerLoopTiming.IsolatedProcess);

        var after = Engine.GetProcessFrames();

        SmokeCheck.True(after > before, $"process frame did not advance ({before} -> {after})");
    }

    private static async GDTask NextFrameIsolatedPhysicsProcess()
    {
        var before = Engine.GetPhysicsFrames();

        await GDTask.NextFrame(PlayerLoopTiming.IsolatedPhysicsProcess);

        var after = Engine.GetPhysicsFrames();

        SmokeCheck.True(after > before, $"physics frame did not advance ({before} -> {after})");
    }

    private static async GDTask NextFrameDeferredProcess()
    {
        var before = Engine.GetProcessFrames();

        await GDTask.NextFrame(PlayerLoopTiming.DeferredProcess);

        var after = Engine.GetProcessFrames();

        SmokeCheck.True(after >= before, $"process frame went backwards ({before} -> {after})");
        SmokeCheck.True(SmokeEnv.IsMainThread, "NextFrame(DeferredProcess) did not resume on the main thread");
    }

    private static async GDTask YieldProcess()
    {
        var before = Engine.GetProcessFrames();

        await GDTask.Yield();

        var after = Engine.GetProcessFrames();

        SmokeCheck.True(after > before, $"process frame did not advance ({before} -> {after})");
    }

    private static async GDTask WaitForPhysicsProcess()
    {
        var before = Engine.GetPhysicsFrames();

        await GDTask.WaitForPhysicsProcess();

        var after = Engine.GetPhysicsFrames();

        SmokeCheck.True(after > before, $"physics frame did not advance ({before} -> {after})");
    }

    private static async GDTask Deferred()
    {
        var before = Engine.GetProcessFrames();

        await GDTask.Deferred();

        var elapsedFrames = Engine.GetProcessFrames() - before;

        SmokeCheck.True(elapsedFrames <= 1, $"Deferred spanned {elapsedFrames} process frames");
        SmokeCheck.True(SmokeEnv.IsMainThread, "Deferred did not resume on the main thread");
    }

    private static async GDTask Post()
    {
        var posted = false;

        GDTask.Post(() => posted = true);

        // A posted continuation joins the continuation queue for the current tick, which can mean it
        // runs one tick after the next frame has already resumed us, so give it two ticks.
        await GDTask.DelayFrame(2);

        SmokeCheck.True(posted, "GDTask.Post continuation did not run");
    }

    private static async GDTask CustomLoop()
    {
        var loop = new TestPlayerLoop();
        var completed = false;

        var task = RunOnCustomLoopAsync(loop, () => completed = true);

        SmokeCheck.False(completed, "custom player loop item completed before Tick");

        loop.Tick();

        SmokeCheck.True(completed, "custom player loop item did not run on Tick");

        await task;

        loop.Predelete();
    }

    private static async GDTask RunOnCustomLoopAsync(IPlayerLoop loop, Action onCompleted)
    {
        await GDTask.NextFrame(loop);
        onCompleted();
    }

    private sealed class TestPlayerLoop : IPlayerLoop
    {
        public event Action<double> OnProcess = delegate { };
        public event Action OnPredelete = delegate { };

        public void Tick(double deltaTime = 0.0) => OnProcess(deltaTime);

        public void Predelete() => OnPredelete();
    }
}
