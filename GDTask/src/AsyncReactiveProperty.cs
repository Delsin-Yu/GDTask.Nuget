using System;
using System.Threading;

namespace GodotTask;

/// <summary>
/// A read-only value that publishes its changes as an <see cref="IGDTaskAsyncEnumerable{T}" />.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>
/// Ported from UniTask's <c>IReadOnlyAsyncReactiveProperty&lt;T&gt;</c>. Every subscriber observes the value it had
/// when it subscribed, then each later change, until the property is disposed.
/// </remarks>
public interface IReadOnlyAsyncReactiveProperty<T> : IGDTaskAsyncEnumerable<T>
{
    /// <summary>
    /// Gets the value the property currently holds.
    /// </summary>
    T Value { get; }

    /// <summary>
    /// Gets an <see cref="IGDTaskAsyncEnumerable{T}" /> over the changes only: the enumerator starts with the next
    /// change instead of with the value the property already holds.
    /// </summary>
    /// <returns>An enumerable that skips the current value.</returns>
    IGDTaskAsyncEnumerable<T> WithoutCurrent();

    /// <summary>
    /// Waits for the next change of the value.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token with which to cancel the wait.</param>
    /// <returns>The value the property was set to.</returns>
    /// <remarks>
    /// The wait is canceled when the property is disposed before a new value arrives.
    /// </remarks>
    GDTask<T> WaitAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// A value that publishes its changes as an <see cref="IGDTaskAsyncEnumerable{T}" /> and can be written by its owner.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
public interface IAsyncReactiveProperty<T> : IReadOnlyAsyncReactiveProperty<T>
{
    /// <summary>
    /// Gets or sets the value the property currently holds. Setting it publishes the new value to every subscriber.
    /// </summary>
    new T Value { get; set; }
}

/// <summary>
/// A value whose every change is published to its subscribers as an <see cref="IGDTaskAsyncEnumerable{T}" />, the
/// GDTask counterpart of UniTask's <c>AsyncReactiveProperty&lt;T&gt;</c>.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>
/// <para>
/// Setting <see cref="Value" /> stores the value and notifies every enumerator and every pending
/// <see cref="WaitAsync" /> synchronously, on the thread that set it.
/// </para>
/// <para>
/// An enumerator receives the value the property holds when the enumeration starts, then each change, and ends when
/// <see cref="Dispose" /> is called. Use <see cref="WithoutCurrent" /> to wait for changes only.
/// </para>
/// <para>
/// The instance is not thread safe: it is intended to be written from the main thread, the thread that also runs the
/// player loop, so a subscriber that resumes on the writing thread sees a value in the order it was set.
/// </para>
/// </remarks>
[Serializable]
public class AsyncReactiveProperty<T> : IAsyncReactiveProperty<T>, IDisposable
{
    private TriggerEvent<T> _triggerEvent;
    private T _latestValue;

