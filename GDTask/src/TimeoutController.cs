using System;
using System.Threading;
using GodotTask.Internal;

namespace GodotTask;

/// <summary>
/// Provides a reusable timeout, backed by a player loop timer instead of a framework timer.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="CancellationTokenSource" /> cannot be reused once it has been cancelled, so timing out an
/// operation with <see cref="CancellationTokenSource.CancelAfter(TimeSpan)" /> means building a fresh source every round.
/// This controller keeps one source and one <see cref="PlayerLoopTimer" /> alive across rounds instead: a call to
/// <see cref="Timeout(TimeSpan)" /> that lands before the timer fired only restarts that timer, and a fresh source
/// is built only after an actual timeout.
/// </para>
/// <para>
/// Because the countdown runs on the player loop, the callback is invoked on the main thread and follows the
/// chosen <see cref="DelayType" />, so <see cref="DelayType.DeltaTime" /> respects the engine time scale and
/// <see cref="DelayType.Realtime" /> does not.
/// </para>
/// <para>
/// This type is not thread safe. Create it on the main thread and dispose it when the owning object goes away.
/// </para>
/// </remarks>
public sealed class TimeoutController : IDisposable
{
    private static readonly Action<object> CancelCancellationTokenSourceStateDelegate = CancelCancellationTokenSourceState;

    private static void CancelCancellationTokenSourceState(object state)
    {
        var cts = (CancellationTokenSource)state;
        cts.Cancel();
    }

    private readonly DelayType _delayType;
    private readonly CancellationTokenSource _originalLinkCancellationTokenSource;
    private readonly IPlayerLoop _playerLoop;

    private CancellationTokenSource _timeoutSource;
    private CancellationTokenSource _linkedSource;
    private PlayerLoopTimer _timer;
    private bool _isDisposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeoutController" /> class.
    /// </summary>
    /// <param name="delayType">How the elapsed time is measured.</param>
    /// <param name="delayTiming">The player loop timing the countdown runs on.</param>
    public TimeoutController(DelayType delayType = DelayType.DeltaTime, PlayerLoopTiming delayTiming = PlayerLoopTiming.Process)
        : this(delayType, GDTaskScheduler.GetPlayerLoop(delayTiming)) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeoutController" /> class.
    /// </summary>
    /// <param name="delayType">How the elapsed time is measured.</param>
    /// <param name="playerLoop">The player loop the countdown runs on.</param>
    public TimeoutController(DelayType delayType, IPlayerLoop playerLoop)
        : this(null, delayType, playerLoop) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeoutController" /> class linked to an external
    /// <see cref="CancellationTokenSource" />.
    /// </summary>
    /// <param name="linkCancellationTokenSource">A source whose cancellation also cancels every token handed out by this controller.</param>
    /// <param name="delayType">How the elapsed time is measured.</param>
    /// <param name="delayTiming">The player loop timing the countdown runs on.</param>
    public TimeoutController(CancellationTokenSource linkCancellationTokenSource, DelayType delayType = DelayType.DeltaTime, PlayerLoopTiming delayTiming = PlayerLoopTiming.Process)
        : this(linkCancellationTokenSource, delayType, GDTaskScheduler.GetPlayerLoop(delayTiming)) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeoutController" /> class linked to an external
    /// <see cref="CancellationTokenSource" />.
    /// </summary>
    /// <param name="linkCancellationTokenSource">A source whose cancellation also cancels every token handed out by this controller.</param>
    /// <param name="delayType">How the elapsed time is measured.</param>
    /// <param name="playerLoop">The player loop the countdown runs on.</param>
    public TimeoutController(CancellationTokenSource linkCancellationTokenSource, DelayType delayType, IPlayerLoop playerLoop)
    {
        Error.ThrowArgumentNullException(playerLoop, nameof(playerLoop));

        _timeoutSource = new();
        _originalLinkCancellationTokenSource = linkCancellationTokenSource;
        _linkedSource = linkCancellationTokenSource == null ? null : CancellationTokenSource.CreateLinkedTokenSource(_timeoutSource.Token, linkCancellationTokenSource.Token);
        _delayType = delayType;
        _playerLoop = playerLoop;
    }

    /// <summary>
    /// Restarts the countdown and returns the token that will be cancelled when it elapses.
    /// </summary>
    /// <param name="millisecondsTimeout">The timeout, in milliseconds.</param>
    /// <returns>A token that is cancelled when the timeout elapses or the linked source is cancelled.</returns>
    public CancellationToken Timeout(int millisecondsTimeout) => Timeout(TimeSpan.FromMilliseconds(millisecondsTimeout));

    /// <summary>
    /// Restarts the countdown and returns the token that will be cancelled when it elapses.
    /// </summary>
    /// <param name="timeout">The timeout.</param>
    /// <returns>A token that is cancelled when the timeout elapses or the linked source is cancelled.</returns>
    /// <remarks>
    /// A token handed out by an earlier call stays cancelled once it was cancelled. Calling this method again is
    /// the way to start a new round, and it only allocates a new source when the previous round actually timed out.
    /// </remarks>
    public CancellationToken Timeout(TimeSpan timeout)
    {
        if (_isDisposed) throw new ObjectDisposedException(nameof(TimeoutController));

        if (_originalLinkCancellationTokenSource != null && _originalLinkCancellationTokenSource.IsCancellationRequested)
            return _originalLinkCancellationTokenSource.Token;

        // A timed out source stays cancelled forever, so start a new round from a fresh one.
        if (_timeoutSource.IsCancellationRequested)
        {
            _timeoutSource.Dispose();
            _timeoutSource = new();

            if (_linkedSource != null)
            {
                _linkedSource.Cancel();
                _linkedSource.Dispose();
                _linkedSource = CancellationTokenSource.CreateLinkedTokenSource(_timeoutSource.Token, _originalLinkCancellationTokenSource.Token);
            }

            _timer?.Dispose();
            _timer = null;
        }

        var useSource = _linkedSource != null ? _linkedSource : _timeoutSource;
        var token = useSource.Token;

        if (_timer == null)
            // The timer cancels the timeout source when it elapses, which cancels the linked source as well, and
            // it stops by itself once the token it watches is cancelled.
            _timer = PlayerLoopTimer.StartNew(timeout, false, _delayType, _playerLoop, token, CancelCancellationTokenSourceStateDelegate, _timeoutSource);
        else
            _timer.Restart(timeout);

        return token;
    }

    /// <summary>
    /// Gets whether the current round was cancelled by the timeout instead of by the linked source.
    /// </summary>
    /// <returns><see langword="true" /> when the timeout elapsed; otherwise, <see langword="false" />.</returns>
    public bool IsTimeout() => _timeoutSource.IsCancellationRequested;

    /// <summary>
    /// Stops the countdown without cancelling the token already handed out.
    /// </summary>
    public void Reset() => _timer?.Stop();

    /// <summary>
    /// Releases the timer and the cancellation sources, cancelling a pending token on the way.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed) return;

        try
        {
            _timer?.Dispose();
            _timeoutSource.Cancel();
            _timeoutSource.Dispose();

            if (_linkedSource != null)
            {
                _linkedSource.Cancel();
                _linkedSource.Dispose();
            }
        }
        finally
        {
            _isDisposed = true;
        }
    }
}
