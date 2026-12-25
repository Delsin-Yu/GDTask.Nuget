using System;
using System.Collections.Generic;

namespace GodotTask;

/// <summary>
/// Lightweight <see cref="IProgress{T}" /> factory.
/// </summary>
/// <remarks>
/// Unlike <see cref="System.Progress{T}" />, which posts every report to the captured synchronization context,
/// the progress objects created here call the handler synchronously on the thread that reports, and allocate
/// nothing beyond the wrapper itself.
/// </remarks>
public static class Progress
{
    /// <summary>
    /// Creates an <see cref="IProgress{T}" /> that calls the handler synchronously on the reporting thread.
    /// </summary>
    /// <param name="handler">The handler to call on every report, or <see langword="null" /> for one that does nothing.</param>
    /// <typeparam name="T">The type of the progress value.</typeparam>
    /// <returns>A progress object that forwards every report to <paramref name="handler" />.</returns>
    public static IProgress<T> Create<T>(Action<T> handler)
    {
        if (handler == null) return NullProgress<T>.Instance;

        return new AnonymousProgress<T>(handler);
    }

    /// <summary>
    /// Creates an <see cref="IProgress{T}" /> that calls the handler synchronously and skips a report carrying the
    /// same value as the one before it.
    /// </summary>
    /// <param name="handler">The handler to call on every change, or <see langword="null" /> for one that does nothing.</param>
    /// <param name="comparer">The comparer used to tell whether a value changed, or <see langword="null" /> to use <see cref="EqualityComparer{T}.Default" />.</param>
    /// <typeparam name="T">The type of the progress value.</typeparam>
    /// <returns>A progress object that forwards the first report and every value change to <paramref name="handler" />.</returns>
    /// <remarks>
    /// The first report is always forwarded, whatever the comparer says about the default value.
    /// </remarks>
    public static IProgress<T> CreateOnlyValueChanged<T>(Action<T> handler, IEqualityComparer<T> comparer = null)
    {
        if (handler == null) return NullProgress<T>.Instance;

        return new OnlyValueChangedProgress<T>(handler, comparer ?? EqualityComparer<T>.Default);
    }

    private sealed class NullProgress<T> : IProgress<T>
    {
        public static readonly IProgress<T> Instance = new NullProgress<T>();

        private NullProgress() { }

        public void Report(T value) { }
    }

    private sealed class AnonymousProgress<T>(Action<T> action) : IProgress<T>
    {
        public void Report(T value) => action(value);
    }

    private sealed class OnlyValueChangedProgress<T> : IProgress<T>
    {
        private readonly Action<T> _action;
        private readonly IEqualityComparer<T> _comparer;
        private T _latestValue;
        private bool _isFirstCall;

        public OnlyValueChangedProgress(Action<T> action, IEqualityComparer<T> comparer)
        {
            _action = action;
            _comparer = comparer;
            _isFirstCall = true;
        }

        public void Report(T value)
        {
            if (_isFirstCall)
            {
                _isFirstCall = false;
            }
            else if (_comparer.Equals(value, _latestValue))
            {
                return;
            }

            _latestValue = value;
            _action(value);
        }
    }
}
