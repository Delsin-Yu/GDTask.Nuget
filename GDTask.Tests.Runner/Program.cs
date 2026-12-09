using GDTaskTests.Runner;
using Microsoft.Testing.Extensions;
using Microsoft.Testing.Platform.Builder;
using Microsoft.Testing.Platform.Capabilities.TestFramework;
using Microsoft.Testing.Platform.CommandLine;
using Microsoft.Testing.Platform.Helpers;

var builder = await TestApplication.CreateBuilderAsync(args, new TestApplicationOptions());

builder.AddTrxReportProvider();

// A VSTest style --filter, parsed by us because the platform only offers a path based --treenode-filter.
builder.CommandLine.AddProvider(static () => new GodotFilterCommandLineOptionsProvider());
builder.AddTestExecutionFilterProvider(static services => new GodotFilterProvider((ICommandLineOptions)services.GetService(typeof(ICommandLineOptions))!));

var framework = new GodotTestFramework();

builder.RegisterTestFramework(
    static _ => new TestFrameworkCapabilities(),
    (_, _) => framework);

using var application = await builder.BuildAsync();

return await application.RunAsync();
