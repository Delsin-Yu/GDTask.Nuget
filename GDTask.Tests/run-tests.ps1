<#
.SYNOPSIS
    Runs the GDTask test suite, in the editor (JIT) or as an exported native AOT binary.

.DESCRIPTION
    The test project is a Godot project: the harness runs the compile time generated case registry on the
    main thread, writes one `[TEST]` line per case to a log file, and drives the process exit code
    (0 all green, 1 a case failed, 2 a case hung, 3 the host itself threw).

    The case registry is produced by GDTask.Testing.Generator, so an AOT build runs exactly the same cases as
    a JIT build: nothing is discovered reflectively.

.EXAMPLE
    .\run-tests.ps1

.EXAMPLE
    .\run-tests.ps1 -Aot

.EXAMPLE
    .\run-tests.ps1 -Filter WhenAll
#>
param(
    [string] $Godot = $env:GODOT4,
    [string] $Filter,
    [int] $Limit,
    [int] $MaxFps,
    [switch] $Aot,
    [string] $ExportPreset = "Windows Desktop",
    [string] $ExportedExe,
    [switch] $SkipBuild,
    [int] $TimeoutSeconds = 600
)

$ErrorActionPreference = "Stop"

$projectRoot = $PSScriptRoot
$projectFile = Join-Path $projectRoot "GDTask.Tests.csproj"
$repoRoot = Split-Path $projectRoot -Parent
$logPath = Join-Path ([System.IO.Path]::GetTempPath()) "gdtask-tests.log"

if (-not $Godot) {
    $candidate = "E:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
    if (Test-Path $candidate) { $Godot = $candidate }
}

if (-not $Godot -or -not (Test-Path $Godot)) {
    throw "Godot editor not found. Set GODOT4 or pass -Godot <path to the .NET console build>."
}

if (-not $SkipBuild) {
    Write-Host "=== build ===" -ForegroundColor Cyan
    & dotnet build $projectFile -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}

if ($Aot) {
    if (-not $ExportedExe) { $ExportedExe = Join-Path $repoRoot ".build/GDTask.Tests.exe" }

    Write-Host "=== export ($ExportPreset) ===" -ForegroundColor Cyan
    & $Godot --headless --path $projectRoot --export-release $ExportPreset $ExportedExe
    if ($LASTEXITCODE -ne 0) { throw "export failed" }
    if (-not (Test-Path $ExportedExe)) { throw "export produced no binary at $ExportedExe" }
}

$smokeArguments = @()
if ($Filter) { $smokeArguments += "--test-filter=$Filter" }
if ($Limit -gt 0) { $smokeArguments += "--test-limit=$Limit" }
if ($MaxFps -gt 0) { $smokeArguments += "--test-max-fps=$MaxFps" }
$smokeArguments += "--test-log=$logPath"

if ($ExportedExe) {
    $executable = (Resolve-Path $ExportedExe).Path
    $arguments = @("--headless", "--") + $smokeArguments
    $label = "AOT"
} else {
    $executable = $Godot
    $arguments = @("--headless", "--path", $projectRoot, "--") + $smokeArguments
    $label = "JIT"
}

Write-Host "=== $label ===" -ForegroundColor Cyan

Remove-Item $logPath -ErrorAction SilentlyContinue

# Poll instead of -Wait so a binary that never reaches managed code cannot hang the run.
$process = Start-Process -FilePath $executable -ArgumentList $arguments -PassThru
$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)

while (-not $process.HasExited -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 200 }

if ($process.HasExited) {
    $process.WaitForExit()
    $process.Refresh()
    $exitCode = $process.ExitCode
} else {
    $process.Kill()
    $exitCode = 4
    Write-Host "the run did not exit within ${TimeoutSeconds}s, killed" -ForegroundColor Red
}

if (Test-Path $logPath) {
    Get-Content $logPath | Where-Object { $_.StartsWith("[TEST] ") } | ForEach-Object {
        if ($_ -match '^\[TEST\] (FAIL|HANG)') { Write-Host $_ -ForegroundColor Red }
        elseif ($_ -match '^\[TEST\] PASS') { Write-Host $_ -ForegroundColor DarkGray }
        else { Write-Host $_ }
    }
    Write-Host "log: $logPath"
} else {
    Write-Host "no test log was written, the process never reached the test host" -ForegroundColor Red
}

# The process exit code stays authoritative: a crash after every case reported green is a real failure worth
# seeing, not something to paper over. The DONE line is only used to cross check the two.
$done = $null
if (Test-Path $logPath) { $done = Get-Content $logPath | Where-Object { $_ -match '^\[TEST\] DONE ' } | Select-Object -Last 1 }

if ($done -and $done -match 'passed=(\d+) failed=(\d+)') {
    $failed = [int]$Matches[2]

    if ($failed -eq 0 -and $exitCode -ne 0) {
        Write-Host "process exited with $exitCode although every case reported green (teardown regression)" -ForegroundColor Red
    }

    if ($failed -gt 0 -and $exitCode -eq 0) { $exitCode = 1 }
}

$meaning = switch ($exitCode) {
    0 { "all green" }
    1 { "case failure" }
    2 { "case hang" }
    3 { "host failure" }
    4 { "process timeout" }
    5 { "no result" }
    default { "unexpected exit code" }
}

Write-Host "$label exit=$exitCode ($meaning)" -ForegroundColor ($(if ($exitCode -eq 0) { "Green" } else { "Red" }))

exit $exitCode