    /// <summary>
    /// Gets or sets the value the property currently holds. Setting it publishes the new value to every subscriber.
    /// </summary>
    public T Value
    {
        get
        {
            return _latestValue;
        }
        set
        {
            _latestValue = value;
            _triggerEvent.SetResult(value);
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AsyncReactiveProperty{T}" /> class.
    /// </summary>
    /// <param name="value">The value the property starts with.</param>
    public AsyncReactiveProperty(T value)
    {
        _latestValue = value;
        _triggerEvent = default;
    }

    /// <inheritdoc />
    public IGDTaskAsyncEnumerable<T> WithoutCurrent()
    {
        return new WithoutCurrentEnumerable(this);
    }

    /// <inheritdoc />
    public IGDTaskAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        return new Enumerator(this, cancellationToken, true);
    }

    /// <summary>
    /// Completes every enumerator and cancels every pending <see cref="WaitAsync" />, so the property publishes no
    /// further value.
    /// </summary>
    public void Dispose()
    {
        _triggerEvent.SetCompleted();
    }

    /// <summary>
    /// Converts the property to the value it currently holds.
    /// </summary>
    /// <param name="value">The property to read.</param>
    /// <returns>The value the property currently holds.</returns>
    public static implicit operator T(AsyncReactiveProperty<T> value)
    {
        return value.Value;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        if (IsValueType) return _latestValue.ToString();
        return _latestValue?.ToString();
    }

    /// <inheritdoc />
    public GDTask<T> WaitAsync(CancellationToken cancellationToken = default)
    {
        return new GDTask<T>(WaitAsyncSource.Create(this, cancellationToken, out var token), token);
    }

    private static readonly bool IsValueType;

    static AsyncReactiveProperty()
    {
        IsValueType = typeof(T).IsValueType;
    }

    private sealed class WaitAsyncSource : IGDTaskSource<T>, ITriggerHandler<T>, ITaskPoolNode<WaitAsyncSource>
    {
        private static readonly Action<object> CancellationCallback = CancellationCallbackCore;

        private static TaskPool<WaitAsyncSource> _pool;
        private WaitAsyncSource _nextNode;
        ref WaitAsyncSource ITaskPoolNode<WaitAsyncSource>.NextNode => ref _nextNode;

        private AsyncReactiveProperty<T> _parent;
        private CancellationToken _cancellationToken;
        private CancellationTokenRegistration _cancellationTokenRegistration;
        private GDTaskCompletionSourceCore<T> _core;

        private WaitAsyncSource()
        {
        }

        public static IGDTaskSource<T> Create(AsyncReactiveProperty<T> parent, CancellationToken cancellationToken, out short token)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return AutoResetGDTaskCompletionSource<T>.CreateFromCanceled(cancellationToken, out token);
            }

            if (!_pool.TryPop(out var result))
            {
                result = new();
            }

            result._parent = parent;
            result._cancellationToken = cancellationToken;

            if (cancellationToken.CanBeCanceled)
            {
                result._cancellationTokenRegistration = cancellationToken.RegisterWithoutCaptureExecutionContext(CancellationCallback, result);
            }

            result._parent._triggerEvent.Add(result);

            TaskTracker.TrackActiveTask(result, 3);

            token = result._core.Version;
            return result;
        }

        private bool TryReturn()
        {
            TaskTracker.RemoveTracking(this);
            _core.Reset();
            _cancellationTokenRegistration.Dispose();
            _cancellationTokenRegistration = default;
            _parent._triggerEvent.Remove(this);
            _parent = null;
            _cancellationToken = default;
            return _pool.TryPush(this);
        }

        private static void CancellationCallbackCore(object state)
        {
            var self = (WaitAsyncSource)state;
            self.OnCanceled(self._cancellationToken);
        }

        // IGDTaskSource

        public T GetResult(short token)
        {
            try
            {
                return _core.GetResult(token);
            }
            finally
            {
                TryReturn();
            }
        }

        void IGDTaskSource.GetResult(short token)
        {
            GetResult(token);
        }

        public void OnCompleted(Action<object> continuation, object state, short token)
        {
            _core.OnCompleted(continuation, state, token);
        }

        public GDTaskStatus GetStatus(short token)
        {
            return _core.GetStatus(token);
        }

        public GDTaskStatus UnsafeGetStatus()
        {
            return _core.UnsafeGetStatus();
        }

        // ITriggerHandler

        ITriggerHandler<T> ITriggerHandler<T>.Prev { get; set; }
        ITriggerHandler<T> ITriggerHandler<T>.Next { get; set; }

        public void OnCanceled(CancellationToken cancellationToken)
        {
            _core.TrySetCanceled(cancellationToken);
        }

        public void OnCompleted()
        {
            // Complete as Cancel.
            _core.TrySetCanceled(CancellationToken.None);
        }

        public void OnError(Exception ex)
        {
            _core.TrySetException(ex);
        }

        public void OnNext(T value)
        {
            _core.TrySetResult(value);
        }
    }

    private sealed class WithoutCurrentEnumerable : IGDTaskAsyncEnumerable<T>
    {
        private readonly AsyncReactiveProperty<T> _parent;

        public WithoutCurrentEnumerable(AsyncReactiveProperty<T> parent)
        {
            _parent = parent;
        }

