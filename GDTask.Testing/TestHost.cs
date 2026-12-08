using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using GodotTask;
using Environment = System.Environment;

namespace GDTaskTesting;

/// <summary>
/// The engine side test host: runs cases in order, writes one line per result to a log file, and drives the
/// process exit code (0 all green, 1 a case failed, 2 a case hung, 3 the host itself threw).
/// <para>
/// Each case gets its own watchdog: the defect this exists to catch is an await that never resumes, which
/// without a watchdog would hang the run instead of reporting a failure.
/// </para>
/// </summary>
internal sealed class TestHost : IDisposable
{
    private const int BootstrapTimeoutMs = 15_000;

    private readonly object _logGate = new();
    private readonly List<string> _failures = [];

    private readonly Node _owner;
    private readonly string _label;
    private readonly string _tag;

    private SceneTree? _tree;
    private TestLog? _log;
    private System.Threading.Timer? _watchdog;
    private int _armedTimeoutMs;
    private int _limit;
    private int _mainThreadId;
    private string? _filter;
    private bool _finished;
    private volatile string _currentCase = "<startup>";

    public TestHost(Node owner, string label, string tag)
    {
        _owner = owner;
        _label = label;
        _tag = tag;
    }

    /// <summary>
    /// Hook for project specific diagnostics, invoked once after the bootstrap and before the first case.
    /// </summary>
    public Action? BeforeRun { get; set; }

    /// <summary>
    /// Runs the given cases. Used by the AOT smoke project, which must not depend on reflection discovery.
    /// </summary>
    public void Start(TestCaseInfo[] cases, int defaultTimeoutMs)
    {
        var entries = new List<CaseEntry>(cases.Length);

        foreach (var testCase in cases) entries.Add(new CaseEntry(testCase.Name, AsTask(testCase.Body), testCase.TimeoutMs > 0 ? testCase.TimeoutMs : defaultTimeoutMs));

        Begin(entries);
    }

    /// <summary>
    /// Runs every method marked with <see cref="TestCaseAttribute" /> in the assembly that declares
    /// <paramref name="anchor" />, ordered by type then method name so runs are reproducible.
    /// </summary>
    public void StartDiscovering(Type anchor, int defaultTimeoutMs)
    {
        Begin(Discover(anchor, defaultTimeoutMs));
    }

    public void Log(string line)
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

    public void Dispose()
    {
        // The unobserved exception handler stays subscribed on purpose: finalizers can run during process
        // shutdown, long after this host is gone, and with no subscriber the library falls back to
        // GD.PushError, a native call that corrupts the process once GodotSharp has been torn down.
        _watchdog?.Dispose();
        _watchdog = null;
        _log?.Dispose();
        _log = null;
    }

    private void Begin(List<CaseEntry> entries)
    {
        _tree = _owner.GetTree();
        _mainThreadId = Environment.CurrentManagedThreadId;
        _filter = ReadArgument("--test-filter=") ?? ReadArgument("--smoke-filter=");
        _limit = ReadIntArgument("--test-limit=") ?? int.MaxValue;
        var maxFps = ReadIntArgument("--test-max-fps=");
        if (maxFps is > 0) Engine.MaxFps = maxFps.Value;
        _log = new TestLog(ReadArgument("--test-log=") ?? ReadArgument("--smoke-log=") ?? Path.Combine(ProjectSettings.GlobalizePath("user://"), _label + ".log"));
        _watchdog = new System.Threading.Timer(OnWatchdog, null, Timeout.Infinite, Timeout.Infinite);

        // Unobserved GDTask exceptions are reported through GD.PushError, a native call, and the finalizers
        // that raise them run on the finalizer thread. Letting that fire during engine shutdown corrupts the
        // process on exit, so the host takes the event over and records it in the log instead.
        GDTaskExceptionHandler.UnobservedTaskException += OnUnobservedTaskException;

        Log($"[{_tag}] info log={_log.FilePath}");
        Log($"[{_tag}] info label={_label} backend={RuntimeInformation.FrameworkDescription} aot={!RuntimeFeature.IsDynamicCodeSupported} mainThreadId={_mainThreadId} maxFps={Engine.MaxFps}");

        _ = RunAsync(entries);
    }

