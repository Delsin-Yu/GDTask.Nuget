using System;
using GodotTask;

namespace GDTaskSmoke;

/// <summary>
/// One smoke case: a name, a body, and how long the watchdog waits before declaring a hang.
/// </summary>
internal sealed record SmokeCase(string Name, Func<GDTask> Body, int TimeoutMs = 5000);

/// <summary>
/// The explicit case registry. Deliberately not reflection based: in a native AOT build reflection
/// discovery is the first thing that silently returns zero cases, which would report a green run.
/// </summary>
internal static class SmokeCases
{
    public static readonly SmokeCase[] All =
    [
        .. PlayerLoopCases.All,
        .. DelayCases.All,
        .. WhenCases.All,
        .. CancellationCases.All,
        .. ThreadingCases.All,
        .. FactoryCases.All,
    ];
}

/// <summary>
/// Facts about the host process that cases need, captured once on the main thread.
/// </summary>
internal static class SmokeEnv
{
    public static int MainThreadId { get; set; } = -1;

    public static bool IsMainThread => Environment.CurrentManagedThreadId == MainThreadId;
}

/// <summary>
/// The failure carrier. Any SmokeFailure escaping a case body marks that case red and lets the run continue.
/// </summary>
internal sealed class SmokeFailure(string message) : Exception(message);
