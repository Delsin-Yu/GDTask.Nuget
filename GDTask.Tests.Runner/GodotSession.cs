using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GDTaskTests.Runner;

/// <summary>
/// The single place that knows how to reach the engine, shared by the framework and the filter provider so the
/// case list and the export are produced once per run.
/// </summary>
internal sealed class GodotSession
{
    private readonly GodotEngine _engine;
    private readonly GodotExporter _exporter;

    private Task<IReadOnlyList<string>>? _cases;
    private bool _exportAttempted;
    private string? _exportError;

    private GodotSession(RunnerOptions options)
    {
        Options = options;
        _engine = new GodotEngine(options);
        _exporter = new GodotExporter(options);
    }

    public static GodotSession Instance { get; } = new(RunnerOptions.Resolve());

    public RunnerOptions Options { get; }

    /// <summary>
    /// The base case names, listed from whichever runtime is available without exporting when possible.
    /// </summary>
    public Task<IReadOnlyList<string>> GetCasesAsync(CancellationToken cancellationToken) => _cases ??= ListCasesAsync(cancellationToken);

    public Task<IReadOnlyList<string>> ListCasesAsync(EngineEndpoint endpoint, CancellationToken cancellationToken) => _engine.ListCasesAsync(endpoint, cancellationToken);

    public Task<EngineRun> RunAsync(EngineEndpoint endpoint, IReadOnlyList<string> caseNames, CancellationToken cancellationToken) => _engine.RunAsync(endpoint, caseNames, cancellationToken);

    /// <summary>
    /// Exports the native binary once and reports the engine's explanation if that failed.
    /// </summary>
    public async Task<string?> PrepareAotAsync(CancellationToken cancellationToken)
    {
        if (Options.ExportedBinaryOverride is { } supplied)
            return File.Exists(supplied) ? null : $"GDTASK_TESTS_EXPORTED_EXE points at a missing file: {supplied}";

        if (_exportAttempted) return _exportError;

        _exportAttempted = true;
        _exportError = await _exporter.ExportAsync(cancellationToken).ConfigureAwait(false);

        return _exportError;
    }

    private async Task<IReadOnlyList<string>> ListCasesAsync(CancellationToken cancellationToken)
    {
        if (Options.RunsJit) return await _engine.ListCasesAsync(Options.JitEndpoint, cancellationToken).ConfigureAwait(false);

        var exportError = await PrepareAotAsync(cancellationToken).ConfigureAwait(false);

        if (exportError is not null) throw new System.InvalidOperationException(exportError);

        return await _engine.ListCasesAsync(Options.AotEndpoint, cancellationToken).ConfigureAwait(false);
    }
}
