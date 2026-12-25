using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GDTaskTesting;

namespace GodotTask.Tests;

/// <summary>
/// The progress objects call their handler synchronously on the reporting thread, so a report shows up in the
/// handler before <see cref="IProgress{T}.Report" /> returns, unlike System.Progress which posts it to the
/// captured synchronization context.
/// </summary>
[TestSuite]
public class GDTaskTest_Progress
{
    [TestCase, RequireGodotRuntime]
    public static async Task Progress_Create_ReportsSynchronously()
    {
        await Constants.WaitForTaskReadyAsync();
        var seen = new List<float>();
        var progress = Progress.Create<float>(value => seen.Add(value));

        progress.Report(0.25f);
        progress.Report(0.5f);

        Assertions.AssertThat(string.Join(", ", seen)).IsEqual("0.25, 0.5");
    }

    [TestCase, RequireGodotRuntime]
    public static void Progress_Create_NullHandler_DoesNothing()
    {
        var progress = Progress.Create<float>(null);

        progress.Report(0.5f);

        Assertions.AssertThat(progress).IsNotNull();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Progress_CreateOnlyValueChanged_SkipsRepeatedValues()
    {
        await Constants.WaitForTaskReadyAsync();
        var seen = new List<int>();
        var progress = Progress.CreateOnlyValueChanged<int>(value => seen.Add(value));

        progress.Report(1);
        progress.Report(1);
        progress.Report(2);
        progress.Report(2);
        progress.Report(1);

        Assertions.AssertThat(string.Join(", ", seen)).IsEqual("1, 2, 1");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Progress_CreateOnlyValueChanged_ReportsTheFirstValueEvenWhenItIsDefault()
    {
        await Constants.WaitForTaskReadyAsync();
        var seen = new List<int>();
        var progress = Progress.CreateOnlyValueChanged<int>(value => seen.Add(value));

        progress.Report(0);
        progress.Report(0);

        Assertions.AssertThat(string.Join(", ", seen)).IsEqual("0");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task Progress_CreateOnlyValueChanged_UsesTheSuppliedComparer()
    {
        await Constants.WaitForTaskReadyAsync();
        var seen = new List<int>();
        var progress = Progress.CreateOnlyValueChanged<int>(value => seen.Add(value), new SameTensComparer());

        progress.Report(1);
        progress.Report(9);
        progress.Report(10);
        progress.Report(19);
        progress.Report(20);

        Assertions.AssertThat(string.Join(", ", seen)).IsEqual("1, 10, 20");
    }

    [TestCase, RequireGodotRuntime]
    public static void Progress_CreateOnlyValueChanged_NullHandler_DoesNothing()
    {
        var progress = Progress.CreateOnlyValueChanged<int>(null);

        progress.Report(1);

        Assertions.AssertThat(progress).IsNotNull();
    }

    private sealed class SameTensComparer : IEqualityComparer<int>
    {
        public bool Equals(int left, int right) => left / 10 == right / 10;

        public int GetHashCode(int value) => value / 10;
    }
}
