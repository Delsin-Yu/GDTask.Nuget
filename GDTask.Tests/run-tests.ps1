<#
.SYNOPSIS
    Runs the GDTask test suite on the JIT and the native AOT backend.

.DESCRIPTION
    The suite only runs inside the Godot engine, so the runner is a thin Microsoft.Testing.Platform application
    that launches the engine and maps its log to test nodes. It also exports the native binary, so a default run
    covers both backends without a separate export step.

    This script is only responsible for what the runner cannot do: building, and handing the engine settings over
    through the GDTASK_TESTS_* environment variables.

.EXAMPLE
    .\run-tests.ps1

.EXAMPLE
    .\run-tests.ps1 -Jit -Filter "FullyQualifiedName~GDTaskTest_Delay"

.EXAMPLE
    .\run-tests.ps1 -Aot -Trx
#>
param(
    [string] $Godot = $env:GODOT4,
    [string] $Filter,
    [switch] $Jit,
    [switch] $Aot,
    [string] $ExportPreset,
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

if (-not $SkipBuild) {
    Write-Host "=== build ===" -ForegroundColor Cyan
    & dotnet build $runnerProject -c $Configuration -v q --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if (-not (Test-Path $runnerAssembly)) {
    throw "The runner assembly is missing: $runnerAssembly. Build it first, or drop -SkipBuild."
}

# Both backends by default; a switch narrows it. Passing both switches is the same as passing neither.
$backend = if ($Jit -and -not $Aot) { "Jit" } elseif ($Aot -and -not $Jit) { "Aot" } else { "Both" }

$env:GDTASK_TESTS_BACKEND = $backend
$env:GDTASK_TESTS_TIMEOUT = $TimeoutSeconds

if ($Limit -gt 0) { $env:GDTASK_TESTS_LIMIT = $Limit }
if ($MaxFps -gt 0) { $env:GDTASK_TESTS_MAX_FPS = $MaxFps }
if ($Godot) { $env:GDTASK_TESTS_GODOT = (Resolve-Path $Godot).Path }
if ($ExportPreset) { $env:GDTASK_TESTS_EXPORT_PRESET = $ExportPreset }

$runnerArguments = @($runnerAssembly, "--output", "detailed")

if ($Filter) { $runnerArguments += @("--filter", $Filter) }
if ($Trx) { $runnerArguments += "--report-trx" }

Write-Host "=== run ($backend) ===" -ForegroundColor Cyan

& dotnet @runnerArguments

exit $LASTEXITCODE
