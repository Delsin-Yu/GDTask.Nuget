using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace GDTaskTests.Runner;

/// <summary>
/// Talks to an engine process: lists cases and runs a batch.
/// The suite only ever runs inside the engine, so every .NET test entry point has to become a bridge like this.
/// </summary>
internal sealed partial class GodotEngine(RunnerOptions options)
{
    private const string ListPrefix = "[TEST] LIST ";

    [GeneratedRegex(@"^\[TEST\] PASS (?<name>\S+) \((?<milliseconds>\d+)ms\)$")]
    private static partial Regex PassPattern { get; }

    [GeneratedRegex(@"^\[TEST\] FAIL (?<name>\S+) \((?<milliseconds>\d+)ms\): (?<message>.*)$")]
    private static partial Regex FailPattern { get; }

    [GeneratedRegex(@"^\[TEST\] HANG (?<name>\S+) after (?<milliseconds>\d+)ms$")]
    private static partial Regex HangPattern { get; }

    [GeneratedRegex(@"\baot=(?<value>true|false)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AotPattern { get; }

    public async Task<IReadOnlyList<string>> ListCasesAsync(EngineEndpoint endpoint, CancellationToken cancellationToken)
    {
        var run = await ExecuteAsync(endpoint, "--test-list", null, cancellationToken);

        return run.Lines
            .Where(line => line.StartsWith(ListPrefix, StringComparison.Ordinal))
            .Select(line => line[ListPrefix.Length..].Trim())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<EngineRun> RunAsync(EngineEndpoint endpoint, IReadOnlyList<string> caseNames, CancellationToken cancellationToken)
    {
        var run = await ExecuteAsync(endpoint, null, caseNames, cancellationToken);
        var results = new Dictionary<string, CaseResult>(StringComparer.Ordinal);

        foreach (var line in run.Lines)
        {
            var pass = PassPattern.Match(line);

            if (pass.Success)
            {
                results[pass.Groups["name"].Value] = new CaseResult(true, $"passed in {pass.Groups["milliseconds"].Value}ms", TimeSpan.FromMilliseconds(double.Parse(pass.Groups["milliseconds"].Value)));
                continue;
            }

            var fail = FailPattern.Match(line);

            if (fail.Success)
            {
                results[fail.Groups["name"].Value] = new CaseResult(false, fail.Groups["message"].Value, TimeSpan.FromMilliseconds(double.Parse(fail.Groups["milliseconds"].Value)));
                continue;
            }

            var hang = HangPattern.Match(line);

            if (hang.Success) results[hang.Groups["name"].Value] = new CaseResult(false, $"hung and was killed after {hang.Groups["milliseconds"].Value}ms", TimeSpan.FromMilliseconds(double.Parse(hang.Groups["milliseconds"].Value)));
        }

        return new EngineRun(run.ExitCode, results, run.Lines, run.LogPath, ReadNativeFlag(run.Lines));
    }

    /// <summary>
    /// Reads the harness' own report of whether it is running as native code, so a JIT export cannot pass as AOT.
    /// </summary>
    public static bool? ReadNativeFlag(string[] lines)
    {
        foreach (var line in lines)
        {
            var match = AotPattern.Match(line);

            if (match.Success) return string.Equals(match.Groups["value"].Value, "true", StringComparison.OrdinalIgnoreCase);
        }

        return null;
    }

    public static ProcessStartInfo CreateStartInfo(string executable) => new(executable)
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true,
    };

    private async Task<ProcessRun> ExecuteAsync(EngineEndpoint endpoint, string? extraFlag, IReadOnlyList<string>? include, CancellationToken cancellationToken)
    {
        var logPath = Path.Combine(Path.GetTempPath(), "gdtask-engine-" + Guid.NewGuid().ToString("N") + ".log");

        var startInfo = CreateStartInfo(endpoint.Executable);

        startInfo.ArgumentList.Add("--headless");

        if (endpoint.ProjectPath is not null)
        {
            startInfo.ArgumentList.Add("--path");
            startInfo.ArgumentList.Add(endpoint.ProjectPath);
        }

        startInfo.ArgumentList.Add("--");
        startInfo.ArgumentList.Add("--test-log=" + logPath);

        if (extraFlag is not null) startInfo.ArgumentList.Add(extraFlag);
        if (include is not null) startInfo.ArgumentList.Add("--test-include=" + string.Join("|", include));
        if (options.MaxFps is { } maxFps) startInfo.ArgumentList.Add("--test-max-fps=" + maxFps);

        using var process = new Process { StartInfo = startInfo };

        process.Start();

        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));

        int exitCode;

        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            exitCode = process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); }
            catch { }

            throw new TimeoutException($"the engine did not finish within {options.TimeoutSeconds}s");
        }

        var lines = File.Exists(logPath) ? await File.ReadAllLinesAsync(logPath, cancellationToken).ConfigureAwait(false) : [];

        if (lines.Length == 0)
        {
            var output = (await stdout.ConfigureAwait(false)) + (await stderr.ConfigureAwait(false));
            lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }

        return new ProcessRun(exitCode, lines, logPath);
    }

    internal sealed record ProcessRun(int ExitCode, string[] Lines, string LogPath);
}

