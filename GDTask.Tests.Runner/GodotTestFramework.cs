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
/// The Microsoft.Testing.Platform framework. Every case is reported once per enabled backend, so a default run
/// covers both the JIT and the native AOT runtime, and the run fails if either of them is missing or broken.
/// </summary>
internal sealed class GodotTestFramework : ITestFramework, IDataProducer
{
    private const string AssemblyName = "GDTask.Tests";

    private readonly GodotSession _session = GodotSession.Instance;

    public Type[] DataTypesProduced { get; } = [typeof(TestNodeUpdateMessage)];

    public string Uid => "gdtask-godot";

    public string Version => typeof(GodotTestFramework).Assembly.GetName().Version?.ToString() ?? "0.0.0";

    public string DisplayName => "GDTask Godot tests";

    public string Description => "Runs the GDTask test suite inside the Godot runtime, on the JIT and the native AOT backend.";

    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    public Task<CreateTestSessionResult> CreateTestSessionAsync(CreateTestSessionContext context) => Task.FromResult(new CreateTestSessionResult { IsSuccess = true });

    public Task<CloseTestSessionResult> CloseTestSessionAsync(CloseTestSessionContext context) => Task.FromResult(new CloseTestSessionResult { IsSuccess = true });

    public async Task ExecuteRequestAsync(ExecuteRequestContext context)
    {
        var request = (TestExecutionRequest)context.Request;
        var sessionUid = request.Session.SessionUid;

        var allCases = await _session.GetCasesAsync(context.CancellationToken).ConfigureAwait(false);
        IReadOnlyList<string> cases = _session.Options.Limit is { } limit ? allCases.Take(limit).ToList() : allCases;

        var nodes = (from name in cases
                     from backend in _session.Options.Backends
                     let display = RunnerOptions.DisplayName(name, backend)
                     where MatchesFilter(request.Filter, display)
                     select new Node(backend, name, display)).ToList();

        if (request is DiscoverTestExecutionRequest)
        {
            foreach (var node in nodes) await context.MessageBus.PublishAsync(this, Message(sessionUid, node, new DiscoveredTestNodeStateProperty("discovered"), null)).ConfigureAwait(false);

            context.Complete();
            return;
        }

        foreach (var group in nodes.GroupBy(node => node.Backend))
            await ExecuteBackendAsync(context, sessionUid, group.Key, group.ToList(), allCases, context.CancellationToken).ConfigureAwait(false);

        context.Complete();
    }

