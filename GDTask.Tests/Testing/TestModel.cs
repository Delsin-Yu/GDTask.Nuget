using System;
using System.Threading.Tasks;
using GodotTask;

namespace GDTaskTesting;

/// <summary>
/// Marks a class that contains test cases. Kept so existing test classes need no edit; the generator keys off
/// <see cref="TestCaseAttribute" /> alone.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class TestSuiteAttribute : Attribute;

/// <summary>
/// Marks a test case method. The method must be public, static, parameterless, and return
/// <see cref="System.Threading.Tasks.Task" /> or <see cref="GDTask" />.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestCaseAttribute : Attribute;

/// <summary>
/// Historical marker from the previous test framework. Every case runs inside the engine, so nothing is skipped.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class RequireGodotRuntimeAttribute : Attribute;

/// <summary>
/// The failure carrier. Any instance escaping a case body marks that case red and lets the run continue.
/// </summary>
internal sealed class TestFailedException(string message) : Exception(message);

/// <summary>
/// One registered case. Instances are produced at compile time by GDTask.Testing.Generator, never discovered
/// reflectively, so a native AOT build cannot silently run fewer cases than exist.
/// </summary>
internal sealed record TestCaseInfo(string Name, Func<Task> Body, int TimeoutMs = 0)
{
    /// <summary>
    /// Registers a case whose body is a <see cref="GDTask" /> instead of a <see cref="Task" />.
    /// </summary>
    public static TestCaseInfo FromGDTask(string name, Func<GDTask> body, int timeoutMs = 0) => new(name, async () => await body(), timeoutMs);

    /// <summary>
    /// Registers a synchronous case.
    /// </summary>
    public static TestCaseInfo FromAction(string name, Action body, int timeoutMs = 0) => new(name, () =>
    {
        body();
        return Task.CompletedTask;
    }, timeoutMs);
}

/// <summary>
/// Facts about the host process that cases need, captured once on the main thread.
/// </summary>
internal static class TestEnv
{
    public static int MainThreadId { get; set; } = -1;

    public static bool IsMainThread => Environment.CurrentManagedThreadId == MainThreadId;
}
