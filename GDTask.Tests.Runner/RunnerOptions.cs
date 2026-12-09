using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace GDTaskTests.Runner;

/// <summary>
/// Which runtime the suite runs on. Both are covered by default, because a case that only passes in one of them
/// is not a passing case.
/// </summary>
internal enum TestBackend
{
    Jit,
    Aot,
}

/// <summary>
/// One engine process to talk to: the editor with the project, or an exported binary that carries its own.
/// </summary>
internal sealed record EngineEndpoint(string Executable, string? ProjectPath);

/// <summary>
/// Everything the runner needs to know, resolved from GDTASK_TESTS_* environment variables because `dotnet test`
/// owns the command line of a test project.
/// </summary>
internal sealed class RunnerOptions
{
    public required string ProjectPath { get; init; }

    public required string ExportedBinaryPath { get; init; }

    public required string ExportPreset { get; init; }

    /// <summary>
    /// The preset Godot needs for the current platform when none is configured.
    /// </summary>
    private static string DefaultExportPreset => OperatingSystem.IsWindows() ? "Windows Desktop" : "Linux";

    /// <summary>
    /// Exported games keep the platform's binary name; Godot adds nothing on Unix.
    /// </summary>
    private static string DefaultExportedBinaryName => OperatingSystem.IsWindows() ? "GDTask.Tests.exe" : "GDTask.Tests";

    /// <summary>
    /// An exported binary supplied from outside, in which case the runner does not export anything itself.
    /// </summary>
    public string? ExportedBinaryOverride { get; init; }

    public required IReadOnlyList<TestBackend> Backends { get; init; }

    public required int TimeoutSeconds { get; init; }

    public int? Limit { get; init; }

    public int? MaxFps { get; init; }

    private string? EditorPath { get; init; }

    public bool RunsJit => Backends.Contains(TestBackend.Jit);

    public bool RunsAot => Backends.Contains(TestBackend.Aot);

    public EngineEndpoint JitEndpoint => new(RequireEditor(), ProjectPath);

    public EngineEndpoint AotEndpoint => new(ExportedBinaryOverride ?? ExportedBinaryPath, null);

    public string RequireEditor() => EditorPath ?? throw new InvalidOperationException("The Godot editor is not configured. Set GODOT4 (or GDTASK_TESTS_GODOT) to the .NET console build.");

    public static RunnerOptions Resolve()
    {
        var repositoryRoot = GetRepositoryRoot();
        var exported = Environment.GetEnvironmentVariable("GDTASK_TESTS_EXPORTED_EXE");
        var projectPath = ResolvePath(Environment.GetEnvironmentVariable("GDTASK_TESTS_PROJECT") ?? "GDTask.Tests", repositoryRoot);

        if (!Directory.Exists(projectPath)) throw new InvalidOperationException($"Godot test project not found: {projectPath}");

        var godot = Environment.GetEnvironmentVariable("GDTASK_TESTS_GODOT") ?? Environment.GetEnvironmentVariable("GODOT4");
        var editorPath = string.IsNullOrEmpty(godot) ? null : ResolvePath(godot, repositoryRoot);

        if (editorPath is not null && !File.Exists(editorPath)) throw new InvalidOperationException($"The Godot editor was not found at {editorPath} (GODOT4 / GDTASK_TESTS_GODOT).");

        return new RunnerOptions
        {
            ProjectPath = projectPath,
            ExportedBinaryPath = string.IsNullOrEmpty(exported) ? Path.Combine(repositoryRoot, ".build", DefaultExportedBinaryName) : ResolvePath(exported, repositoryRoot),
            ExportedBinaryOverride = string.IsNullOrEmpty(exported) ? null : ResolvePath(exported, repositoryRoot),
            ExportPreset = Environment.GetEnvironmentVariable("GDTASK_TESTS_EXPORT_PRESET") ?? DefaultExportPreset,
            Backends = ResolveBackends(Environment.GetEnvironmentVariable("GDTASK_TESTS_BACKEND")),
            TimeoutSeconds = int.TryParse(Environment.GetEnvironmentVariable("GDTASK_TESTS_TIMEOUT"), out var timeoutSeconds) ? timeoutSeconds : 900,
            Limit = int.TryParse(Environment.GetEnvironmentVariable("GDTASK_TESTS_LIMIT"), out var limit) ? limit : null,
            MaxFps = int.TryParse(Environment.GetEnvironmentVariable("GDTASK_TESTS_MAX_FPS"), out var maxFps) ? maxFps : null,
            EditorPath = editorPath,
        };
    }

    /// <summary>
    /// The node name a case reports under. The backend is part of the name, so both runs show up separately and
    /// `--filter "AOT"` narrows to one of them.
    /// </summary>
    public static string DisplayName(string caseName, TestBackend backend) => $"{caseName} [{backend.ToString().ToUpperInvariant()}]";

    private static IReadOnlyList<TestBackend> ResolveBackends(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "both" => [TestBackend.Jit, TestBackend.Aot],
        "jit" => [TestBackend.Jit],
        "aot" => [TestBackend.Aot],
        _ => throw new InvalidOperationException($"GDTASK_TESTS_BACKEND must be Both, Jit or Aot, but was '{value}'."),
    };

    /// <summary>
    /// Absolute paths are used as given; anything else is taken relative to the repository root, so paths do not
    /// depend on the working directory.
    /// </summary>
    private static string ResolvePath(string path, string repositoryRoot) =>
        Path.IsPathRooted(path) ? Path.GetFullPath(path) : Path.GetFullPath(Path.Combine(repositoryRoot, path));

    private static string GetRepositoryRoot()
    {
        var root = typeof(RunnerOptions).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "GDTaskRepoRoot")
            ?.Value;

        if (string.IsNullOrEmpty(root)) throw new InvalidOperationException("The GDTaskRepoRoot assembly metadata is missing; the runner project is not built the way it expects.");

        // The metadata holds this project's directory; the repository root is its parent.
        return new DirectoryInfo(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Parent?.FullName ?? root;
    }
}
