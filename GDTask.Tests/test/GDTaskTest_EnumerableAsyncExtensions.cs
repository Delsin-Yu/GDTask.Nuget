using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GDTaskTesting;

namespace GodotTask.Tests;

/// <summary>
/// The selector overloads exist so a lambda that returns a GDTask resolves to a sequence of tasks instead of
/// falling back to the System.Linq overload and producing a sequence of delegates.
/// </summary>
[TestSuite]
public class GDTaskTest_EnumerableAsyncExtensions
{
    [TestCase, RequireGodotRuntime]
    public static async Task Select_GDTask()
    {
        await Constants.WaitForTaskReadyAsync();
        var completed = 0;
        IEnumerable<GDTask> tasks = Enumerable.Range(0, 3).Select(async value =>
        {
            await GDTask.Yield();
            completed += value;
        });

        await GDTask.WhenAll(tasks);

        Assertions.AssertThat(completed).IsEqual(0 + 1 + 2);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Select_GDTaskT()
    {
        await Constants.WaitForTaskReadyAsync();
        IEnumerable<GDTask<int>> tasks = Enumerable.Range(0, 3).Select(async value =>
        {
            await GDTask.Yield();
            return value * 2;
        });

        Assertions.AssertThat(await GDTask.WhenAll(tasks)).ContainsExactly(0, 2, 4);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Select_GDTask_WithIndex()
    {
        await Constants.WaitForTaskReadyAsync();
        var completed = 0;
        IEnumerable<GDTask> tasks = Enumerable.Range(0, 3).Select(async (value, index) =>
        {
            await GDTask.Yield();
            completed += value + index;
        });

        await GDTask.WhenAll(tasks);

        Assertions.AssertThat(completed).IsEqual(0 + 2 + 4);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Select_GDTaskT_WithIndex()
    {
        await Constants.WaitForTaskReadyAsync();
        IEnumerable<GDTask<int>> tasks = Enumerable.Range(0, 3).Select(async (value, index) =>
        {
            await GDTask.Yield();
            return value + index;
        });

        Assertions.AssertThat(await GDTask.WhenAll(tasks)).ContainsExactly(0, 2, 4);
    }
}
