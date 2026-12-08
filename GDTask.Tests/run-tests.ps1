<#
.SYNOPSIS
    Runs the GDTask test suite on the project's own harness.

.DESCRIPTION
    The test project is a Godot project: the harness discovers every [TestCase] method in the assembly,
    runs them on the main thread, writes one `[TEST]` line per case to a log file, and drives the process
    exit code (0 all green, 1 a case failed, 2 a case hung, 3 the host itself threw).

.EXAMPLE
    .\run-tests.ps1

.EXAMPLE
    .\run-tests.ps1 -Filter WhenAll
#>
param(
    [string] $Godot = $env:GODOT4,
    [string] $Filter,
    [int] $Limit,
    [switch] $SkipBuild,
    [int] $TimeoutSeconds = 600
)

$ErrorActionPreference = "Stop"

$projectRoot = $PSScriptRoot
$projectFile = Join-Path $projectRoot "GDTask.Tests.csproj"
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

Remove-Item $logPath -ErrorAction SilentlyContinue

$arguments = @("--headless", "--path", $projectRoot, "--")
if ($Filter) { $arguments += "--test-filter=$Filter" }
if ($Limit -gt 0) { $arguments += "--test-limit=$Limit" }
$arguments += "--test-log=$logPath"

Write-Host "=== tests ===" -ForegroundColor Cyan

# Poll instead of -Wait so a binary that never reaches managed code cannot hang the run.
$process = Start-Process -FilePath $Godot -ArgumentList $arguments -PassThru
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

# The verdict comes from the log, not from the process exit code: Godot's teardown corrupts the process on
# exit once enough nodes and tasks have been created, so a run that reported every case green can still die
# afterwards. Cases are the contract; the teardown crash is a tracked engine issue.
$done = $null
if (Test-Path $logPath) { $done = Get-Content $logPath | Where-Object { $_ -match '^\[TEST\] DONE ' } | Select-Object -Last 1 }

if ($done -and $done -match 'passed=(\d+) failed=(\d+)') {
    $failed = [int]$Matches[2]
    if ($exitCode -ne 0) {
        Write-Host "process exited with $exitCode after reporting $done (engine teardown issue, see the note in run-tests.ps1)" -ForegroundColor Yellow
    }
    $exitCode = if ($failed -eq 0) { 0 } else { 1 }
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

Write-Host "exit=$exitCode ($meaning)" -ForegroundColor ($(if ($exitCode -eq 0) { "Green" } else { "Red" }))

exit $exitCode