/// <summary>
/// Produces the native binary the AOT backend runs. Exporting lives here rather than in a script so that a plain
/// `dotnet test` covers both runtimes without a separate step.
/// </summary>
internal sealed class GodotExporter(RunnerOptions options)
{
    /// <summary>
    /// Exports the project and returns null on success, or the engine's own explanation on failure.
    /// </summary>
    public async Task<string?> ExportAsync(CancellationToken cancellationToken)
    {
        var binary = options.ExportedBinaryPath;

        // A leftover binary from an earlier export would make a failed export look successful.
        TryDelete(binary);

        var directory = Path.GetDirectoryName(binary);

        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var startInfo = GodotEngine.CreateStartInfo(options.RequireEditor());

        startInfo.ArgumentList.Add("--headless");
        startInfo.ArgumentList.Add("--path");
        startInfo.ArgumentList.Add(options.ProjectPath);
        startInfo.ArgumentList.Add("--export-release");
        startInfo.ArgumentList.Add(options.ExportPreset);
        startInfo.ArgumentList.Add(binary);

        using var process = new Process { StartInfo = startInfo };

        var output = new StringBuilder();
        var completed = false;

        process.OutputDataReceived += (_, args) =>
        {
            if (args.Data is null) return;

            lock (output) output.AppendLine(args.Data);

            if (args.Data.Contains("savepack", StringComparison.OrdinalIgnoreCase) && args.Data.Contains("DONE", StringComparison.Ordinal))
                completed = true;
        };

        process.ErrorDataReceived += (_, args) =>
        {
            if (args.Data is null) return;

            lock (output) output.AppendLine(args.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        // The editor occasionally writes the binary and then never exits. Treat the last export step as the end and
        // stop the process, instead of waiting for an exit that may never come.
        var startedAt = DateTime.UtcNow;
        var killed = false;

        while (!process.HasExited)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                Kill(process);
                return "the export was cancelled";
            }

            if (completed && SafeLength(binary) > 0)
            {
                Kill(process);
                killed = true;
                break;
            }

            if ((DateTime.UtcNow - startedAt).TotalSeconds > options.TimeoutSeconds)
            {
                Kill(process);
                return $"the export did not finish within {options.TimeoutSeconds}s";
            }

            await Task.Delay(250, CancellationToken.None).ConfigureAwait(false);
        }

        string log;

        lock (output) log = output.ToString();

        if (SafeLength(binary) > 0) return null;

        var reason = killed ? "the editor stopped responding and was ended" : "the export failed";

        return $"{reason} and produced no binary at {binary}. Check that the export template for this editor version is installed (Editor, Manage Export Templates) and that the preset '{options.ExportPreset}' exists.{Environment.NewLine}{log.Trim()}";
    }

    private static long SafeLength(string path)
    {
        try { return File.Exists(path) ? new FileInfo(path).Length : 0; }
        catch { return 0; }
    }

    private static void Kill(Process process)
    {
        try { process.Kill(true); }
        catch { }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // A locked file will fail the export anyway; nothing useful to do here.
        }
    }
}

internal sealed record CaseResult(bool Passed, string Message, TimeSpan Duration);

internal sealed record EngineRun(int ExitCode, IReadOnlyDictionary<string, CaseResult> Results, string[] Lines, string LogPath, bool? IsNative)
{
    public string Tail => string.Join(Environment.NewLine, Lines.TakeLast(20));
}
