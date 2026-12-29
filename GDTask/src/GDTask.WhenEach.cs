using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using GodotTask.Internal;

namespace GodotTask;

public partial struct GDTask
{
    /// <summary>
    /// Creates an <see cref="IGDTaskAsyncEnumerable{T}" /> that yields a <see cref="WhenEachResult{T}" /> for each of the
    /// supplied tasks as those tasks complete.
    /// </summary>
    /// <param name="tasks">The tasks to iterate through when completed.</param>
    /// <typeparam name="T">The type of the result of the tasks.</typeparam>
    /// <returns>An <see cref="IGDTaskAsyncEnumerable{T}" /> for iterating through the completed tasks.</returns>
    /// <remarks>
    /// Each supplied task becomes available to be output via the enumerable once it has completed. The exact order in
    /// which the tasks will become available is not defined.
    /// <para />
    /// A task that faults or is canceled does not interrupt the iteration and does not throw from the iteration itself;
    /// its exception is exposed through <see cref="WhenEachResult{T}.Exception" /> instead, with
    /// <see cref="WhenEachResult{T}.IsFaulted" /> set. A canceled task surfaces an
    /// <see cref="OperationCanceledException" />.
    /// </remarks>
    public static IGDTaskAsyncEnumerable<WhenEachResult<T>> WhenEach<T>(params GDTask<T>[] tasks) => new WhenEachEnumerable<T>(tasks);

    /// <inheritdoc cref="WhenEach{T}(GDTask{T}[])" />
    public static IGDTaskAsyncEnumerable<WhenEachResult<T>> WhenEach<T>(IEnumerable<GDTask<T>> tasks) => new WhenEachEnumerable<T>(tasks);

    /// <summary>
    /// Creates an <see cref="IGDTaskAsyncEnumerable{T}" /> that yields a <see cref="WhenEachResult{T}" /> for each of the
    /// supplied tasks as those tasks complete, with <see cref="AsyncUnit" /> as the result type.
    /// </summary>
    /// <param name="tasks">The tasks to iterate through when completed.</param>
    /// <returns>An <see cref="IGDTaskAsyncEnumerable{T}" /> for iterating through the completed tasks.</returns>
    /// <remarks>
    /// Behaves like <see cref="WhenEach{T}(GDTask{T}[])" />. A task that faults or is canceled does not interrupt the
    /// iteration; its exception is exposed through <see cref="WhenEachResult{T}.Exception" /> instead.
    /// </remarks>
    public static IGDTaskAsyncEnumerable<WhenEachResult<AsyncUnit>> WhenEach(params GDTask[] tasks) => new WhenEachEnumerable(tasks);

    /// <inheritdoc cref="WhenEach(GDTask[])" />
    public static IGDTaskAsyncEnumerable<WhenEachResult<AsyncUnit>> WhenEach(IEnumerable<GDTask> tasks) => new WhenEachEnumerable(tasks);
}

