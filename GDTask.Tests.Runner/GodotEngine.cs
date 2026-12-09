using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace GDTaskTests.Runner;

/// <summary>
/// Drives the Godot process: lists cases, runs a selected batch, and parses the harness log into results.
/// The suite only ever runs inside the engine, so every .NET test entry point has to become a bridge like this.
/// </summary>
internal sealed partial class GodotEngine(EngineOptions options)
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

    private readonly EngineOptions _options = options;

    public async Task<IReadOnlyList<string>> ListCasesAsync(CancellationToken cancellationToken)
    {
        var run = await ExecuteAsync("--test-list", null, cancellationToken);

        return run.Lines
            .Where(line => line.StartsWith(ListPrefix, StringComparison.Ordinal))
            .Select(line => line[ListPrefix.Length..].Trim())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<EngineRun> RunAsync(IReadOnlyList<string> caseNames, CancellationToken cancellationToken)
    {
        var run = await ExecuteAsync(null, caseNames, cancellationToken);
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
    private static bool? ReadNativeFlag(string[] lines)
    {
        foreach (var line in lines)
        {
            var match = AotPattern.Match(line);

            if (match.Success) return string.Equals(match.Groups["value"].Value, "true", StringComparison.OrdinalIgnoreCase);
        }

        return null;
    }

    private async Task<ProcessRun> ExecuteAsync(string? extraFlag, IReadOnlyList<string>? include, CancellationToken cancellationToken)
    {
        var logPath = Path.Combine(Path.GetTempPath(), "gdtask-engine-" + Guid.NewGuid().ToString("N") + ".log");

        var startInfo = new ProcessStartInfo(_options.Executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        startInfo.ArgumentList.Add("--headless");

        if (_options.ProjectPath is not null)
        {
            startInfo.ArgumentList.Add("--path");
            startInfo.ArgumentList.Add(_options.ProjectPath);
        }

        startInfo.ArgumentList.Add("--");
        startInfo.ArgumentList.Add("--test-log=" + logPath);

        if (extraFlag is not null) startInfo.ArgumentList.Add(extraFlag);
        if (include is not null) startInfo.ArgumentList.Add("--test-include=" + string.Join("|", include));
        if (_options.MaxFps is { } maxFps) startInfo.ArgumentList.Add("--test-max-fps=" + maxFps);

        using var process = new Process { StartInfo = startInfo };

        process.Start();

        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));

        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); }
            catch { }

            throw new TimeoutException($"the engine did not finish within {_options.TimeoutSeconds}s");
        }

        var exitCode = process.ExitCode;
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

internal sealed record CaseResult(bool Passed, string Message, TimeSpan Duration);

internal sealed record EngineRun(int ExitCode, IReadOnlyDictionary<string, CaseResult> Results, string[] Lines, string LogPath, bool? IsNative)
{
    public string Tail => string.Join(Environment.NewLine, Lines.TakeLast(20));
}
