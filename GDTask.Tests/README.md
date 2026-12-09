# GDTask tests

The test suite for [GDTask](https://github.com/Delsin-Yu/GDTask.Nuget). Every case runs inside the Godot runtime, and a default run covers both the JIT runtime and a native AOT build: a case that only passes in one of them is not a passing case.

## Prerequisites

- .NET SDK 10 or later.
- The **.NET build** of the Godot editor, 4.7.x. Point the suite at it with `GODOT4` or `GDTASK_TESTS_GODOT`.
- The export templates matching the editor version (Editor, Manage Export Templates). The default run builds the native binary, so this is needed unless you narrow the run to `GDTASK_TESTS_BACKEND=Jit`.

## Run the suite

Both runtimes, through `dotnet test`:

```powershell
$env:GODOT4 = "C:\path\to\Godot_v4.7.2-stable_mono_win64_console.exe"
dotnet test --solution GDTask.slnx
```

Both runtimes, through the wrapper:

```powershell
.\GDTask.Tests\run-tests.ps1 -Godot "<path to the editor console build>"
```

One runtime, for a faster loop:

```powershell
.\GDTask.Tests\run-tests.ps1 -Godot "<path to the editor console build>" -Jit
.\GDTask.Tests\run-tests.ps1 -Godot "<path to the editor console build>" -Aot

$env:GDTASK_TESTS_BACKEND = "Jit"   # or Aot, or Both (default)
dotnet test --solution GDTask.slnx
```

Each case is reported per runtime, as `Type.Method [JIT]` and `Type.Method [AOT]`. A full run in both runtimes takes about two to three minutes.

## Selecting cases

`dotnet test --filter` and `run-tests.ps1 -Filter` take the same expression:

| Expression | Meaning |
| --- | --- |
| `FullyQualifiedName~Delay` | substring match on `Type.Method` |
| `Name=GDTaskTest_Delay.GDTask_NextFrame_Process [AOT]` | exact node name |
| `GDTaskTest_Deferred\|GDTaskTest_Wait` | either group |
| `Delay&NextFrame` | both terms |
| `Deferred&AOT` | only the AOT instance of those cases |

`~` is a case insensitive substring match, `=` is an exact one, `|` is or and `&` is and. Because the runtime suffix is part of the node name, a plain `AOT` or `JIT` term narrows the run to that runtime.

## Script options

| Option | Meaning |
| --- | --- |
| `-Godot <path>` | editor console build, also read from `GODOT4` / `GDTASK_TESTS_GODOT` |
| `-Filter <expression>` | case selection, syntax above |
| `-Jit` | run only the JIT runtime |
| `-Aot` | run only the native AOT runtime |
| `-ExportPreset <name>` | preset used for the export, default `Windows Desktop` |
| `-Limit <n>` | run only the first n selected cases, on every selected runtime |
| `-MaxFps <n>` | cap the engine frame rate |
| `-TimeoutSeconds <n>` | budget per engine process, default 900 |
| `-Trx` | write a TRX report |
| `-Configuration <name>` | build configuration, default `Debug` |
| `-SkipBuild` | skip the build step |

Passing neither `-Jit` nor `-Aot`, or both, runs both runtimes.

## Environment variables

`dotnet test` needs these instead of script options:

| Variable | Meaning |
| --- | --- |
| `GODOT4`, `GDTASK_TESTS_GODOT` | editor console build |
| `GDTASK_TESTS_BACKEND` | `Both` (default), `Jit` or `Aot` |
| `GDTASK_TESTS_EXPORTED_EXE` | use this binary instead of exporting one |
| `GDTASK_TESTS_EXPORT_PRESET` | export preset, default `Windows Desktop` |
| `GDTASK_TESTS_PROJECT` | Godot project directory, default `GDTask.Tests` |
| `GDTASK_TESTS_TIMEOUT` | budget per engine process in seconds, default 900 |
| `GDTASK_TESTS_LIMIT` | cap on the selected cases |
| `GDTASK_TESTS_MAX_FPS` | engine frame rate cap |

Relative paths resolve against the repository root, so an editor kept inside the repository works from any working directory.

## Results

- Per case, per runtime pass/fail and a summary, exit code `0` when everything passed.
- TRX with `-Trx` or `--report-trx`, written under the runner's `TestResults` directory.
- The engine log path is printed when a case fails or the run dies before reporting.
- Failures name the runtime, so a red run says which half broke.

## Adding a case

```csharp
[TestCase]
public static async Task Something_Works()
{
    await Constants.WaitForTaskReadyAsync();

    Assertions.AssertThat(await SomethingAsync()).IsTrue();
}
```

- The method must be `public`, `static`, parameterless, and return `Task`, `GDTask` or `void`.
- A new case is picked up by every enabled runtime without any registration.
- A method that does not satisfy the signature is reported as the `GDTK001` build warning instead of being silently skipped.

Assertions live in `Testing/Assertions.cs`: `Assertions.AssertThat(value)` with `IsTrue`, `IsFalse`, `IsNull`, `IsNotNull`, `IsEqual`, `IsNotEqual`, `IsSame`, `IsEmpty`, `Contains`, `ContainsExactly` and `IsBetween`, plus the direct `Check` helpers including `Throws` and `ThrowsAsync`.