        public IGDTaskAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            return new Enumerator(_parent, cancellationToken, false);
        }
    }

    private sealed class Enumerator : MoveNextSource, IGDTaskAsyncEnumerator<T>, ITriggerHandler<T>
    {
        private static readonly Action<object> CancellationCallback = CancellationCallbackCore;

        private readonly AsyncReactiveProperty<T> _parent;
        private readonly CancellationToken _cancellationToken;
        private readonly CancellationTokenRegistration _cancellationTokenRegistration;
        private T _value;
        private bool _isDisposed;
        private bool _firstCall;

        public Enumerator(AsyncReactiveProperty<T> parent, CancellationToken cancellationToken, bool publishCurrentValue)
        {
            _parent = parent;
            _cancellationToken = cancellationToken;
            _firstCall = publishCurrentValue;

            parent._triggerEvent.Add(this);
            TaskTracker.TrackActiveTask(this, 3);

            if (cancellationToken.CanBeCanceled)
            {
                _cancellationTokenRegistration = cancellationToken.RegisterWithoutCaptureExecutionContext(CancellationCallback, this);
            }
        }

        public T Current => _value;

        ITriggerHandler<T> ITriggerHandler<T>.Prev { get; set; }
        ITriggerHandler<T> ITriggerHandler<T>.Next { get; set; }

        public GDTask<bool> MoveNextAsync()
        {
            // raise latest value on first call.
            if (_firstCall)
            {
                _firstCall = false;
                _value = _parent.Value;
                return CompletedTasks.True;
            }

            completionSource.Reset();
            return new(this, completionSource.Version);
        }

        public GDTask DisposeAsync()
        {
            if (!_isDisposed)
            {
                _isDisposed = true;
                TaskTracker.RemoveTracking(this);
                completionSource.TrySetCanceled(_cancellationToken);
                _parent._triggerEvent.Remove(this);
            }

            return default;
        }

        public void OnNext(T value)
        {
            _value = value;
            completionSource.TrySetResult(true);
        }

        public void OnCanceled(CancellationToken cancellationToken)
        {
            DisposeAsync().Forget();
        }

        public void OnCompleted()
        {
            completionSource.TrySetResult(false);
        }

        public void OnError(Exception ex)
        {
            completionSource.TrySetException(ex);
        }

        private static void CancellationCallbackCore(object state)
        {
            var self = (Enumerator)state;
            self.DisposeAsync().Forget();
        }
    }
}

/// <summary>
/// A read-only view over a value that is driven by an <see cref="IGDTaskAsyncEnumerable{T}" />: it consumes the
/// source in the background and publishes every item it receives, the GDTask counterpart of UniTask's
/// <c>ReadOnlyAsyncReactiveProperty&lt;T&gt;</c>.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>
/// Obtain an instance through <see cref="StateExtensions.ToReadOnlyAsyncReactiveProperty{T}(IGDTaskAsyncEnumerable{T}, CancellationToken)" />
/// rather than constructing it directly. A subscriber gets the value the property holds when the enumeration starts,
/// then each item the source produces, and the enumeration ends when the source completes or the property is
/// disposed.
/// </remarks>
public class ReadOnlyAsyncReactiveProperty<T> : IReadOnlyAsyncReactiveProperty<T>, IDisposable
{
    private TriggerEvent<T> _triggerEvent;

    private T _latestValue;
    private IGDTaskAsyncEnumerator<T> _enumerator;

