using System;
using System.Collections.Generic;
using System.Threading;

namespace GodotTask;

/// <summary>
/// Provides factory methods for creating <see cref="Channel{T}" /> instances.
/// </summary>
/// <remarks>
/// A channel is a queue whose writer side can be driven from any thread while the reader side awaits items as
/// <see cref="GDTask" />. The channel here is unbounded and admits a single consumer. A wait resumes on the thread
/// that wrote the item or completed the channel, which is often a worker thread, so a consumer that touches the
/// scene tree switches back with <see cref="GDTask.SwitchToMainThread(CancellationToken)" /> first.
/// </remarks>
public static class Channel
{
    /// <summary>
    /// Creates an unbounded channel with a single consumer.
    /// </summary>
    /// <remarks>
    /// The writer side accepts items from any thread and never blocks: <see cref="ChannelWriter{T}.TryWrite" />
    /// always enqueues until the channel is completed. The reader side must only be driven from one place at a
    /// time, reading from it concurrently is not supported.
    /// </remarks>
    /// <typeparam name="T">The type of the items carried by the channel.</typeparam>
    public static Channel<T> CreateSingleConsumerUnbounded<T>() => new SingleConsumerUnboundedChannel<T>();
}

/// <summary>
/// The pair of a <see cref="ChannelReader{TRead}" /> and a <see cref="ChannelWriter{TWrite}" /> that together form
/// a channel.
/// </summary>
/// <typeparam name="TWrite">The type of the items written into the channel.</typeparam>
/// <typeparam name="TRead">The type of the items read out of the channel.</typeparam>
public abstract class Channel<TWrite, TRead>
{
    /// <summary>
    /// Gets the reader side of the channel.
    /// </summary>
    public ChannelReader<TRead> Reader { get; protected set; }

    /// <summary>
    /// Gets the writer side of the channel.
    /// </summary>
    public ChannelWriter<TWrite> Writer { get; protected set; }

    /// <summary>
    /// Implicit operator for converting a channel to its <see cref="Reader" />.
    /// </summary>
    public static implicit operator ChannelReader<TRead>(Channel<TWrite, TRead> channel) => channel.Reader;

    /// <summary>
    /// Implicit operator for converting a channel to its <see cref="Writer" />.
    /// </summary>
    public static implicit operator ChannelWriter<TWrite>(Channel<TWrite, TRead> channel) => channel.Writer;
}

/// <summary>
/// A channel whose writer and reader side share the same item type.
/// </summary>
/// <typeparam name="T">The type of the items carried by the channel.</typeparam>
public abstract class Channel<T> : Channel<T, T>;

/// <summary>
/// The consuming side of a <see cref="Channel{T}" />.
/// </summary>
/// <typeparam name="T">The type of the items carried by the channel.</typeparam>
public abstract class ChannelReader<T>
{
    /// <summary>
    /// Gets a <see cref="GDTask" /> that completes when the channel is completed and every item was read.
    /// </summary>
    /// <remarks>
    /// The task faults with the error passed to <see cref="ChannelWriter{T}.TryComplete" /> when the channel was
    /// completed with one.
    /// </remarks>
    public abstract GDTask Completion { get; }

    /// <summary>
    /// Attempts to read an item out of the channel without waiting.
    /// </summary>
    /// <param name="item">The item that was read, or <see langword="default" /> when the channel is empty.</param>
    /// <returns><see langword="true" /> when an item was available; otherwise, <see langword="false" />.</returns>
    public abstract bool TryRead(out T item);

    /// <summary>
    /// Waits until the channel has an item to read or is completed.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token with which to cancel the wait.</param>
    /// <returns>
    /// <see langword="true" /> when an item may be read, <see langword="false" /> when the channel is completed and
    /// no item is left.
    /// </returns>
    /// <remarks>
    /// The wait faults with the error passed to <see cref="ChannelWriter{T}.TryComplete" /> when the channel was
    /// completed with one and drained. It resumes on the thread that wrote the item or completed the channel, it
    /// does not switch to the main thread.
    /// </remarks>
    public abstract GDTask<bool> WaitToReadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads an item out of the channel, waiting for one when the channel is empty.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token with which to cancel the wait.</param>
    /// <returns>The item that was read.</returns>
    /// <exception cref="ChannelClosedException">The channel was completed and has no item left.</exception>
    public virtual GDTask<T> ReadAsync(CancellationToken cancellationToken = default)
    {
        if (TryRead(out var item)) return GDTask.FromResult(item);

        return ReadAsyncCore(cancellationToken);
    }

    private async GDTask<T> ReadAsyncCore(CancellationToken cancellationToken = default)
    {
        if (await WaitToReadAsync(cancellationToken))
            if (TryRead(out var item))
                return item;

        throw new ChannelClosedException();
    }

