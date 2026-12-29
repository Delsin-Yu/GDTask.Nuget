## 4.0.0
- Breaking: `GDTask.WhenEach` now yields a `WhenEachResult<T>` instead of the completed task, aligned with UniTask 2.5. The return types changed from `IGDTaskAsyncEnumerable<GDTask<T>>` / `IGDTaskAsyncEnumerable<GDTask>` to `IGDTaskAsyncEnumerable<WhenEachResult<T>>` and `IGDTaskAsyncEnumerable<WhenEachResult<AsyncUnit>>`.
  - Migration: replace `await foreach (var task in GDTask.WhenEach(...)) await task;` with `await foreach (var result in GDTask.WhenEach(...)) result.GetResult();`.
- Added `WhenEachResult<T>` with `Result`, `Exception`, `IsCompletedSuccessfully`, `IsFaulted`, `TryThrow()`, `GetResult()`, and constructors from a result or an exception.
- A task that faults or is canceled no longer interrupts the `WhenEach` iteration or throws from it; its exception is exposed through `WhenEachResult<T>.Exception` (`IsFaulted` is `true`), and cancellation surfaces as an `OperationCanceledException`.

## 3.3.0
- Added `net11.0` as a native target framework alongside net6.0 through net10.0; the package now ships a `lib/net11.0` asset.
- Fixed native AOT builds hanging on the first `await` of a player loop API: the player loop script classes now declare their reflection needs, so trimming keeps the members the engine dispatches to, and no `<TrimmerRootAssembly>` entry for `GDTask` is required (fixes [#60](https://github.com/Delsin-Yu/GDTask.Nuget/issues/60)).

## 3.2.1
- Fixed `TaskTracker` / `TypePrinter` throwing `ArgumentOutOfRangeException` when formatting async state machines declared in generic containing types (fixes [#57](https://github.com/Delsin-Yu/GDTask.Nuget/issues/57)).

## 3.2.0
- Restored public access to `AutoResetGDTaskCompletionSource` and `AutoResetGDTaskCompletionSource<T>` (fixes [#55](https://github.com/Delsin-Yu/GDTask.Nuget/issues/55)).
- Public surface is `Create()`, `Task`, and `TrySet*` only.
- Awaiter members (`GetResult` / `GetStatus` / `OnCompleted` / `UnsafeGetStatus`), `CreateFrom*` factories, and pool-internal `NextNode` remain non-public.

## 3.1.0
- Added `ContinueWithVoid` overloads on `GDTask` and `GDTask<T>` as fire-and-forget alternatives to `ContinueWith` that return `void` instead of `GDTask`, eliminating the need for `.Forget()`.
  - `GDTask.ContinueWithVoid(Action)`
  - `GDTask.ContinueWithVoid(Func<GDTaskVoid>)`
  - `GDTask<T>.ContinueWithVoid(Action<T>)`
  - `GDTask<T>.ContinueWithVoid(Action)`
  - `GDTask<T>.ContinueWithVoid(Func<T, GDTaskVoid>)`
  - `GDTask<T>.ContinueWithVoid(Func<GDTaskVoid>)

## 3.0.0
- Breaking: `AsyncTriggers` are no longer included in the main GDTask package.
- Breaking: non-generic object-state overloads of `RunOnThreadPool` were removed; use the generic `TState` overloads instead.
  - Changed `GDTask.WhenAll` to wait for every input before completing.
  - Changed `GDTask.WhenAny` and `GDTask.WhenEach` semantics to better align with Microsoft's official `Task.WhenAny` and `Task.WhenEach` behavior.
- Added `IPlayerLoop`-based overloads across scheduling, delay, timeout, cancellation, and waiting APIs.
- Added simpler `CancellationToken` overloads for `GDTask.WaitUntil`, `GDTask.WaitWhile`, `GDTask.Delay`, and `GDTask.DelayFrame`.
- Added collection-friendly coordination improvements, including broader `IEnumerable` support for `GDTask.WhenAll` and `GDTask.WhenAny`, plus shorthand await support for task collections.
- Added public pool configuration through `TaskPool.MaxPoolSize`.
- Fixed `GDTask.WhenEach`, `SwitchToMainThread`, `TimeoutWithoutException`, `AsyncLazy`, and `GDTaskCompletionSource` semantics in edge-case and concurrency scenarios.