    /// <inheritdoc />
    public T Value
    {
        get
        {
            return _latestValue;
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyAsyncReactiveProperty{T}" /> class that starts consuming
    /// <paramref name="source" /> immediately.
    /// </summary>
    /// <param name="initialValue">The value the property holds until the source produces its first item.</param>
    /// <param name="source">The source whose items are published.</param>
    /// <param name="cancellationToken">The cancellation token with which to stop consuming the source.</param>
    public ReadOnlyAsyncReactiveProperty(T initialValue, IGDTaskAsyncEnumerable<T> source, CancellationToken cancellationToken)
    {
        _latestValue = initialValue;
        ConsumeEnumerator(source, cancellationToken).Forget();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyAsyncReactiveProperty{T}" /> class that starts consuming
    /// <paramref name="source" /> immediately.
    /// </summary>
    /// <param name="source">The source whose items are published.</param>
    /// <param name="cancellationToken">The cancellation token with which to stop consuming the source.</param>
    public ReadOnlyAsyncReactiveProperty(IGDTaskAsyncEnumerable<T> source, CancellationToken cancellationToken)
    {
        ConsumeEnumerator(source, cancellationToken).Forget();
    }

    private async GDTaskVoid ConsumeEnumerator(IGDTaskAsyncEnumerable<T> source, CancellationToken cancellationToken)
    {
        _enumerator = source.GetAsyncEnumerator(cancellationToken);
        try
        {
            while (await _enumerator.MoveNextAsync())
            {
                var value = _enumerator.Current;
                _latestValue = value;
                _triggerEvent.SetResult(value);
            }
        }
        finally
        {
            await _enumerator.DisposeAsync();
            _enumerator = null;
        }
    }

    /// <inheritdoc />
    public IGDTaskAsyncEnumerable<T> WithoutCurrent()
    {
        return new WithoutCurrentEnumerable(this);
    }

    /// <inheritdoc />
    public IGDTaskAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        return new Enumerator(this, cancellationToken, true);
    }

    /// <summary>
    /// Stops consuming the source and completes every enumerator, so the property publishes no further value.
    /// </summary>
    public void Dispose()
    {
        if (_enumerator != null)
        {
            _enumerator.DisposeAsync().Forget();
        }

        _triggerEvent.SetCompleted();
    }

    /// <summary>
    /// Converts the property to the value it currently holds.
    /// </summary>
    /// <param name="value">The property to read.</param>
    /// <returns>The value the property currently holds.</returns>
    public static implicit operator T(ReadOnlyAsyncReactiveProperty<T> value)
    {
        return value.Value;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        if (IsValueType) return _latestValue.ToString();
        return _latestValue?.ToString();
    }

    /// <inheritdoc />
    public GDTask<T> WaitAsync(CancellationToken cancellationToken = default)
    {
        return new GDTask<T>(WaitAsyncSource.Create(this, cancellationToken, out var token), token);
    }

    private static readonly bool IsValueType;

    static ReadOnlyAsyncReactiveProperty()
    {
        IsValueType = typeof(T).IsValueType;
    }

    private sealed class WaitAsyncSource : IGDTaskSource<T>, ITriggerHandler<T>, ITaskPoolNode<WaitAsyncSource>
    {
        private static readonly Action<object> CancellationCallback = CancellationCallbackCore;

        private static TaskPool<WaitAsyncSource> _pool;
        private WaitAsyncSource _nextNode;
        ref WaitAsyncSource ITaskPoolNode<WaitAsyncSource>.NextNode => ref _nextNode;

        private ReadOnlyAsyncReactiveProperty<T> _parent;
        private CancellationToken _cancellationToken;
        private CancellationTokenRegistration _cancellationTokenRegistration;
        private GDTaskCompletionSourceCore<T> _core;

        private WaitAsyncSource()
        {
        }

        public static IGDTaskSource<T> Create(ReadOnlyAsyncReactiveProperty<T> parent, CancellationToken cancellationToken, out short token)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return AutoResetGDTaskCompletionSource<T>.CreateFromCanceled(cancellationToken, out token);
            }

            if (!_pool.TryPop(out var result))
            {
                result = new();
            }

            result._parent = parent;
            result._cancellationToken = cancellationToken;

            if (cancellationToken.CanBeCanceled)
            {
                result._cancellationTokenRegistration = cancellationToken.RegisterWithoutCaptureExecutionContext(CancellationCallback, result);
            }

            result._parent._triggerEvent.Add(result);

            TaskTracker.TrackActiveTask(result, 3);

            token = result._core.Version;
            return result;
        }

        private bool TryReturn()
        {
            TaskTracker.RemoveTracking(this);
            _core.Reset();
            _cancellationTokenRegistration.Dispose();
            _cancellationTokenRegistration = default;
            _parent._triggerEvent.Remove(this);
            _parent = null;
            _cancellationToken = default;
            return _pool.TryPush(this);
        }

        private static void CancellationCallbackCore(object state)
        {
            var self = (WaitAsyncSource)state;
            self.OnCanceled(self._cancellationToken);
        }

        // IGDTaskSource

        public T GetResult(short token)
        {
            try
            {
                return _core.GetResult(token);
            }
            finally
            {
                TryReturn();
            }
        }

        void IGDTaskSource.GetResult(short token)
        {
            GetResult(token);
        }

        public void OnCompleted(Action<object> continuation, object state, short token)
        {
            _core.OnCompleted(continuation, state, token);
        }

        public GDTaskStatus GetStatus(short token)
        {
            return _core.GetStatus(token);
        }

        public GDTaskStatus UnsafeGetStatus()
        {
            return _core.UnsafeGetStatus();
        }

        // ITriggerHandler

        ITriggerHandler<T> ITriggerHandler<T>.Prev { get; set; }
        ITriggerHandler<T> ITriggerHandler<T>.Next { get; set; }

        public void OnCanceled(CancellationToken cancellationToken)
        {
            _core.TrySetCanceled(cancellationToken);
        }

        public void OnCompleted()
        {
            // Complete as Cancel.
            _core.TrySetCanceled(CancellationToken.None);
        }

        public void OnError(Exception ex)
        {
            _core.TrySetException(ex);
        }

        public void OnNext(T value)
        {
            _core.TrySetResult(value);
        }
    }

