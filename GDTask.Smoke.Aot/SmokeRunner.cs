using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Godot;
using GodotTask;
using Environment = System.Environment;

namespace GDTaskSmoke;

/// <summary>
/// Runs every smoke case in order, writes one line per result to a log file, and drives the process
/// exit code: 0 all green, 1 a case failed, 2 a case hung, 3 the runner itself blew up.
/// The per case watchdog matters: the defect this project exists to catch is an await that never
/// resumes, which without a watchdog would hang the whole run instead of reporting a failure.
/// </summary>
public partial class SmokeRunner : Node
{
    private const int BootstrapTimeoutMs = 15_000;

    private readonly object _logGate = new();
    private readonly List<string> _failures = [];

    private SceneTree _tree = null!;
    private SmokeLog _log = null!;
    private System.Threading.Timer _watchdog = null!;
    private int _armedTimeoutMs;
    private int _mainThreadId;
    private string? _filter;
    private volatile string _currentCase = "<startup>";

    public override void _Ready()
    {
        _tree = GetTree();
        _mainThreadId = Environment.CurrentManagedThreadId;
        SmokeEnv.MainThreadId = _mainThreadId;
        _filter = ReadArgument("--smoke-filter");
        _log = new SmokeLog(ResolveLogPath());
        _watchdog = new System.Threading.Timer(OnWatchdog, null, Timeout.Infinite, Timeout.Infinite);

        Log($"[SMOKE] info log={_log.FilePath}");
        _ = RunAsync();
    }

    public override void _ExitTree()
    {
        _watchdog?.Dispose();
        _log?.Dispose();
    }

    private async GDTask RunAsync()
    {
        var stopwatch = Stopwatch.StartNew();
        var passed = 0;
        var failed = 0;
        var skipped = 0;
        var exitCode = 0;

        try
        {
            WriteDiagnostics();

            // Bootstrap: the very first GDTask call is what creates the player loop node, so make the
            // "player loop never ticks" failure show up as a hang on <bootstrap> instead of a mystery.
            ArmWatchdog("<bootstrap>", BootstrapTimeoutMs);
            await GDTask.NextFrame();
            await GDTask.Yield();
            DisarmWatchdog();

            LogPlayerLoopState();
            WriteReflectionProbe();

            foreach (var testCase in SmokeCases.All)
            {
                if (_filter is not null && testCase.Name.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    skipped++;
                    continue;
                }

                ArmWatchdog(testCase.Name, testCase.TimeoutMs);
                var caseStopwatch = Stopwatch.StartNew();

                try
                {
                    await testCase.Body();
                    passed++;
                    Log($"[SMOKE] PASS {testCase.Name} ({caseStopwatch.ElapsedMilliseconds}ms)");
                }
                catch (SmokeFailure failure)
                {
                    failed++;
                    _failures.Add($"{testCase.Name}: {failure.Message}");
                    Log($"[SMOKE] FAIL {testCase.Name} ({caseStopwatch.ElapsedMilliseconds}ms): {failure.Message}");
                }
                catch (Exception exception)
                {
                    failed++;
                    _failures.Add($"{testCase.Name}: {exception.GetType().Name}: {exception.Message}");
                    Log($"[SMOKE] FAIL {testCase.Name} ({caseStopwatch.ElapsedMilliseconds}ms): {exception.GetType().Name}: {exception.Message}");
                    Log(exception.ToString());
                }
                finally
                {
                    DisarmWatchdog();
                }
            }
        }
        catch (Exception exception)
        {
            failed++;
            _failures.Add($"<runner>: {exception.GetType().Name}: {exception.Message}");
            Log($"[SMOKE] FAIL <runner>: {exception.GetType().Name}: {exception.Message}");
            Log(exception.ToString());
            exitCode = 3;
        }

        foreach (var failure in _failures) Log($"[SMOKE] FAILED {failure}");

        Log($"[SMOKE] DONE passed={passed} failed={failed} skipped={skipped} elapsedMs={stopwatch.ElapsedMilliseconds}");

        if (failed > 0 && exitCode == 0) exitCode = 1;
        Finish(exitCode);
    }

    private void ArmWatchdog(string caseName, int timeoutMs)
    {
        _currentCase = caseName;
        _armedTimeoutMs = timeoutMs;
        _watchdog.Change(timeoutMs, Timeout.Infinite);
    }

    private void DisarmWatchdog()
    {
        _watchdog.Change(Timeout.Infinite, Timeout.Infinite);
        _currentCase = "<idle>";
    }

    private void OnWatchdog(object? state)
    {
        // Runs on a thread pool thread, so only the log file (never GD.Print) is touched here.
        Log($"[SMOKE] HANG {_currentCase} after {_armedTimeoutMs}ms");
        Environment.Exit(2);
    }

    private void Finish(int exitCode)
    {
        Log($"[SMOKE] info exitCode={exitCode}");

        if (Environment.CurrentManagedThreadId == _mainThreadId) _tree.Quit(exitCode);
        else _tree.CallDeferred(SceneTree.MethodName.Quit, exitCode);
    }

