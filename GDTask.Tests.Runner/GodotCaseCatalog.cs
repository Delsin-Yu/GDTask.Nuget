using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GDTaskTests.Runner;

/// <summary>
/// The discovered case list, produced by asking the engine once per process and shared by everyone who needs it.
/// </summary>
internal sealed class GodotCaseCatalog(EngineOptions options)
{
    private readonly Lazy<Task<IReadOnlyList<string>>> _cases = new(() => new GodotEngine(options).ListCasesAsync(CancellationToken.None));

    private static GodotCaseCatalog? _instance;

    public static GodotCaseCatalog Instance => _instance ??= new GodotCaseCatalog(EngineOptions.Resolve());

    public Task<IReadOnlyList<string>> GetAsync() => _cases.Value;
}
