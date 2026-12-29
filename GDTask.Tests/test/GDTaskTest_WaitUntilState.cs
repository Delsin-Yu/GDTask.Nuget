using System;
using System.Threading;
using System.Threading.Tasks;
using GDTaskTesting;
using Godot;

namespace GodotTask.Tests;

/// <summary>
/// The state overloads exist so a caller can pass its arguments explicitly instead of capturing them in a
/// closure. They share the promise shape of the <see cref="Func{bool}"/> overloads, including canceling the
/// wait when the state is a <see cref="GodotObject"/> that has been freed.
/// </summary>
[TestSuite]
public class GDTaskTest_WaitUntilState
{
    [TestCase, RequireGodotRuntime]
    public static async Task WaitUntil_State_WaitsUntilPredicateTurnsTrue()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var state = new WaitState();
        var task = GDTask.WaitUntil(state, static s => s.IsReady, playerLoop).AsTask();

        playerLoop.Tick();
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        state.IsReady = true;
        playerLoop.Tick();

        await task;
        Assertions.AssertThat(state.IsReady).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitWhile_State_WaitsUntilPredicateTurnsFalse()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var state = new WaitState { IsReady = true };
        var task = GDTask.WaitWhile(state, static s => s.IsReady, playerLoop).AsTask();

        playerLoop.Tick();
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        state.IsReady = false;
        playerLoop.Tick();

