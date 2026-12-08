using System;
using System.Collections.Generic;
using GodotTask;

namespace GDTaskSmoke;

internal static class WhenCases
{
    public static readonly SmokeCase[] All =
    [
        new("WhenAll.Tuple", WhenAllTuple),
        new("WhenAll.Enumerable", WhenAllEnumerable),
        new("WhenAll.NonGeneric", WhenAllNested),
        new("WhenAny.Index", WhenAnyIndex),
        new("WhenEach.Order", WhenEachOrder),
        new("ContinueWith.Value", ContinueWithValue),
        new("ContinueWithVoid.Action", ContinueWithVoidAction),
    ];

    private static async GDTask WhenAllTuple()
    {
        // Completion order is 2, 3, 1 but the tuple must keep the argument order.
        var (first, second, third) = await GDTask.WhenAll(ValueAfterFrames(1, 3), ValueAfterFrames(2, 1), ValueAfterFrames(3, 2));

        SmokeCheck.Equal(1, first, "WhenAll tuple is not in argument order");
        SmokeCheck.Equal(2, second, "WhenAll tuple is not in argument order");
        SmokeCheck.Equal(3, third, "WhenAll tuple is not in argument order");
        SmokeCheck.True(SmokeEnv.IsMainThread, "WhenAll did not resume on the main thread");
    }

    private static async GDTask WhenAllEnumerable()
    {
        IEnumerable<GDTask<int>> tasks = [ValueAfterFrames(1, 3), ValueAfterFrames(2, 1), ValueAfterFrames(3, 2)];

        var results = await GDTask.WhenAll(tasks);

        SmokeCheck.Equal(3, results.Length, "WhenAll returned an unexpected result count");
        SmokeCheck.Equal(1, results[0], "WhenAll results are not in argument order");
        SmokeCheck.Equal(3, results[2], "WhenAll results are not in argument order");
    }

    private static async GDTask WhenAllNested()
    {
        await GDTask.WhenAll(GDTask.DelayFrame(1), GDTask.DelayFrame(2), GDTask.DelayFrame(3));

        SmokeCheck.True(SmokeEnv.IsMainThread, "WhenAll (non generic) did not resume on the main thread");
    }

    private static async GDTask WhenAnyIndex()
    {
        var index = await GDTask.WhenAny(GDTask.Delay(1000), GDTask.DelayFrame(1));

        SmokeCheck.Equal(1, index, "WhenAny picked the wrong winner");
    }

    private static async GDTask WhenEachOrder()
    {
        var results = new List<int>();

        await foreach (var task in GDTask.WhenEach(ValueAfterFrames(1, 1), ValueAfterFrames(2, 3), ValueAfterFrames(3, 2))) results.Add(await task);

        SmokeCheck.Equal(3, results.Count, "WhenEach yielded an unexpected item count");
        SmokeCheck.Equal(1, results[0], $"WhenEach completion order was {string.Join(",", results)}");
        SmokeCheck.Equal(3, results[1], $"WhenEach completion order was {string.Join(",", results)}");
        SmokeCheck.Equal(2, results[2], $"WhenEach completion order was {string.Join(",", results)}");
    }

    private static async GDTask ContinueWithValue()
    {
        var value = await GDTask.DelayFrame(1).ContinueWith(static () => 3);

        SmokeCheck.Equal(3, value, "ContinueWith(Func<T>) returned an unexpected value");

        var chained = await GDTask.FromResult(4).ContinueWith(static previous => GDTask.FromResult(previous + 1));

        SmokeCheck.Equal(5, chained, "ContinueWith(Func<T, GDTask<T>>) returned an unexpected value");
    }

    private static async GDTask ContinueWithVoidAction()
    {
        var flag = false;

        GDTask.DelayFrame(1).ContinueWithVoid(() => flag = true);

        await GDTask.DelayFrame(3);

        SmokeCheck.True(flag, "ContinueWithVoid(Action) did not run");
    }

    private static async GDTask<int> ValueAfterFrames(int value, int frames)
    {
        await GDTask.DelayFrame(frames);
        return value;
    }
}