    private void WriteDiagnostics()
    {
        var dynamicCode = RuntimeFeature.IsDynamicCodeSupported;

        Log($"[SMOKE] info aot={!dynamicCode} dynamicCodeSupported={dynamicCode}");
        Log($"[SMOKE] info runtime={RuntimeInformation.FrameworkDescription}");
        Log($"[SMOKE] info dotnet={Environment.Version} rid={RuntimeInformation.RuntimeIdentifier} arch={RuntimeInformation.ProcessArchitecture}");
        Log($"[SMOKE] info os={RuntimeInformation.OSDescription}");
        Log($"[SMOKE] info godot={Engine.GetVersionInfo()["string"]}");
        Log($"[SMOKE] info mainThreadId={_mainThreadId} processorCount={Environment.ProcessorCount}");
        Log($"[SMOKE] info processFrames={Engine.GetProcessFrames()} physicsFrames={Engine.GetPhysicsFrames()}");

        var context = SynchronizationContext.Current;
        Log($"[SMOKE] info synchronizationContext={context?.GetType().FullName ?? "<none>"}");
    }

    private void LogPlayerLoopState()
    {
        var provider = _tree.Root.GetNodeOrNull<Node>("GDTaskPlayerLoopRunner");

        Log($"[SMOKE] info playerLoopNode={(provider is null ? "MISSING" : "present")} children={(provider?.GetChildCount() ?? 0)} childrenRunning={(provider?.GetChildCount() ?? 0) > 0}");
        Log($"[SMOKE] info framesAfterBootstrap processFrames={Engine.GetProcessFrames()} physicsFrames={Engine.GetPhysicsFrames()}");
    }

    // Reflection over the package assembly is the whole point of this probe, so the trimmer warnings
    // it produces are expected and handled by rooting GDTask in the csproj.
    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("Trimming", "IL2075")]
    private void WriteReflectionProbe()
    {
        try
        {
            var assembly = typeof(GDTask).Assembly;

            Log($"[SMOKE] info assembly={assembly.GetName().Name}");

            Type[] types;

            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception)
            {
                var loaded = Array.FindAll(exception.Types, type => type is not null);
                types = Array.ConvertAll(loaded, type => type!);
                Log($"[SMOKE] info GetTypes threw ReflectionTypeLoadException, kept {types.Length} of {exception.Types.Length}");
            }

            Log($"[SMOKE] info exportedTypes={types.Length}");

            foreach (var name in new[]
                     {
                         "GodotTask.PlayerLoopRunnerProvider",
                         "GodotTask.IsolatedGDTaskPlayerLoopRunner",
                         "GodotTask.PlayerLoopProxy",
                     })
            {
                var type = Array.Find(types, candidate => candidate.FullName == name);

                if (type is null) Log($"[SMOKE] info type {name}=MISSING");
                else ProbeType(type);
            }

            // Contrast: a node class compiled inside the Godot project, which the engine binds differently.
            ProbeType(typeof(SmokeRunner));
        }
        catch (Exception exception)
        {
            Log($"[SMOKE] info reflectionProbe=failed {exception.GetType().Name}: {exception.Message}");
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070")]
    [UnconditionalSuppressMessage("Trimming", "IL2075")]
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

            Log($"[SMOKE] info type {name}=present attributes=[{string.Join(",", attributeNames)}] nested=[{string.Join(",", nestedNames)}]");
            Log($"[SMOKE] info type {name} dispatch={Describe(generatedDispatch)} hasMethod={Describe(generatedHasMethod)} physicsProcessOverride={(physicsProcess is null ? "missing" : "present")}");
        }
        catch (Exception exception)
        {
            Log($"[SMOKE] info type {type.FullName}=probeFailed {exception.GetType().Name}: {exception.Message}");
        }

        static string Describe(MethodInfo? method) => method is null ? "missing" : "present";
    }

    private static string ResolveLogPath()
    {
        var custom = ReadArgument("--smoke-log");

        if (!string.IsNullOrEmpty(custom)) return custom;

        return Path.Combine(ProjectSettings.GlobalizePath("user://"), "smoke.log");
    }

    private static string? ReadArgument(string name)
    {
        var prefix = name + "=";

        foreach (var argument in OS.GetCmdlineArgs())
            if (argument.StartsWith(prefix, StringComparison.Ordinal))
                return argument[prefix.Length..];

        foreach (var argument in OS.GetCmdlineUserArgs())
            if (argument.StartsWith(prefix, StringComparison.Ordinal))
                return argument[prefix.Length..];

        return null;
    }

    private void Log(string line)
    {
        try
        {
            lock (_logGate) _log?.WriteLine(line);
        }
        catch
        {
            // A logging failure must never take the run down.
        }

        if (Environment.CurrentManagedThreadId != _mainThreadId) return;

        try { GD.Print(line); }
        catch { }
    }

    /// <summary>
    /// Append only log file, flushed per line, so a hung or crashed process still leaves evidence.
    /// </summary>
    private sealed class SmokeLog : IDisposable
    {
        private readonly StreamWriter _writer;

        public SmokeLog(string path)
        {
            var directory = System.IO.Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            _writer = new StreamWriter(new FileStream(path, FileMode.Create, System.IO.FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false)) { AutoFlush = true };
            FilePath = path;
        }

        public string FilePath { get; }

        public void WriteLine(string line)
        {
            try { _writer.WriteLine(line); }
            catch { }
        }

        public void Dispose()
        {
            try { _writer.Dispose(); }
            catch { }
        }
    }
}
