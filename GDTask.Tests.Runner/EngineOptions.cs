using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace GDTaskTests.Runner;

/// <summary>
/// How to reach the test suite. Everything is configurable by environment variable, because `dotnet test`
/// owns the command line of a test project and there is no good place to pass engine specific switches.
/// </summary>
internal sealed class EngineOptions
{
    public required string Executable { get; init; }

    /// <summary>
    /// The Godot project to run, null when <see cref="Executable" /> is an exported binary that carries its own.
    /// </summary>
    public string? ProjectPath { get; init; }

    public required int TimeoutSeconds { get; init; }

    /// <summary>
    /// True when <see cref="Executable" /> is an exported game binary rather than the editor.
    /// </summary>
    public bool IsExported { get; init; }

    /// <summary>
    /// Optional cap on how many cases the engine runs, for quick local loops.
    /// </summary>
    public int? Limit { get; init; }

    /// <summary>
    /// Optional frame rate cap for the engine, for runs that need comparable pacing.
    /// </summary>
    public int? MaxFps { get; init; }

    public static EngineOptions Resolve()
    {
        var timeoutSeconds = int.TryParse(Environment.GetEnvironmentVariable("GDTASK_TESTS_TIMEOUT"), out var parsed) ? parsed : 900;
        var limit = int.TryParse(Environment.GetEnvironmentVariable("GDTASK_TESTS_LIMIT"), out var parsedLimit) ? parsedLimit : (int?)null;
        var maxFps = int.TryParse(Environment.GetEnvironmentVariable("GDTASK_TESTS_MAX_FPS"), out var parsedMaxFps) ? parsedMaxFps : (int?)null;
        var repositoryRoot = GetRepositoryRoot();

        var exported = Environment.GetEnvironmentVariable("GDTASK_TESTS_EXPORTED_EXE");

        if (!string.IsNullOrEmpty(exported))
        {
            var exportedPath = ResolvePath(exported, repositoryRoot);

            if (!File.Exists(exportedPath)) throw new InvalidOperationException($"GDTASK_TESTS_EXPORTED_EXE points at a missing file: {exportedPath}");

            return new EngineOptions { Executable = exportedPath, TimeoutSeconds = timeoutSeconds, IsExported = true, Limit = limit, MaxFps = maxFps };
        }

        var projectPath = Environment.GetEnvironmentVariable("GDTASK_TESTS_PROJECT");

        projectPath = ResolvePath(string.IsNullOrEmpty(projectPath) ? "GDTask.Tests" : projectPath, repositoryRoot);

        if (!Directory.Exists(projectPath)) throw new InvalidOperationException($"Godot test project not found: {projectPath}");

        var godot = Environment.GetEnvironmentVariable("GDTASK_TESTS_GODOT") ?? Environment.GetEnvironmentVariable("GODOT4");

        if (string.IsNullOrEmpty(godot))
            throw new InvalidOperationException("The Godot editor is not configured. Set GODOT4 (or GDTASK_TESTS_GODOT) to the .NET console build, or set GDTASK_TESTS_EXPORTED_EXE to run an already exported native binary.");

        var editorPath = ResolvePath(godot, repositoryRoot);

        if (!File.Exists(editorPath)) throw new InvalidOperationException($"The Godot editor was not found at {editorPath} (GODOT4 / GDTASK_TESTS_GODOT).");

        return new EngineOptions { Executable = editorPath, ProjectPath = projectPath, TimeoutSeconds = timeoutSeconds, Limit = limit, MaxFps = maxFps };
    }

    /// <summary>
    /// Absolute paths are used as given; anything else is taken relative to the repository root, so an editor
    /// kept inside the repository can be referenced without depending on the working directory.
    /// </summary>
    private static string ResolvePath(string path, string repositoryRoot) =>
        Path.IsPathRooted(path) ? Path.GetFullPath(path) : Path.GetFullPath(Path.Combine(repositoryRoot, path));

    private static string GetRepositoryRoot()
    {
        var root = typeof(EngineOptions).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "GDTaskRepoRoot")
            ?.Value;

        if (string.IsNullOrEmpty(root)) throw new InvalidOperationException("The GDTaskRepoRoot assembly metadata is missing; the runner project is not built the way it expects.");

        // The metadata holds this project's directory; the repository root is its parent.
        return new DirectoryInfo(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Parent?.FullName ?? root;
    }
}