/// <summary>
/// Represents the outcome of a single task yielded by <see cref="GDTask.WhenEach{T}(GDTask{T}[])" />: either the result
/// the task completed with, or the exception it faulted or was canceled with.
/// </summary>
/// <typeparam name="T">The type of the result of the task.</typeparam>
public readonly struct WhenEachResult<T>
{
    /// <summary>
    /// Gets the result of the task when it completed successfully.
    /// </summary>
    public T Result { get; }

    /// <summary>
    /// Gets the exception the task faulted or was canceled with, or <see langword="null" /> when the task completed
    /// successfully. A canceled task surfaces an <see cref="OperationCanceledException" />.
    /// </summary>
    public Exception Exception { get; }

    /// <summary>
    /// Gets whether the task completed successfully without an exception.
    /// </summary>
    public bool IsCompletedSuccessfully => Exception == null;

    /// <summary>
    /// Gets whether the task faulted or was canceled.
    /// </summary>
    public bool IsFaulted => Exception != null;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhenEachResult{T}" /> struct from a successful result.
    /// </summary>
    /// <param name="result">The result the task completed with.</param>
    public WhenEachResult(T result)
    {
        Result = result;
        Exception = null;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="WhenEachResult{T}" /> struct from an exception.
    /// </summary>
    /// <param name="exception">The exception the task faulted or was canceled with.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="exception" /> is <see langword="null" />.</exception>
    public WhenEachResult(Exception exception)
    {
        if (exception == null) throw new ArgumentNullException(nameof(exception));
        Result = default;
        Exception = exception;
    }

    /// <summary>
    /// Rethrows the captured exception, preserving its original stack trace, when the task faulted or was canceled;
    /// otherwise does nothing.
    /// </summary>
    public void TryThrow()
    {
        if (IsFaulted) ExceptionDispatchInfo.Capture(Exception).Throw();
    }

    /// <summary>
    /// Returns the result of the task, or rethrows the captured exception, preserving its original stack trace, when
    /// the task faulted or was canceled.
    /// </summary>
    /// <returns>The result of the task when it completed successfully.</returns>
    public T GetResult()
    {
        if (IsFaulted) ExceptionDispatchInfo.Capture(Exception).Throw();
        return Result;
    }

    /// <summary>
    /// Returns the result of the task as a string when it completed successfully, or a description of the captured
    /// exception when the task faulted or was canceled.
    /// </summary>
    /// <returns>The string representation of this result.</returns>
    public override string ToString()
    {
        if (IsCompletedSuccessfully) return Result?.ToString() ?? "";
        return $"Exception{{{Exception.Message}}}";
    }
}

sealed class WhenEachEnumerable<T>(IEnumerable<GDTask<T>> source) : IGDTaskAsyncEnumerable<WhenEachResult<T>>
{
    public IGDTaskAsyncEnumerator<WhenEachResult<T>> GetAsyncEnumerator(CancellationToken cancellationToken = default) => new Enumerator(source, cancellationToken);

    private sealed class Enumerator(IEnumerable<GDTask<T>> source, CancellationToken cancellationToken) : IGDTaskAsyncEnumerator<WhenEachResult<T>>
    {
        private Channel<WhenEachResult<T>> _channel;
        private IGDTaskAsyncEnumerator<WhenEachResult<T>> _channelEnumerator;
        private int _completeCount;
        private WhenEachState _state;

        public WhenEachResult<T> Current => _channelEnumerator.Current;

        public GDTask<bool> MoveNextAsync()
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (_state == WhenEachState.NotRunning)
            {
                _channel = Channel.CreateSingleConsumerUnbounded<WhenEachResult<T>>();
                _channelEnumerator = _channel.Reader.ReadAllAsync().GetAsyncEnumerator(cancellationToken);
                _state = WhenEachState.Running;

                using var usage = EnumerableExtensions.ToSpan(source, out var span);
                if (span.Length == 0)
                {
                    _state = WhenEachState.Completed;
                    _channel.Writer.TryComplete();
                }

                foreach (var task in span) RunWhenEachTask(this, task, span.Length).Forget();
            }

            return _channelEnumerator.MoveNextAsync();
        }

        public async GDTask DisposeAsync()
        {
            if (_channelEnumerator != null) await _channelEnumerator.DisposeAsync();

            if (_state != WhenEachState.Completed)
            {
                _state = WhenEachState.Completed;
                _channel?.Writer.TryComplete(new OperationCanceledException());
            }
        }

        private static async GDTaskVoid RunWhenEachTask(Enumerator self, GDTask<T> task, int length)
        {
            try
            {
                var result = await task;
                self._channel.Writer.TryWrite(new WhenEachResult<T>(result));
            }
            catch (Exception ex) { self._channel.Writer.TryWrite(new WhenEachResult<T>(ex)); }

            if (Interlocked.Increment(ref self._completeCount) == length)
            {
                self._state = WhenEachState.Completed;
                self._channel.Writer.TryComplete();
            }
        }

        private enum WhenEachState : byte
        {
            NotRunning,
            Running,
            Completed,
        }
    }
}

sealed class WhenEachEnumerable(IEnumerable<GDTask> source) : IGDTaskAsyncEnumerable<WhenEachResult<AsyncUnit>>
{
    public IGDTaskAsyncEnumerator<WhenEachResult<AsyncUnit>> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
        new WhenEachEnumerable<AsyncUnit>(new AsyncUnitTaskEnumerable(source)).GetAsyncEnumerator(cancellationToken);

    private sealed class AsyncUnitTaskEnumerable(IEnumerable<GDTask> source) : IEnumerable<GDTask<AsyncUnit>>
    {
        public IEnumerator<GDTask<AsyncUnit>> GetEnumerator()
        {
            foreach (var task in source) yield return task.AsAsyncUnitGDTask();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