    /// <summary>
    /// Reads every item out of the channel as it becomes available.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token with which to cancel the enumeration.</param>
    /// <returns>An awaitable sequence that ends when the channel is completed and drained.</returns>
    public abstract IGDTaskAsyncEnumerable<T> ReadAllAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The producing side of a <see cref="Channel{T}" />.
/// </summary>
/// <typeparam name="T">The type of the items carried by the channel.</typeparam>
public abstract class ChannelWriter<T>
{
    /// <summary>
    /// Attempts to write an item into the channel.
    /// </summary>
    /// <param name="item">The item to write.</param>
    /// <returns><see langword="true" /> when the item was accepted; otherwise, <see langword="false" />.</returns>
    public abstract bool TryWrite(T item);

    /// <summary>
    /// Attempts to complete the channel, waking up any pending read.
    /// </summary>
    /// <param name="error">The error the reader side observes once the channel is drained, or <see langword="null" /> for a clean completion.</param>
    /// <returns><see langword="true" /> when this call completed the channel; otherwise, <see langword="false" />.</returns>
    public abstract bool TryComplete(Exception error = null);

    /// <summary>
    /// Completes the channel, waking up any pending read.
    /// </summary>
    /// <param name="error">The error the reader side observes once the channel is drained, or <see langword="null" /> for a clean completion.</param>
    /// <exception cref="ChannelClosedException">The channel was already completed.</exception>
    public void Complete(Exception error = null)
    {
        if (!TryComplete(error)) throw new ChannelClosedException();
    }
}

/// <summary>
/// The exception that is thrown when an operation is performed on a channel that is already completed.
/// </summary>
public class ChannelClosedException : InvalidOperationException
{
    /// <inheritdoc />
    public ChannelClosedException() : base("Channel is already closed.") { }

    /// <inheritdoc />
    public ChannelClosedException(string message) : base(message) { }

    /// <inheritdoc />
    public ChannelClosedException(Exception innerException) : base("Channel is already closed", innerException) { }

    /// <inheritdoc />
    public ChannelClosedException(string message, Exception innerException) : base(message, innerException) { }
}

sealed class SingleConsumerUnboundedChannel<T> : Channel<T>
{
    private readonly Queue<T> _items;
    private readonly SingleConsumerUnboundedChannelReader _readerSource;
    private bool _closed;
    private GDTask _completedTask;
    private GDTaskCompletionSource _completedTaskSource;

    private Exception _completionError;

    public SingleConsumerUnboundedChannel()
    {
        _items = new();
        Writer = new SingleConsumerUnboundedChannelWriter(this);
        _readerSource = new(this);
        Reader = _readerSource;
    }

    private sealed class SingleConsumerUnboundedChannelWriter(SingleConsumerUnboundedChannel<T> parent) : ChannelWriter<T>
    {
        public override bool TryWrite(T item)
        {
            bool waiting;

            lock (parent._items)
            {
                if (parent._closed)
                    return false;

                parent._items.Enqueue(item);
                waiting = parent._readerSource.IsWaiting;
            }

            if (waiting) parent._readerSource.SignalContinuation();

            return true;
        }

        public override bool TryComplete(Exception error = null)
        {

            lock (parent._items)
            {
                if (parent._closed)
                    return false;
                parent._closed = true;
                var waiting = parent._readerSource.IsWaiting;

                if (parent._items.Count == 0)
                {
                    if (error == null)
                    {
                        if (parent._completedTaskSource != null) parent._completedTaskSource.TrySetResult();
                        else parent._completedTask = GDTask.CompletedTask;
                    }
                    else
                    {
                        if (parent._completedTaskSource != null) parent._completedTaskSource.TrySetException(error);
                        else parent._completedTask = GDTask.FromException(error);
                    }

                    if (waiting) parent._readerSource.SignalCompleted(error);
                }

                parent._completionError = error;
            }

            return true;
        }
    }

    private sealed class SingleConsumerUnboundedChannelReader : ChannelReader<T>, IGDTaskSource<bool>
    {
        private readonly Action<object> _cancellationCallbackDelegate = CancellationCallback;
        private readonly SingleConsumerUnboundedChannel<T> _parent;

        private CancellationToken _cancellationToken;
        private CancellationTokenRegistration _cancellationTokenRegistration;
        private GDTaskCompletionSourceCore<bool> _core;
        internal bool IsWaiting;

        public SingleConsumerUnboundedChannelReader(SingleConsumerUnboundedChannel<T> parent)
        {
            _parent = parent;

            TaskTracker.TrackActiveTask(this, 4);
        }

        public override GDTask Completion
        {
            get
            {
                if (_parent._completedTaskSource != null)
                    return _parent._completedTaskSource.Task;

                if (_parent._closed) return _parent._completedTask;

                _parent._completedTaskSource = new();
                return _parent._completedTaskSource.Task;
            }
        }

        bool IGDTaskSource<bool>.GetResult(short token) => _core.GetResult(token);

        void IGDTaskSource.GetResult(short token) => _core.GetResult(token);

        GDTaskStatus IGDTaskSource.GetStatus(short token) => _core.GetStatus(token);

        void IGDTaskSource.OnCompleted(Action<object> continuation, object state, short token) => _core.OnCompleted(continuation, state, token);

        GDTaskStatus IGDTaskSource.UnsafeGetStatus() => _core.UnsafeGetStatus();

