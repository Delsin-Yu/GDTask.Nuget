using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GDTaskTesting;

namespace GodotTask.Tests;

[TestSuite]
public class GDTaskTest_Shorthand
{
    [TestCase, RequireGodotRuntime]
    public static async Task GetAwaiter_GDTaskArray()
    {
        await Constants.WaitForTaskReadyAsync();
        await new[] { Constants.Delay(), Constants.Delay() };
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GetAwaiter_GDTaskIEnumerable()
    {
        await Constants.WaitForTaskReadyAsync();
        await RepeatedEnumerable();
        return;

        static IEnumerable<GDTask> RepeatedEnumerable()
        {
            for (var i = 0; i < 20; i++)
                yield return Constants.Delay();
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GetAwaiter_GDTaskTArray()
    {
        await Constants.WaitForTaskReadyAsync();
        var result = await new[] { Constants.DelayWithReturn(), Constants.DelayWithReturn() };
        Assertions.AssertThat(result[0]).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(result[1]).IsEqual(Constants.ReturnValue);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GetAwaiter_GDTaskTIEnumerable()
    {
        await Constants.WaitForTaskReadyAsync();
        await RepeatedEnumerable();
        return;

        static IEnumerable<GDTask<int>> RepeatedEnumerable()
        {
            for (var i = 0; i < 20; i++)
                yield return Constants.DelayWithReturn();
        }
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GetAwaiter_GDTaskTuple()
    {
        var (result1, result2) = await (Constants.DelayWithReturn(), Constants.DelayWithReturn());
        Assertions.AssertThat(result1).IsEqual(Constants.ReturnValue);
        Assertions.AssertThat(result2).IsEqual(Constants.ReturnValue);
    }

    // Every task in a tuple holds a different result type, so the overload only binds when each tuple element
    // is matched to its own type parameter.
    [TestCase, RequireGodotRuntime]
    public static async Task GetAwaiter_GDTaskTuple_11Elements()
    {
        await Constants.WaitForTaskReadyAsync();
        var (r1, r2, r3, r4, r5, r6, r7, r8, r9, r10, r11) = await (
            Yielded(1),
            Yielded("2"),
            Yielded(true),
            Yielded(4L),
            Yielded(5.0f),
            Yielded(6.0d),
            Yielded((byte)7),
            Yielded('8'),
            Yielded((short)9),
            Yielded(10u),
            Yielded(11m)
        );

        Assertions.AssertThat(r1).IsEqual(1);
        Assertions.AssertThat(r2).IsEqual("2");
        Assertions.AssertThat(r3).IsEqual(true);
        Assertions.AssertThat(r4).IsEqual(4L);
        Assertions.AssertThat(r5).IsEqual(5.0f);
        Assertions.AssertThat(r6).IsEqual(6.0d);
        Assertions.AssertThat(r7).IsEqual((byte)7);
        Assertions.AssertThat(r8).IsEqual('8');
        Assertions.AssertThat(r9).IsEqual((short)9);
        Assertions.AssertThat(r10).IsEqual(10u);
        Assertions.AssertThat(r11).IsEqual(11m);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GetAwaiter_GDTaskTuple_13Elements()
    {
        await Constants.WaitForTaskReadyAsync();
        var (r1, r2, r3, r4, r5, r6, r7, r8, r9, r10, r11, r12, r13) = await (
            Yielded(1),
            Yielded("2"),
            Yielded(true),
            Yielded(4L),
            Yielded(5.0f),
            Yielded(6.0d),
            Yielded((byte)7),
            Yielded('8'),
            Yielded((short)9),
            Yielded(10u),
            Yielded(11m),
            Yielded((sbyte)12),
            Yielded(13UL)
        );

        Assertions.AssertThat(r1).IsEqual(1);
        Assertions.AssertThat(r2).IsEqual("2");
        Assertions.AssertThat(r3).IsEqual(true);
        Assertions.AssertThat(r4).IsEqual(4L);
        Assertions.AssertThat(r5).IsEqual(5.0f);
        Assertions.AssertThat(r6).IsEqual(6.0d);
        Assertions.AssertThat(r7).IsEqual((byte)7);
        Assertions.AssertThat(r8).IsEqual('8');
        Assertions.AssertThat(r9).IsEqual((short)9);
        Assertions.AssertThat(r10).IsEqual(10u);
        Assertions.AssertThat(r11).IsEqual(11m);
        Assertions.AssertThat(r12).IsEqual((sbyte)12);
        Assertions.AssertThat(r13).IsEqual(13UL);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GetAwaiter_GDTaskTuple_15Elements()
    {
        await Constants.WaitForTaskReadyAsync();
        var (r1, r2, r3, r4, r5, r6, r7, r8, r9, r10, r11, r12, r13, r14, r15) = await (
            Yielded(1),
            Yielded("2"),
            Yielded(true),
            Yielded(4L),
            Yielded(5.0f),
            Yielded(6.0d),
            Yielded((byte)7),
            Yielded('8'),
            Yielded((short)9),
            Yielded(10u),
            Yielded(11m),
            Yielded((sbyte)12),
            Yielded(13UL),
            Yielded((ushort)14),
            Yielded(new DateTime(15))
        );

        Assertions.AssertThat(r1).IsEqual(1);
        Assertions.AssertThat(r2).IsEqual("2");
        Assertions.AssertThat(r3).IsEqual(true);
        Assertions.AssertThat(r4).IsEqual(4L);
        Assertions.AssertThat(r5).IsEqual(5.0f);
        Assertions.AssertThat(r6).IsEqual(6.0d);
        Assertions.AssertThat(r7).IsEqual((byte)7);
        Assertions.AssertThat(r8).IsEqual('8');
        Assertions.AssertThat(r9).IsEqual((short)9);
        Assertions.AssertThat(r10).IsEqual(10u);
        Assertions.AssertThat(r11).IsEqual(11m);
        Assertions.AssertThat(r12).IsEqual((sbyte)12);
        Assertions.AssertThat(r13).IsEqual(13UL);
        Assertions.AssertThat(r14).IsEqual((ushort)14);
        Assertions.AssertThat(r15).IsEqual(new DateTime(15));
    }

    private static async GDTask<T> Yielded<T>(T value)
    {
        await GDTask.Yield();
        return value;
    }
}
