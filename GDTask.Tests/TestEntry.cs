using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using GDTaskTesting;
using GDTaskTesting.Generated;
using GodotTask;
using Environment = System.Environment;

namespace GodotTask.Tests;

/// <summary>
/// The test project's entry point: runs the compile time generated case registry on the main thread and
/// drives the process exit code. The registry is written by GDTask.Testing.Generator, so nothing here depends
/// on reflection surviving Native AOT.
/// </summary>
public partial class TestEntry : Node
{
    private TestHost? _host;

    public override void _Ready()
    {
        TestEnv.MainThreadId = Environment.CurrentManagedThreadId;

        _host = new TestHost(this, "GDTask.Tests", "TEST") { BeforeRun = WriteDiagnostics };
        _host.Start(GeneratedTestCases.All, 30_000);
    }

    public override void _ExitTree() => _host?.Dispose();

    /// <summary>
    /// The diagnostics the AOT smoke project used to print, kept because they are exactly what identifies a
    /// broken native build: whether the binary is truly native, whether the engine still binds this assembly's
    /// script classes, and whether the player loop node exists.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("Trimming", "IL2075")]
    [UnconditionalSuppressMessage("Trimming", "IL2070")]
    private void WriteDiagnostics()
    {
        Log($"aot={!RuntimeFeature.IsDynamicCodeSupported} runtime={Environment.Version} registry={GeneratedTestCases.Count}");

        var provider = GetTree().Root.GetNodeOrNull<Node>("GDTaskPlayerLoopRunner");
        Log($"playerLoopNode={(provider is null ? "MISSING" : "present")} children={provider?.GetChildCount() ?? 0}");

        ProbeType(typeof(TestEntry), "testEntry");
        ProbeType(typeof(GDTask).Assembly, "GodotTask.PlayerLoopRunnerProvider", "playerLoopProvider");
        ProbeType(typeof(GDTask).Assembly, "GodotTask.IsolatedGDTaskPlayerLoopRunner", "isolatedLoopRunner");
    }

    private void ProbeType(Type type, string label)
    {
        try
        {
            var attributes = Array.ConvertAll(type.GetCustomAttributes(false), attribute => attribute.GetType().Name);
            var dispatch = type.GetMethod("InvokeGodotClassMethod", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var physicsProcess = type.GetMethod("_PhysicsProcess", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);

            Log($"{label}=present attributes=[{string.Join(",", attributes)}] dispatch={(dispatch is null ? "missing" : "present")} physicsProcessOverride={(physicsProcess is null ? "missing" : "present")}");
        }
        catch (Exception exception)
        {
            Log($"{label}=probeFailed {exception.GetType().Name}: {exception.Message}");
        }
    }

    private void ProbeType(Assembly assembly, string typeName, string label)
    {
        try
        {
            var type = Array.Find(assembly.GetTypes(), candidate => candidate.FullName == typeName);

            if (type is null) Log($"{label}=MISSING");
            else ProbeType(type, label);
        }
        catch (Exception exception)
        {
            Log($"{label}=probeFailed {exception.GetType().Name}: {exception.Message}");
        }
    }

    private void Log(string message) => _host?.Log($"[TEST] info {message}");
}
