using System;
using Godot;
using GDTaskTesting;
using Environment = System.Environment;

namespace GodotTask.Tests;

/// <summary>
/// The test project's entry point: discovers every [TestCase] method in this assembly, runs them on the
/// main thread, and drives the process exit code.
/// </summary>
public partial class TestEntry : Node
{
    private TestHost? _host;

    public override void _Ready()
    {
        TestEnv.MainThreadId = Environment.CurrentManagedThreadId;

        _host = new TestHost(this, "GDTask.Tests", "TEST");
        _host.StartDiscovering(typeof(TestEntry), 30_000);
    }

    public override void _ExitTree() => _host?.Dispose();
}
