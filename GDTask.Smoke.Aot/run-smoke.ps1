<#
.SYNOPSIS
    Runs the GDTask smoke suite, first against the JIT build and optionally against an exported AOT binary.

.DESCRIPTION
    The smoke project writes one `[SMOKE]` line per case to its log file and drives the process exit code:
    0 all green, 1 a case failed, 2 a case hung, 3 the runner itself threw.

    Exporting is a manual step: export the project with Native AOT enabled, then point -ExportedExe at the
    produced executable. Nothing here talks to the network or the public repo.

.EXAMPLE
    .\run-smoke.ps1

.EXAMPLE
    .\run-smoke.ps1 -Filter PlayerLoop -ExportedExe .\export\GDTask.Smoke.Aot.exe
#>
param(
    [string] $Godot = $env:GODOT4,
    [string] $Filter,
    [string] $ExportedExe,
    [switch] $SkipBuild
)

$ErrorActionPreference = "Stop"

$projectRoot = $PSScriptRoot
$projectFile = Join-Path $projectRoot "GDTask.Smoke.Aot.csproj"
$logPath = Join-Path ([System.IO.Path]::GetTempPath()) "gdtask-smoke.log"

if (-not $Godot) {
    $candidate = "E:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
    if (Test-Path $candidate) { $Godot = $candidate }
}

if (-not $Godot -or -not (Test-Path $Godot)) {
    throw "Godot editor not found. Set GODOT4 or pass -Godot <path to the .NET console build>."
}

function Invoke-SmokeRun {
    param(
        [string] $Executable,
        [string[]] $Arguments,
        [string] $Label,
        [int] $TimeoutSeconds = 120
    )

    Write-Host "=== $Label ===" -ForegroundColor Cyan
    Remove-Item $logPath -ErrorAction SilentlyContinue

    # Poll instead of -Wait so a binary that never reaches managed code (and therefore never quits) cannot hang the run.
    $process = Start-Process -FilePath $Executable -ArgumentList $Arguments -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)

    while (-not $process.HasExited -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 100 }

    if ($process.HasExited) {
        $process.WaitForExit()
        $process.Refresh()
        $exitCode = $process.ExitCode
    } else {
        $process.Kill()
        $exitCode = 4
        Write-Host "$Label did not exit within ${TimeoutSeconds}s, killed" -ForegroundColor Red
    }

    if ($null -eq $exitCode) { $exitCode = 5 }

    if (Test-Path $logPath) {
        Get-Content $logPath | Where-Object { $_.StartsWith("[SMOKE] ") } | ForEach-Object {
            if ($_ -match '^\[SMOKE\] (FAIL|HANG)') { Write-Host $_ -ForegroundColor Red }
            elseif ($_ -match '^\[SMOKE\] PASS') { Write-Host $_ -ForegroundColor DarkGray }
            else { Write-Host $_ }
        }
        Write-Host "log: $logPath"
    } else {
        Write-Host "no smoke log was written, the process never reached the runner" -ForegroundColor Red
    }

    if ($exitCode -eq 5) { Write-Host "$Label produced no exit code" -ForegroundColor Red }

    $meaning = switch ($exitCode) {
        0 { "all green" }
        1 { "case failure" }
        2 { "case hang" }
        3 { "runner failure" }
        4 { "process timeout" }
        default { "unexpected exit code" }
    }

    Write-Host "$Label exit=$exitCode ($meaning)" -ForegroundColor ($(if ($exitCode -eq 0) { "Green" } else { "Red" }))
    return $exitCode
}

if (-not $SkipBuild) {
    Write-Host "=== build ===" -ForegroundColor Cyan
    & dotnet build $projectFile -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}

$smokeArguments = @("--headless", "--path", $projectRoot, "--")
if ($Filter) { $smokeArguments += "--smoke-filter=$Filter" }
$smokeArguments += "--smoke-log=$logPath"

$result = Invoke-SmokeRun -Executable $Godot -Arguments $smokeArguments -Label "JIT"

if ($ExportedExe) {
    if (-not (Test-Path $ExportedExe)) { throw "exported binary not found: $ExportedExe" }

    $exportedArguments = @("--headless", "--")
    if ($Filter) { $exportedArguments += "--smoke-filter=$Filter" }
    $exportedArguments += "--smoke-log=$logPath"

    $aotResult = Invoke-SmokeRun -Executable $ExportedExe -Arguments $exportedArguments -Label "AOT"
    if ($aotResult -ne 0) { $result = $aotResult }
}

exit $result
