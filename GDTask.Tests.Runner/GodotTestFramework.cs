using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Testing.Platform.Extensions.Messages;
using Microsoft.Testing.Platform.Extensions.TestFramework;
using Microsoft.Testing.Platform.Requests;
using Microsoft.Testing.Platform.TestHost;

namespace GDTaskTests.Runner;

/// <summary>
/// The Microsoft.Testing.Platform framework: discovery launches the engine once to get the case names,
/// execution launches it once for the selected batch and maps the harness log to test nodes.
/// </summary>
internal sealed class GodotTestFramework : ITestFramework, IDataProducer
{
    private const string AssemblyName = "GDTask.Tests";

    private readonly EngineOptions _options = EngineOptions.Resolve();
    private readonly GodotEngine _engine;
    private readonly GodotCaseCatalog _catalog = GodotCaseCatalog.Instance;

    public GodotTestFramework() => _engine = new GodotEngine(_options);

    public Type[] DataTypesProduced { get; } = [typeof(TestNodeUpdateMessage)];

    public string Uid => "gdtask-godot";

    public string Version => typeof(GodotTestFramework).Assembly.GetName().Version?.ToString() ?? "0.0.0";

    public string DisplayName => "GDTask Godot tests";

    public string Description => "Runs the GDTask test suite inside the Godot runtime.";

    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    public Task<CreateTestSessionResult> CreateTestSessionAsync(CreateTestSessionContext context) => Task.FromResult(new CreateTestSessionResult { IsSuccess = true });

    public Task<CloseTestSessionResult> CloseTestSessionAsync(CloseTestSessionContext context) => Task.FromResult(new CloseTestSessionResult { IsSuccess = true });

    public async Task ExecuteRequestAsync(ExecuteRequestContext context)
    {
        var request = (TestExecutionRequest)context.Request;
        var session = request.Session.SessionUid;
        var selected = Select(request, await GetCasesAsync(context.CancellationToken));

        if (request is DiscoverTestExecutionRequest)
        {
            foreach (var name in selected) await context.MessageBus.PublishAsync(this, CreateMessage(session, name, new DiscoveredTestNodeStateProperty("discovered"), null));

            context.Complete();
            return;
        }

        var run = await _engine.RunAsync(selected, context.CancellationToken);

        foreach (var name in selected)
        {
            var message = run.Results.TryGetValue(name, out var result)
                ? CreateMessage(session, name, result.Passed ? PassedTestNodeStateProperty.CachedInstance : new FailedTestNodeStateProperty(result.Message), result.Duration)
                : CreateMessage(session, name, new ErrorTestNodeStateProperty($"the engine exited with {run.ExitCode} without reporting this case{Environment.NewLine}log: {run.LogPath}{Environment.NewLine}{run.Tail}"), null);

            await context.MessageBus.PublishAsync(this, message);
        }

        // An exported binary that reports aot=False is a JIT export: the run would be green while covering nothing
        // of the native path, which is the opposite of what this pipeline exists for.
        if (_options.IsExported && run.IsNative == false)
            await context.MessageBus.PublishAsync(this, CreateMessage(session, "<engine>", new ErrorTestNodeStateProperty($"the exported binary is not a native AOT build, the engine reported aot=False{Environment.NewLine}log: {run.LogPath}"), null));

        // Every case reported, yet the process still died: that is a teardown regression, and without this node
        // the run would look green.
        if (run.ExitCode != 0 && selected.All(name => run.Results.ContainsKey(name)))
            await context.MessageBus.PublishAsync(this, CreateMessage(session, "<engine>", new ErrorTestNodeStateProperty($"the engine exited with {run.ExitCode} after every selected case reported{Environment.NewLine}log: {run.LogPath}{Environment.NewLine}{run.Tail}"), null));

        context.Complete();
    }

    private Task<IReadOnlyList<string>> GetCasesAsync(CancellationToken cancellationToken) => _catalog.GetAsync();

    private List<string> Select(TestExecutionRequest request, IReadOnlyList<string> cases)
    {
        var selected = cases.Where(name => MatchesFilter(request.Filter, name));

        // The limit narrows the selection itself: the engine is told exactly which cases to run, so a truncated
        // run cannot look like hundreds of missing results.
        return _options.Limit is { } limit ? selected.Take(limit).ToList() : selected.ToList();
    }

    private static bool MatchesFilter(ITestExecutionFilter? filter, string name) => filter switch
    {
        null or NopFilter => true,
        TestNodeUidListFilter uidFilter => uidFilter.TestNodeUids.Any(uid => uid.Value == name),
        _ => true,
    };

    private static TestNodeUpdateMessage CreateMessage(SessionUid session, string name, TestNodeStateProperty state, TimeSpan? duration)
    {
        var properties = CreateProperties(name, state);

        if (duration is { } elapsed)
        {
            var end = DateTimeOffset.UtcNow;
            properties.Add(new TimingProperty(new TimingInfo(end - elapsed, end, elapsed)));
        }

        return new TestNodeUpdateMessage(session, new TestNode
        {
            Uid = name,
            DisplayName = name,
            Properties = properties,
        }, null);
    }

    private static PropertyBag CreateProperties(string name, TestNodeStateProperty? state)
    {
        var properties = new PropertyBag();

        if (state is not null) properties.Add(state);

        var separator = name.IndexOf('.');
        var typeName = separator < 0 ? name : name[..separator];
        var methodName = separator < 0 ? name : name[(separator + 1)..];

        properties.Add(new TestMethodIdentifierProperty(AssemblyName, string.Empty, typeName, methodName, 0, [], string.Empty));

        return properties;
    }
}
