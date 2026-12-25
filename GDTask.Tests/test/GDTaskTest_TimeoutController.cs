using System;
using System.Threading;
using System.Threading.Tasks;
using GDTaskTesting;

namespace GodotTask.Tests;

/// <summary>
/// The controller keeps one cancellation source and one player loop timer across rounds, so a timeout that is
/// requested again before it fired only restarts the countdown.
/// </summary>
[TestSuite]
public class GDTaskTest_TimeoutController
{
    [TestCase, RequireGodotRuntime]
    public static async Task TimeoutController_TimesOut()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        using var controller = new TimeoutController(DelayType.DeltaTime, playerLoop);

        var token = controller.Timeout(TimeSpan.FromSeconds(1));

        playerLoop.Tick(0.4);
        Assertions.AssertThat(token.IsCancellationRequested).IsFalse();
        Assertions.AssertThat(controller.IsTimeout()).IsFalse();

        playerLoop.Tick(0.7);
        Assertions.AssertThat(token.IsCancellationRequested).IsTrue();
        Assertions.AssertThat(controller.IsTimeout()).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TimeoutController_RequestedAgainBeforeItFired_RestartsTheSameSource()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        using var controller = new TimeoutController(DelayType.DeltaTime, playerLoop);

        var token = controller.Timeout(TimeSpan.FromSeconds(1));
        playerLoop.Tick(0.7);

        var restarted = controller.Timeout(TimeSpan.FromSeconds(1));

        Assertions.AssertThat(restarted).IsEqual(token);

        playerLoop.Tick(0.7);
        Assertions.AssertThat(token.IsCancellationRequested).IsFalse();

        playerLoop.Tick(0.4);
        Assertions.AssertThat(token.IsCancellationRequested).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TimeoutController_RequestedAfterATimeout_StartsAFreshRound()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        using var controller = new TimeoutController(DelayType.DeltaTime, playerLoop);

        var expired = controller.Timeout(TimeSpan.FromSeconds(1));
        playerLoop.Tick(1.1);
        Assertions.AssertThat(controller.IsTimeout()).IsTrue();

        var next = controller.Timeout(TimeSpan.FromSeconds(1));

        Assertions.AssertThat(next.IsCancellationRequested).IsFalse();
        Assertions.AssertThat(controller.IsTimeout()).IsFalse();
        Assertions.AssertThat(next.Equals(expired)).IsFalse();

        playerLoop.Tick(0.4);
        Assertions.AssertThat(next.IsCancellationRequested).IsFalse();

        playerLoop.Tick(0.7);
        Assertions.AssertThat(next.IsCancellationRequested).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TimeoutController_Reset_StopsTheCountdown()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        using var controller = new TimeoutController(DelayType.DeltaTime, playerLoop);

        var token = controller.Timeout(TimeSpan.FromSeconds(1));
        playerLoop.Tick(0.4);

        controller.Reset();
        playerLoop.Tick(1.0);

        Assertions.AssertThat(token.IsCancellationRequested).IsFalse();
        Assertions.AssertThat(controller.IsTimeout()).IsFalse();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TimeoutController_LinkedSource_CancelsEveryTokenItHandsOut()
    {
        await Constants.WaitForTaskReadyAsync();
        using var lifetime = new CancellationTokenSource();
        using var playerLoop = new ManualPlayerLoop();
        using var controller = new TimeoutController(lifetime, DelayType.DeltaTime, playerLoop);

        var token = controller.Timeout(TimeSpan.FromSeconds(10));
        Assertions.AssertThat(token.IsCancellationRequested).IsFalse();

        lifetime.Cancel();

        Assertions.AssertThat(token.IsCancellationRequested).IsTrue();
        Assertions.AssertThat(controller.IsTimeout()).IsFalse();

        // Once the linked source is cancelled, a new round reports that instead of starting a countdown.
        Assertions.AssertThat(controller.Timeout(TimeSpan.FromSeconds(1))).IsEqual(lifetime.Token);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TimeoutController_Disposed_RejectsNewRounds()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var controller = new TimeoutController(DelayType.DeltaTime, playerLoop);
        controller.Dispose();

        Check.Throws<ObjectDisposedException>(
            () => controller.Timeout(1),
            "asking for a timeout on a disposed controller should report the controller as disposed"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task TimeoutController_TimesOutOnThePlayerLoop()
    {
        await Constants.WaitForTaskReadyAsync();
        using var controller = new TimeoutController(DelayType.Realtime);

        var token = controller.Timeout(Constants.DelayTimeSpan);
        using (new ScopedStopwatch()) await token.WaitUntilCanceled();

        Assertions.AssertThat(controller.IsTimeout()).IsTrue();
    }
}