        await task;
        Assertions.AssertThat(state.IsReady).IsFalse();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitUntil_State_DefaultTimingFinishes()
    {
        await Constants.WaitForTaskReadyAsync();
        using var source = new CancellationTokenSource();
        var state = new WaitState();
        Constants.Delay().ContinueWith(() => state.IsReady = true).Forget();

        // The shape the feature is for: a static predicate plus the state, no closure over the caller's locals.
        await GDTask.WaitUntil(state, static s => s.IsReady, cancellationToken: source.Token);

        Assertions.AssertThat(state.IsReady).IsTrue();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitWhile_State_DefaultTimingFinishes()
    {
        await Constants.WaitForTaskReadyAsync();
        using var source = new CancellationTokenSource();
        var state = new WaitState { IsReady = true };
        Constants.Delay().ContinueWith(() => state.IsReady = false).Forget();

        await GDTask.WaitWhile(state, static s => s.IsReady, cancellationToken: source.Token);

        Assertions.AssertThat(state.IsReady).IsFalse();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitUntil_State_GodotObjectFreed_Cancels()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var state = new GodotObject();
        var task = GDTask.WaitUntil(state, static _ => false, playerLoop).AsTask();

        playerLoop.Tick();
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        state.Free();
        playerLoop.Tick();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await task,
            "waiting on a freed GodotObject state should be canceled"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitWhile_State_GodotObjectFreed_Cancels()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var state = new GodotObject();
        var task = GDTask.WaitWhile(state, static _ => true, playerLoop).AsTask();

        playerLoop.Tick();
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        state.Free();
        playerLoop.Tick();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await task,
            "waiting while a freed GodotObject state should be canceled"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitUntil_State_GodotObjectValid_StillCompletes()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var state = new GodotObject();
        var task = GDTask.WaitUntil(state, static s => GodotObject.IsInstanceValid(s), playerLoop).AsTask();

        playerLoop.Tick();
        await task;

        state.Free();
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitUntil_State_NonGodotObjectStateNeverCancels()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var state = new WaitState();
        var task = GDTask.WaitUntil(state, static s => s.IsReady, playerLoop).AsTask();

        // Nothing but the predicate (or the token) can end a wait over a plain state.
        playerLoop.Tick();
        playerLoop.Tick();
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        state.IsReady = true;
        playerLoop.Tick();
        await task;
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitUntil_State_PredicateThrows_FaultsTheWait()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var state = new WaitState();
        var task = GDTask.WaitUntil(state, static _ => throw new ExpectedException(), playerLoop).AsTask();

        playerLoop.Tick();

        await Check.ThrowsAsync<ExpectedException>(
            async () => await task,
            "a throwing predicate should fault the wait instead of bubbling out of the player loop"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitUntil_State_CanceledToken_Cancels()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var state = new WaitState();

        var preCanceled = GDTask.WaitUntil(state, static s => s.IsReady, playerLoop, Constants.CreateCanceledToken()).AsTask();
        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await preCanceled,
            "a pre canceled token should cancel the wait before it ever runs"
        );

        using var source = new CancellationTokenSource();
        var task = GDTask.WaitUntil(state, static s => s.IsReady, playerLoop, source.Token).AsTask();
        playerLoop.Tick();
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        source.Cancel();
        playerLoop.Tick();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await task,
            "canceling the token should end a wait over a state"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WaitWhile_State_CanceledToken_Cancels()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        var state = new WaitState { IsReady = true };

        var preCanceled = GDTask.WaitWhile(state, static s => s.IsReady, playerLoop, Constants.CreateCanceledToken()).AsTask();
        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await preCanceled,
            "a pre canceled token should cancel the wait before it ever runs"
        );

        using var source = new CancellationTokenSource();
        var task = GDTask.WaitWhile(state, static s => s.IsReady, playerLoop, source.Token).AsTask();
        playerLoop.Tick();
        Assertions.AssertThat(task.IsCompleted).IsFalse();

        source.Cancel();
        playerLoop.Tick();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await task,
            "canceling the token should end a wait while a state"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task StateOverloads_RejectNullPlayerLoop()
    {
        await Constants.WaitForTaskReadyAsync();
        var state = new WaitState();

        Check.Throws<ArgumentNullException>(
            () => GDTask.WaitUntil(state, static s => s.IsReady, (IPlayerLoop)null!),
            "WaitUntil should reject a null player loop"
        );
        Check.Throws<ArgumentNullException>(
            () => GDTask.WaitWhile(state, static s => s.IsReady, (IPlayerLoop)null!),
            "WaitWhile should reject a null player loop"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task GodotObjectState_LambdaArity_PicksTheSameSemantics()
    {
        await Constants.WaitForTaskReadyAsync();

        // A zero parameter lambda still binds to the (GodotObject, Func<bool>) overload, a one parameter lambda
        // binds to the state overload; both have to cancel once the GodotObject has been freed.
        var freed = new GodotObject();
        freed.Free();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await GDTask.WaitUntil(freed, () => true),
            "the target overload should cancel when the target has been freed"
        );
        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await GDTask.WaitUntil(freed, static _ => true),
            "the state overload should cancel when the state has been freed"
        );
        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await GDTask.WaitWhile(freed, () => true),
            "the target overload should cancel when the target has been freed"
        );
        await Check.ThrowsAsync<OperationCanceledException>(
            async () => await GDTask.WaitWhile(freed, static _ => true),
            "the state overload should cancel when the state has been freed"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task ExistingOverloads_KeepTheirResolutionAndBehaviour()
    {
        await Constants.WaitForTaskReadyAsync();
        using var playerLoop = new ManualPlayerLoop();
        using var source = new CancellationTokenSource();
        Func<bool> predicate = () => true;

        // Parameterless lambdas still only match the Func<bool> overloads.
        var untilManual = GDTask.WaitUntil(() => true, playerLoop).AsTask();
        var whileManual = GDTask.WaitWhile(() => false, playerLoop).AsTask();
        playerLoop.Tick();
        playerLoop.Tick();
        await untilManual;
        await whileManual;

        // A Func<bool> plus a token still picks (Func<bool>, CancellationToken) rather than the state overloads.
        await GDTask.WaitUntil(predicate, source.Token);
        await GDTask.WaitWhile(() => false, source.Token);

        // Timing based overloads keep working next to the state overloads.
        await GDTask.WaitUntil(predicate, PlayerLoopTiming.Process, source.Token);
        await GDTask.WaitWhile(() => false, PlayerLoopTiming.Process, source.Token);

        // The target overload still completes for a live GodotObject.
        var live = new GodotObject();
        await GDTask.WaitUntil(live, () => true);
        await GDTask.WaitWhile(live, () => false);
        live.Free();
    }

    private sealed class WaitState
    {
        public bool IsReady { get; set; }
    }
}