        public override bool TryRead(out T item)
        {
            lock (_parent._items)
            {
                if (_parent._items.Count != 0)
                {
                    item = _parent._items.Dequeue();

                    // complete when all value was consumed.
                    if (_parent._closed && _parent._items.Count == 0)
                    {
                        if (_parent._completionError != null)
                        {
                            if (_parent._completedTaskSource != null) _parent._completedTaskSource.TrySetException(_parent._completionError);
                            else _parent._completedTask = GDTask.FromException(_parent._completionError);
                        }
                        else
                        {
                            if (_parent._completedTaskSource != null) _parent._completedTaskSource.TrySetResult();
                            else _parent._completedTask = GDTask.CompletedTask;
                        }
                    }
                }
                else
                {
                    item = default;
                    return false;
                }
            }

            return true;
        }

        public override GDTask<bool> WaitToReadAsync(CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested) return GDTask.FromCanceled<bool>(cancellationToken);

            lock (_parent._items)
            {
                if (_parent._items.Count != 0) return CompletedTasks.True;

                if (_parent._closed)
                {
                    if (_parent._completionError == null) return CompletedTasks.False;

                    return GDTask.FromException<bool>(_parent._completionError);
                }

                _cancellationTokenRegistration.Dispose();

                _core.Reset();
                IsWaiting = true;

                _cancellationToken = cancellationToken;
                if (_cancellationToken.CanBeCanceled) _cancellationTokenRegistration = _cancellationToken.RegisterWithoutCaptureExecutionContext(_cancellationCallbackDelegate, this);

                return new(this, _core.Version);
            }
        }

        public void SignalContinuation() => _core.TrySetResult(true);

        private void SignalCancellation(CancellationToken cancellationToken)
        {
            TaskTracker.RemoveTracking(this);
            _core.TrySetCanceled(cancellationToken);
        }

        public void SignalCompleted(Exception error)
        {
            TaskTracker.RemoveTracking(this);

            if (error != null)
            {
                _core.TrySetException(error);
            }
            else
            {
                _core.TrySetResult(false);
            }
        }

        public override IGDTaskAsyncEnumerable<T> ReadAllAsync(CancellationToken cancellationToken = default) => new ReadAllAsyncEnumerable(this, cancellationToken);

        private static void CancellationCallback(object state)
        {
            var self = (SingleConsumerUnboundedChannelReader)state;
            self.SignalCancellation(self._cancellationToken);
        }

        private sealed class ReadAllAsyncEnumerable(SingleConsumerUnboundedChannelReader parent, CancellationToken cancellationToken) : IGDTaskAsyncEnumerable<T>, IGDTaskAsyncEnumerator<T>
        {
            private readonly Action<object> _cancellationCallback1Delegate = CancellationCallback1;
            private readonly Action<object> _cancellationCallback2Delegate = CancellationCallback2;
            private readonly CancellationToken _cancellationToken1 = cancellationToken;

            private readonly SingleConsumerUnboundedChannelReader _parent = parent;
            private bool _cacheValue;
            private CancellationToken _cancellationToken2;
            private CancellationTokenRegistration _cancellationTokenRegistration1;
            private CancellationTokenRegistration _cancellationTokenRegistration2;

            private T _current;
            private bool _running;

            public IGDTaskAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            {
                if (_running) throw new InvalidOperationException("Enumerator is already running, does not allow call GetAsyncEnumerator twice.");

                if (_cancellationToken1 != cancellationToken) _cancellationToken2 = cancellationToken;

                if (_cancellationToken1.CanBeCanceled) _cancellationTokenRegistration1 = _cancellationToken1.RegisterWithoutCaptureExecutionContext(_cancellationCallback1Delegate, this);

                if (_cancellationToken2.CanBeCanceled) _cancellationTokenRegistration2 = _cancellationToken2.RegisterWithoutCaptureExecutionContext(_cancellationCallback2Delegate, this);

                _running = true;
                return this;
            }

            public T Current
            {
                get
                {
                    if (_cacheValue) return _current;

                    if (_parent.TryRead(out _current))
                    {
                        _cacheValue = true;
                    }

                    return _current;
                }
            }

            public GDTask<bool> MoveNextAsync()
            {
                _cacheValue = false;

                // A token cancelled before the wait started already ran its callback, and the wait resets the
                // completion source it set, so the cancellation has to be re-read here.
                if (_cancellationToken1.IsCancellationRequested) return GDTask.FromCanceled<bool>(_cancellationToken1);
                if (_cancellationToken2.IsCancellationRequested) return GDTask.FromCanceled<bool>(_cancellationToken2);

                return _parent.WaitToReadAsync(CancellationToken.None); // ok to use None, registered in ctor.
            }

            public GDTask DisposeAsync()
            {
                _cancellationTokenRegistration1.Dispose();
                _cancellationTokenRegistration2.Dispose();
                return default;
            }

            private static void CancellationCallback1(object state)
            {
                var self = (ReadAllAsyncEnumerable)state;
                self._parent.SignalCancellation(self._cancellationToken1);
            }

            private static void CancellationCallback2(object state)
            {
                var self = (ReadAllAsyncEnumerable)state;
                self._parent.SignalCancellation(self._cancellationToken2);
            }
        }
    }
}
