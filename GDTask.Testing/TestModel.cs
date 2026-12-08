using System;
using GodotTask;

namespace GDTaskTesting;

/// <summary>
/// Marks a class that contains test cases. Kept so existing test classes need no edit; discovery keys off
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
/// One explicitly registered case, used by the AOT smoke project where reflection discovery would be the
/// first thing to break.
/// </summary>
internal sealed record TestCaseInfo(string Name, Func<GDTask> Body, int TimeoutMs = 0);

/// <summary>
/// Facts about the host process that cases need, captured once on the main thread.
/// </summary>
internal static class TestEnv
{
    public static int MainThreadId { get; set; } = -1;

    public static bool IsMainThread => Environment.CurrentManagedThreadId == MainThreadId;
}