    private sealed class WithoutCurrentEnumerable : IGDTaskAsyncEnumerable<T>
    {
        private readonly ReadOnlyAsyncReactiveProperty<T> _parent;

        public WithoutCurrentEnumerable(ReadOnlyAsyncReactiveProperty<T> parent)
        {
            _parent = parent;
        }

        public IGDTaskAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            return new Enumerator(_parent, cancellationToken, false);
        }
    }

    private sealed class Enumerator : MoveNextSource, IGDTaskAsyncEnumerator<T>, ITriggerHandler<T>
    {
        private static readonly Action<object> CancellationCallback = CancellationCallbackCore;

        private readonly ReadOnlyAsyncReactiveProperty<T> _parent;
        private readonly CancellationToken _cancellationToken;
        private readonly CancellationTokenRegistration _cancellationTokenRegistration;
        private T _value;
        private bool _isDisposed;
        private bool _firstCall;

        public Enumerator(ReadOnlyAsyncReactiveProperty<T> parent, CancellationToken cancellationToken, bool publishCurrentValue)
        {
            _parent = parent;
            _cancellationToken = cancellationToken;
            _firstCall = publishCurrentValue;

            parent._triggerEvent.Add(this);
            TaskTracker.TrackActiveTask(this, 3);

            if (cancellationToken.CanBeCanceled)
            {
                _cancellationTokenRegistration = cancellationToken.RegisterWithoutCaptureExecutionContext(CancellationCallback, this);
            }
        }

        public T Current => _value;

        ITriggerHandler<T> ITriggerHandler<T>.Prev { get; set; }
        ITriggerHandler<T> ITriggerHandler<T>.Next { get; set; }

        public GDTask<bool> MoveNextAsync()
        {
            // raise latest value on first call.
            if (_firstCall)
            {
                _firstCall = false;
                _value = _parent.Value;
                return CompletedTasks.True;
            }

            completionSource.Reset();
            return new(this, completionSource.Version);
        }

        public GDTask DisposeAsync()
        {
            if (!_isDisposed)
            {
                _isDisposed = true;
                TaskTracker.RemoveTracking(this);
                completionSource.TrySetCanceled(_cancellationToken);
                _parent._triggerEvent.Remove(this);
            }

            return default;
        }

        public void OnNext(T value)
        {
            _value = value;
            completionSource.TrySetResult(true);
        }

        public void OnCanceled(CancellationToken cancellationToken)
        {
            DisposeAsync().Forget();
        }

        public void OnCompleted()
        {
            completionSource.TrySetResult(false);
        }

        public void OnError(Exception ex)
        {
            completionSource.TrySetException(ex);
        }

        private static void CancellationCallbackCore(object state)
        {
            var self = (Enumerator)state;
            self.DisposeAsync().Forget();
        }
    }
}

/// <summary>
/// Extensions that turn an <see cref="IGDTaskAsyncEnumerable{T}" /> into a
/// <see cref="ReadOnlyAsyncReactiveProperty{T}" />.
/// </summary>
public static class StateExtensions
{
    /// <summary>
    /// Starts consuming <paramref name="source" /> and returns a property that publishes every item it produces.
    /// </summary>
    /// <typeparam name="T">The type of the items produced by the source.</typeparam>
    /// <param name="source">The source to consume.</param>
    /// <param name="cancellationToken">The cancellation token with which to stop consuming the source.</param>
    /// <returns>The property that publishes the items of <paramref name="source" />.</returns>
    public static ReadOnlyAsyncReactiveProperty<T> ToReadOnlyAsyncReactiveProperty<T>(this IGDTaskAsyncEnumerable<T> source, CancellationToken cancellationToken)
    {
        return new(source, cancellationToken);
    }

    /// <summary>
    /// Starts consuming <paramref name="source" /> and returns a property that holds
    /// <paramref name="initialValue" /> until the source produces its first item.
    /// </summary>
    /// <typeparam name="T">The type of the items produced by the source.</typeparam>
    /// <param name="source">The source to consume.</param>
    /// <param name="initialValue">The value the property holds until the source produces its first item.</param>
    /// <param name="cancellationToken">The cancellation token with which to stop consuming the source.</param>
    /// <returns>The property that publishes the items of <paramref name="source" />.</returns>
    public static ReadOnlyAsyncReactiveProperty<T> ToReadOnlyAsyncReactiveProperty<T>(this IGDTaskAsyncEnumerable<T> source, T initialValue, CancellationToken cancellationToken)
    {
        return new(initialValue, source, cancellationToken);
    }
}