    private async Task RunAsync(List<CaseEntry> entries)
    {
        var stopwatch = Stopwatch.StartNew();
        var passed = 0;
        var failed = 0;
        var skipped = 0;
        var exitCode = 0;

        try
        {
            // Bootstrap: the first GDTask call is what creates the player loop node, so a dead player loop
            // shows up as a hang on <bootstrap> instead of a mystery on the first real case.
            ArmWatchdog("<bootstrap>", BootstrapTimeoutMs);
            await GDTask.NextFrame();
            await GDTask.Yield();
            DisarmWatchdog();

            try { BeforeRun?.Invoke(); }
            catch (Exception exception) { Log($"[{_tag}] info diagnostics=failed {exception.GetType().Name}: {exception.Message}"); }

            Log($"[{_tag}] info cases={entries.Count} filter={_filter ?? "<none>"} limit={(_limit == int.MaxValue ? "<none>" : _limit.ToString())}");

            var executed = 0;

            foreach (var entry in entries)
            {
                if (_filter is not null && entry.Name.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    skipped++;
                    continue;
                }

                if (executed >= _limit) break;

                executed++;

                ArmWatchdog(entry.Name, entry.TimeoutMs);
                var caseStopwatch = Stopwatch.StartNew();

                try
                {
                    await entry.Body();
                    passed++;
                    Log($"[{_tag}] PASS {entry.Name} ({caseStopwatch.ElapsedMilliseconds}ms)");
                }
                catch (TestFailedException failure)
                {
                    failed++;
                    _failures.Add($"{entry.Name}: {failure.Message}");
                    Log($"[{_tag}] FAIL {entry.Name} ({caseStopwatch.ElapsedMilliseconds}ms): {failure.Message}");
                }
                catch (Exception exception)
                {
                    failed++;
                    _failures.Add($"{entry.Name}: {exception.GetType().Name}: {exception.Message}");
                    Log($"[{_tag}] FAIL {entry.Name} ({caseStopwatch.ElapsedMilliseconds}ms): {exception.GetType().Name}: {exception.Message}");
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
            _failures.Add($"<host>: {exception.GetType().Name}: {exception.Message}");
            Log($"[{_tag}] FAIL <host>: {exception.GetType().Name}: {exception.Message}");
            Log(exception.ToString());
            exitCode = 3;
        }

        foreach (var failure in _failures) Log($"[{_tag}] FAILED {failure}");

        Log($"[{_tag}] DONE passed={passed} failed={failed} skipped={skipped} elapsedMs={stopwatch.ElapsedMilliseconds}");

        if (failed > 0 && exitCode == 0) exitCode = 1;
        Finish(exitCode);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("Trimming", "IL2075")]
    private static List<CaseEntry> Discover(Type anchor, int timeoutMs)
    {
        var entries = new List<CaseEntry>();

        foreach (var type in anchor.Assembly.GetTypes().OrderBy(candidate => candidate.FullName, StringComparer.Ordinal))
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly).OrderBy(candidate => candidate.Name, StringComparer.Ordinal))
        {
            if (!method.IsDefined(typeof(TestCaseAttribute), false)) continue;
            if (method.GetParameters().Length != 0) continue;

            var target = method;
            entries.Add(new CaseEntry($"{type.Name}.{method.Name}", () => InvokeAsync(target), timeoutMs));
        }

        return entries;
    }

    private static async Task InvokeAsync(MethodInfo method)
    {
        object? result;

        try { result = method.Invoke(null, null); }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            return;
        }

        switch (result)
        {
            case Task task: await task; break;
            case GDTask gdTask: await gdTask; break;
        }
    }

    private static Func<Task> AsTask(Func<GDTask> body) => async () => await body();

    private void ArmWatchdog(string caseName, int timeoutMs)
    {
        _currentCase = caseName;
        _armedTimeoutMs = timeoutMs;
        _watchdog?.Change(timeoutMs, Timeout.Infinite);
    }

    private void DisarmWatchdog()
    {
        _watchdog?.Change(Timeout.Infinite, Timeout.Infinite);
        _currentCase = "<idle>";
    }

    private void OnWatchdog(object? state)
    {
        // Runs on a thread pool thread, so only the log file (never GD.Print) is touched here.
        Log($"[{_tag}] HANG {_currentCase} after {_armedTimeoutMs}ms");
        Environment.Exit(2);
    }

    private void OnUnobservedTaskException(Exception exception) => Log($"[{_tag}] warn unobservedException={exception.GetType().Name}: {exception.Message}");

    private void Finish(int exitCode)
    {
        if (_finished) return;

        _finished = true;
        Log($"[{_tag}] info exitCode={exitCode}");

        // Deliberately SceneTree.Quit and not Environment.Exit: the engine gets a chance to shut down.
        if (_tree is not null)
        {
            if (Environment.CurrentManagedThreadId == _mainThreadId) _tree.Quit(exitCode);
            else _tree.CallDeferred(SceneTree.MethodName.Quit, exitCode);
        }
    }

    private static int? ReadIntArgument(string prefix) => int.TryParse(ReadArgument(prefix), out var value) ? value : null;

    private static string? ReadArgument(string prefix)
    {
        foreach (var argument in OS.GetCmdlineArgs())
            if (argument.StartsWith(prefix, StringComparison.Ordinal))
                return argument[prefix.Length..];

        foreach (var argument in OS.GetCmdlineUserArgs())
            if (argument.StartsWith(prefix, StringComparison.Ordinal))
                return argument[prefix.Length..];

        return null;
    }

    private sealed record CaseEntry(string Name, Func<Task> Body, int TimeoutMs);

    /// <summary>
    /// Append only log file, flushed per line, so a hung or crashed process still leaves evidence.
    /// </summary>
    private sealed class TestLog : IDisposable
    {
        private readonly StreamWriter _writer;

        public TestLog(string path)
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