    private async Task ExecuteBackendAsync(ExecuteRequestContext context, SessionUid sessionUid, TestBackend backend, List<Node> nodes, IReadOnlyList<string> allCases, CancellationToken cancellationToken)
    {
        var endpoint = backend == TestBackend.Jit ? _session.Options.JitEndpoint : _session.Options.AotEndpoint;

        if (backend == TestBackend.Aot)
        {
            // The native binary is produced here, so a plain `dotnet test` covers AOT without a separate step.
            if (await _session.PrepareAotAsync(cancellationToken).ConfigureAwait(false) is { } exportError)
            {
                foreach (var node in nodes) await PublishAsync(context, sessionUid, node, new ErrorTestNodeStateProperty(exportError), null).ConfigureAwait(false);

                return;
            }

            var nativeCases = await _session.ListCasesAsync(endpoint, cancellationToken).ConfigureAwait(false);

            // Compared against the full case list, not the selected subset, so a limited run is not mistaken for a
            // binary that is missing cases.
            if (!nativeCases.SequenceEqual(allCases))
            {
                var missing = allCases.Except(nativeCases).ToList();
                var extra = nativeCases.Except(allCases).ToList();
                var explanation = $"the exported binary does not run the same cases as the JIT build (missing: {Describe(missing)}, extra: {Describe(extra)})";

                foreach (var node in nodes) await PublishAsync(context, sessionUid, node, new ErrorTestNodeStateProperty(explanation), null).ConfigureAwait(false);

                return;
            }
        }

        var run = await _session.RunAsync(endpoint, nodes.Select(node => node.Case).Distinct().ToList(), cancellationToken).ConfigureAwait(false);

        foreach (var node in nodes)
        {
            if (run.Results.TryGetValue(node.Case, out var result))
                await PublishAsync(context, sessionUid, node, result.Passed ? PassedTestNodeStateProperty.CachedInstance : new FailedTestNodeStateProperty(result.Message), result.Duration).ConfigureAwait(false);
            else
                await PublishAsync(context, sessionUid, node, new ErrorTestNodeStateProperty($"the engine exited with {run.ExitCode} without reporting this case{Environment.NewLine}log: {run.LogPath}{Environment.NewLine}{run.Tail}"), null).ConfigureAwait(false);
        }

        // An exported binary that reports aot=False is a JIT export: the run would be green while covering nothing
        // of the native path, which is the opposite of what this pipeline exists for.
        if (backend == TestBackend.Aot && run.IsNative == false)
            await PublishEngineErrorAsync(context, sessionUid, backend, $"the exported binary is not a native AOT build, the engine reported aot=False{Environment.NewLine}log: {run.LogPath}").ConfigureAwait(false);

        // Every case reported, yet the process still died: that is a teardown regression, and without this node
        // the run would look green.
        if (run.ExitCode != 0 && nodes.All(node => run.Results.ContainsKey(node.Case)))
            await PublishEngineErrorAsync(context, sessionUid, backend, $"the {backend} engine exited with {run.ExitCode} after every selected case reported{Environment.NewLine}log: {run.LogPath}{Environment.NewLine}{run.Tail}").ConfigureAwait(false);
    }

    private Task PublishAsync(ExecuteRequestContext context, SessionUid sessionUid, Node node, TestNodeStateProperty state, TimeSpan? duration) =>
        context.MessageBus.PublishAsync(this, Message(sessionUid, node, state, duration));

    private Task PublishEngineErrorAsync(ExecuteRequestContext context, SessionUid sessionUid, TestBackend backend, string explanation) =>
        PublishAsync(context, sessionUid, new Node(backend, "<engine>", RunnerOptions.DisplayName("<engine>", backend)), new ErrorTestNodeStateProperty(explanation), null);

    private static bool MatchesFilter(ITestExecutionFilter? filter, string displayName) => filter switch
    {
        null or NopFilter => true,
        TestNodeUidListFilter uidFilter => uidFilter.TestNodeUids.Any(uid => uid.Value == displayName),
        _ => true,
    };

    private static TestNodeUpdateMessage Message(SessionUid sessionUid, Node node, TestNodeStateProperty state, TimeSpan? duration)
    {
        var properties = new PropertyBag();

        properties.Add(state);

        if (duration is { } elapsed)
        {
            var end = DateTimeOffset.UtcNow;
            properties.Add(new TimingProperty(new TimingInfo(end - elapsed, end, elapsed)));
        }

        properties.Add(TestMethodIdentifier(node.Case));

        return new TestNodeUpdateMessage(sessionUid, new TestNode
        {
            Uid = node.Display,
            DisplayName = node.Display,
            Properties = properties,
        }, null);
    }

    private static TestMethodIdentifierProperty TestMethodIdentifier(string caseName)
    {
        var separator = caseName.IndexOf('.');
        var typeName = separator < 0 ? caseName : caseName[..separator];
        var methodName = separator < 0 ? caseName : caseName[(separator + 1)..];

        return new TestMethodIdentifierProperty(AssemblyName, string.Empty, typeName, methodName, 0, [], string.Empty);
    }

    private static string Describe(IReadOnlyList<string> names) => names.Count == 0 ? "none" : string.Join(", ", names.Take(5)) + (names.Count > 5 ? $" and {names.Count - 5} more" : string.Empty);

    private sealed record Node(TestBackend Backend, string Case, string Display);
}
