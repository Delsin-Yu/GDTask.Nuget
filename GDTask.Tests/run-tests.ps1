<#
.SYNOPSIS
    Runs the GDTask test suite through the Microsoft.Testing.Platform runner.

.DESCRIPTION
    The suite only runs inside the Godot engine, so the runner is a thin MTP application that launches the
    engine and maps its log to test nodes. This script is only responsible for the parts the runner cannot do:
    building, exporting the native binary for -Aot, and handing over the engine settings through the
    GDTASK_TESTS_* environment variables.

.EXAMPLE
    .\run-tests.ps1

.EXAMPLE
    .\run-tests.ps1 -Filter "FullyQualifiedName~GDTaskTest_Delay"

.EXAMPLE
    .\run-tests.ps1 -Aot -Trx
#>
param(
    [string] $Godot = $env:GODOT4,
    [string] $Filter,
    [switch] $Aot,
    [string] $ExportPreset = "Windows Desktop",
    [int] $Limit,
    [int] $MaxFps,
    [int] $TimeoutSeconds = 900,
    [switch] $Trx,
    [string] $Configuration = "Debug",
    [switch] $SkipBuild
)

$ErrorActionPreference = "Stop"

$projectRoot = $PSScriptRoot
$repoRoot = Split-Path $projectRoot -Parent
$runnerProject = Join-Path $repoRoot "GDTask.Tests.Runner/GDTask.Tests.Runner.csproj"
$runnerAssembly = Join-Path $repoRoot "GDTask.Tests.Runner/bin/$Configuration/net10.0/GDTask.Tests.Runner.dll"
$exportedBinary = Join-Path $repoRoot ".build/GDTask.Tests.exe"

if (-not $SkipBuild) {
    Write-Host "=== build ===" -ForegroundColor Cyan
    & dotnet build $runnerProject -c $Configuration -v q --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if (-not (Test-Path $runnerAssembly)) {
    throw "The runner assembly is missing: $runnerAssembly. Build it first, or drop -SkipBuild."
}

$env:GDTASK_TESTS_TIMEOUT = $TimeoutSeconds

if ($Limit -gt 0) { $env:GDTASK_TESTS_LIMIT = $Limit }
if ($MaxFps -gt 0) { $env:GDTASK_TESTS_MAX_FPS = $MaxFps }

if ($Aot) {
    if (-not $Godot -or -not (Test-Path $Godot)) { throw "The Godot editor is required to export. Set GODOT4, or pass -Godot <path to the .NET console build>." }

    $Godot = (Resolve-Path $Godot).Path

    # A leftover binary from an earlier export would make a failed export look successful.
    Remove-Item $exportedBinary -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path (Split-Path $exportedBinary) | Out-Null

    Write-Host "=== export ($ExportPreset) ===" -ForegroundColor Cyan

    # Godot reports export problems on stderr, which 'Stop' would turn into an exception before we can read it.
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = "Continue"

    $exportOutput = & $Godot --headless --path $projectRoot --export-release $ExportPreset $exportedBinary 2>&1
    $exportExitCode = $LASTEXITCODE

    $ErrorActionPreference = $previousErrorAction

    if ($exportExitCode -ne 0 -or -not (Test-Path $exportedBinary)) {
        $exportOutput | ForEach-Object { Write-Host $_ -ForegroundColor DarkYellow }

        throw @"
Export failed (exit code $exportExitCode) and produced no binary at $exportedBinary.
Check that:
  - the export template for this editor version is installed (Editor, Manage Export Templates)
  - the preset '$ExportPreset' exists in GDTask.Tests/export_presets.cfg
"@
    }

    $env:GDTASK_TESTS_EXPORTED_EXE = $exportedBinary
} else {
    if (-not $Godot -or -not (Test-Path $Godot)) { throw "The Godot editor is not configured. Set GODOT4 (or GDTASK_TESTS_GODOT), or pass -Godot <path to the .NET console build>." }

    $env:GDTASK_TESTS_GODOT = (Resolve-Path $Godot).Path
}

$runnerArguments = @($runnerAssembly, "--output", "detailed")

if ($Filter) { $runnerArguments += @("--filter", $Filter) }
if ($Trx) { $runnerArguments += "--report-trx" }

Write-Host "=== run ($(if ($Aot) { "AOT" } else { "JIT" })) ===" -ForegroundColor Cyan

& dotnet @runnerArguments

exit $LASTEXITCODE
