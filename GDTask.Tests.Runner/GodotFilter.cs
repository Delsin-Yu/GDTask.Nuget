using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Testing.Platform.CommandLine;
using Microsoft.Testing.Platform.Extensions;
using Microsoft.Testing.Platform.Extensions.CommandLine;
using Microsoft.Testing.Platform.Extensions.Messages;
using Microsoft.Testing.Platform.Requests;

namespace GDTaskTests.Runner;

/// <summary>
/// Declares a VSTest style --filter so `dotnet test --filter` and the IDE test explorers keep working the way
/// they do for every other test framework. The platform only ships a path based --treenode-filter, which is not
/// the syntax anybody types.
/// </summary>
internal sealed class GodotFilterCommandLineOptionsProvider : ICommandLineOptionsProvider
{
    public const string FilterOption = "filter";

    public string Uid => "gdtask-filter-options";

    public string Version => "1.0.0";

    public string DisplayName => "GDTask filter options";

    public string Description => "Selects test cases by name.";

    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    public IReadOnlyCollection<CommandLineOption> GetCommandLineOptions() =>
    [
        new CommandLineOption(
            FilterOption,
            "Run the cases whose name matches: FullyQualifiedName~substring, Name=exact, or a bare substring. Combine with '|' (or) and '&' (and).",
            new ArgumentArity(1, 1),
            false),
    ];

    public Task<ValidationResult> ValidateOptionArgumentsAsync(CommandLineOption option, string[] arguments) =>
        Task.FromResult(GodotFilterExpression.TryParse(arguments.FirstOrDefault(), out _, out var error) ? ValidationResult.Valid() : ValidationResult.Invalid(error ?? "invalid filter"));

    public Task<ValidationResult> ValidateCommandLineOptionsAsync(ICommandLineOptions options) => ValidationResult.ValidTask;
}

/// <summary>
/// Parses the VSTest style filter text into name predicates. The platform only accepts its own filter types from
/// a provider, so this matcher is used to turn the expression into a <see cref="TestNodeUidListFilter" />.
/// </summary>
internal sealed class GodotFilterExpression
{
    internal static readonly string[] PropertyNames = ["FullyQualifiedName", "Name", "DisplayName", "TestName"];

    private readonly string[][] _groups;

    private GodotFilterExpression(string[][] groups) => _groups = groups;

    public bool Matches(string caseName) => _groups.Length == 0 || _groups.Any(group => group.All(term => MatchesTerm(term, caseName)));

    public static bool TryParse(string? filter, out GodotFilterExpression? result, out string? error)
    {
        result = null;
        error = null;

        var groups = new List<string[]>();

        if (!string.IsNullOrWhiteSpace(filter))
            foreach (var rawGroup in filter.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var terms = new List<string>();

                foreach (var rawTerm in rawGroup.Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var term = Normalize(rawTerm, out var errorMessage);

                    if (errorMessage is not null)
                    {
                        error = errorMessage;
                        return false;
                    }

                    terms.Add(term);
                }

                if (terms.Count > 0) groups.Add(terms.ToArray());
            }

        result = new GodotFilterExpression(groups.ToArray());
        return true;
    }

    private static string Normalize(string term, out string? error)
    {
        error = null;

        var separator = term.IndexOfAny(['~', '=']);

        if (separator < 0) return term;

        var name = term[..separator].Trim();

        if (PropertyNames.Contains(name, StringComparer.OrdinalIgnoreCase)) return term[separator..].Trim();

        error = $"Cannot parse the filter expression '{term}'. Use FullyQualifiedName~substring, Name=exact, or a bare substring.";
        return term;
    }

    private static bool MatchesTerm(string term, string caseName)
    {
        var contains = term.IndexOf('~');

        if (contains >= 0) return caseName.Contains(term[(contains + 1)..].Trim(), StringComparison.OrdinalIgnoreCase);

        var equals = term.IndexOf('=');

        if (equals >= 0) return string.Equals(caseName, term[(equals + 1)..].Trim(), StringComparison.OrdinalIgnoreCase);

        return caseName.Contains(term, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Resolves --filter into the case list and hands the platform a uid list filter, which is one of the few filter
/// types it accepts from a provider.
/// </summary>
internal sealed class GodotFilterProvider : ITestExecutionFilterProvider
{
    private readonly ICommandLineOptions _commandLineOptions;

    public GodotFilterProvider(ICommandLineOptions commandLineOptions) => _commandLineOptions = commandLineOptions;

    public string Uid => "gdtask-filter";

    public string Version => "1.0.0";

    public string DisplayName => "GDTask filter";

    public string Description => "Selects test cases by name.";

    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    public async Task<ITestExecutionFilter?> GetFilterAsync(TestExecutionFilterContext context, CancellationToken cancellationToken)
    {
        if (!_commandLineOptions.IsOptionSet(GodotFilterCommandLineOptionsProvider.FilterOption)) return null;

        if (!_commandLineOptions.TryGetOptionArgumentList(GodotFilterCommandLineOptionsProvider.FilterOption, out var arguments)) return null;

        if (!GodotFilterExpression.TryParse(arguments.FirstOrDefault(), out var expression, out _) || expression is null) return null;

        var session = GodotSession.Instance;
        var cases = await session.GetCasesAsync(cancellationToken).ConfigureAwait(false);

        // Every case reports once per enabled backend, so the filter has to resolve against those node names.
        var uids = (from name in cases
                    from backend in session.Options.Backends
                    let display = RunnerOptions.DisplayName(name, backend)
                    where expression.Matches(display)
                    select new TestNodeUid(display)).ToArray();

        return new TestNodeUidListFilter(uids);
    }
}
