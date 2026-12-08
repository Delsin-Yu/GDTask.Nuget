using System;
using System.Diagnostics;
using System.Threading;
using Godot;
using GodotTask;

namespace GDTaskSmoke;

internal static class DelayCases
{
    public static readonly SmokeCase[] All =
    [
        new("Delay.DelayFrame3", DelayFrameThree),
        new("Delay.DelayFrame0", DelayFrameZero),
        new("Delay.DeltaTime", DelayDeltaTime),
        new("Delay.Realtime", DelayRealtime),
        new("Delay.NegativeThrows", NegativeThrows),
        new("Wait.Until", WaitUntil),
        new("Wait.While", WaitWhile),
        new("Wait.ValueChanged", WaitValueChanged),
        new("Wait.UntilCanceled", WaitUntilCanceled),
    ];

    private static async GDTask DelayFrameThree()
    {
        var before = Engine.GetProcessFrames();

        await GDTask.DelayFrame(3);

        var elapsedFrames = Engine.GetProcessFrames() - before;

        SmokeCheck.True(elapsedFrames >= 3, $"DelayFrame(3) advanced {elapsedFrames} frames");
        SmokeCheck.True(SmokeEnv.IsMainThread, "DelayFrame did not resume on the main thread");
    }

    private static async GDTask DelayFrameZero()
    {
        var before = Engine.GetProcessFrames();

        await GDTask.DelayFrame(0);

        var elapsedFrames = Engine.GetProcessFrames() - before;

        SmokeCheck.True(elapsedFrames <= 1, $"DelayFrame(0) advanced {elapsedFrames} frames");
    }

    private static async GDTask DelayDeltaTime()
    {
        var before = Engine.GetProcessFrames();
        var stopwatch = Stopwatch.StartNew();

        await GDTask.Delay(50);

        // Delta time accumulates the engine's scaled `_Process` delta, which is not the wall clock:
        // headless frames are uncapped and the delta can overshoot, so only sanity check the lower bound.
        SmokeCheck.True(Engine.GetProcessFrames() > before, "Delay(50) did not span a process frame");
        SmokeCheck.True(stopwatch.ElapsedMilliseconds >= 10, $"Delay(50) returned after {stopwatch.ElapsedMilliseconds}ms");
    }

    private static async GDTask DelayRealtime()
    {
        var stopwatch = Stopwatch.StartNew();

        await GDTask.Delay(50, DelayType.Realtime);

        SmokeCheck.True(stopwatch.ElapsedMilliseconds >= 40, $"Delay(50, Realtime) took {stopwatch.ElapsedMilliseconds}ms");
    }

    private static GDTask NegativeThrows()
    {
        SmokeCheck.Throws<ArgumentOutOfRangeException>(() => GDTask.DelayFrame(-1), "DelayFrame(-1) did not throw");
        SmokeCheck.Throws<ArgumentOutOfRangeException>(() => GDTask.Delay(-1), "Delay(-1) did not throw");
        return GDTask.CompletedTask;
    }

    private static async GDTask WaitUntil()
    {
        var counter = 0;

        await GDTask.WaitUntil(() => ++counter >= 3);

        SmokeCheck.True(counter >= 3, $"WaitUntil predicate ran {counter} times");
    }

    private static async GDTask WaitWhile()
    {
        var counter = 0;

        await GDTask.WaitWhile(() => ++counter < 3);

        SmokeCheck.True(counter >= 3, $"WaitWhile predicate ran {counter} times");
    }

    private static async GDTask WaitValueChanged()
    {
        var holder = new Holder { Value = 0 };

        _ = FlipAsync(holder);

        var value = await GDTask.WaitUntilValueChanged(holder, static current => current.Value);

        SmokeCheck.Equal(1, value, "WaitUntilValueChanged returned an unexpected value");
    }

    private static async GDTask WaitUntilCanceled()
    {
        using var source = new CancellationTokenSource();
        using var timer = new System.Threading.Timer(_ => source.Cancel(), null, 20, Timeout.Infinite);

        await GDTask.WaitUntilCanceled(source.Token);

        SmokeCheck.True(source.IsCancellationRequested, "WaitUntilCanceled resumed before the token was canceled");
    }

    private static async GDTask FlipAsync(Holder holder)
    {
        await GDTask.DelayFrame(2);
        holder.Value = 1;
    }

    private sealed class Holder
    {
        public int Value;
    }
}
