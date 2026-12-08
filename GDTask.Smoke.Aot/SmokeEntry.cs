using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Godot;
using GDTaskTesting;
using GodotTask;
using Environment = System.Environment;

namespace GDTaskSmoke;

/// <summary>
/// The AOT smoke entry point. Cases are registered explicitly and the reflection probe runs before them,
/// because under Native AOT reflection is exactly what may be missing.
/// </summary>
public partial class SmokeEntry : Node
{
    private TestHost? _host;

    public override void _Ready()
    {
        TestEnv.MainThreadId = Environment.CurrentManagedThreadId;

        _host = new TestHost(this, "GDTask.Smoke.Aot", "SMOKE") { BeforeRun = WriteDiagnostics };
        _host.Start(SmokeCases.All, 5000);
    }

    public override void _ExitTree() => _host?.Dispose();

    // Reflection over the package assembly is the whole point of this probe, so the trimmer warnings it
    // produces are expected and handled by rooting GDTask in the csproj.
    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("Trimming", "IL2075")]
    [UnconditionalSuppressMessage("Trimming", "IL2070")]
    private void WriteDiagnostics()
    {
        Log($"processFrames={Engine.GetProcessFrames()} physicsFrames={Engine.GetPhysicsFrames()}");
        Log($"synchronizationContext={SynchronizationContext.Current?.GetType().FullName ?? "<none>"}");

        var provider = GetTree().Root.GetNodeOrNull<Node>("GDTaskPlayerLoopRunner");
        Log($"playerLoopNode={(provider is null ? "MISSING" : "present")} children={provider?.GetChildCount() ?? 0}");

        try
        {
            var assembly = typeof(GDTask).Assembly;

            Log($"assembly={assembly.GetName().Name}");

            Type[] types;

            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception)
            {
                var loaded = Array.FindAll(exception.Types, type => type is not null);
                types = Array.ConvertAll(loaded, type => type!);
                Log($"GetTypes threw ReflectionTypeLoadException, kept {types.Length} of {exception.Types.Length}");
            }

            Log($"exportedTypes={types.Length}");

            foreach (var name in new[] { "GodotTask.PlayerLoopRunnerProvider", "GodotTask.IsolatedGDTaskPlayerLoopRunner", "GodotTask.PlayerLoopProxy" })
            {
                var type = Array.Find(types, candidate => candidate.FullName == name);

                if (type is null) Log($"type {name}=MISSING");
                else ProbeType(type);
            }

            // Contrast: a node class compiled inside the Godot project, which the engine binds differently.
            ProbeType(typeof(SmokeEntry));
        }
        catch (Exception exception)
        {
            Log($"reflectionProbe=failed {exception.GetType().Name}: {exception.Message}");
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070")]
    private void ProbeType(Type type)
    {
        try
        {
            var name = type.FullName ?? type.Name;
            var attributes = type.GetCustomAttributes(false);
            var attributeNames = Array.ConvertAll(attributes, attribute => attribute.GetType().Name);
            var nested = type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
            var nestedNames = Array.ConvertAll(nested, candidate => candidate.Name);
            var generatedDispatch = type.GetMethod("InvokeGodotClassMethod", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var generatedHasMethod = type.GetMethod("HasGodotClassMethod", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var physicsProcess = type.GetMethod("_PhysicsProcess", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);

            Log($"type {name}=present attributes=[{string.Join(",", attributeNames)}] nested=[{string.Join(",", nestedNames)}]");
            Log($"type {name} dispatch={Describe(generatedDispatch)} hasMethod={Describe(generatedHasMethod)} physicsProcessOverride={Describe(physicsProcess)}");
        }
        catch (Exception exception)
        {
            Log($"type {type.FullName}=probeFailed {exception.GetType().Name}: {exception.Message}");
        }

        static string Describe(MethodInfo? method) => method is null ? "missing" : "present";
    }

    private void Log(string message) => _host?.Log($"[SMOKE] info {message}");
}
