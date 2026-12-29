using System;

namespace GodotTask;

/// <summary>
/// A base class for <see cref="IGDTaskAsyncEnumerator{T}" /> implementations that own a
/// <see cref="GDTaskCompletionSourceCore{TResult}" /> and complete it from <c>OnNext</c>-style callbacks.
/// </summary>
/// <remarks>
/// <para>
/// The derived type completes <see cref="completionSource" /> from whatever thread produces the values and returns
/// <c>new GDTask&lt;bool&gt;(this, completionSource.Version)</c> from <c>MoveNextAsync()</c>. The base class forwards
/// the source members of <see cref="IGDTaskSource{T}" /> to that field, so the enumerator itself is the task source
/// and needs no extra allocation.
/// </para>
/// <para>
/// Derived types must call <see cref="GDTaskCompletionSourceCore{TResult}.Reset" /> before starting the next wait,
/// the same way any other pooled source does.
/// </para>
/// </remarks>
public abstract class MoveNextSource : IGDTaskSource<bool>
{
    /// <summary>
    /// The completion source that backs the <see cref="GDTask{T}" /> handed out while waiting for the next item.
    /// </summary>
    protected GDTaskCompletionSourceCore<bool> completionSource;

    /// <summary>
    /// Gets the result of the wait started by the matching <c>MoveNextAsync()</c> call.
    /// </summary>
    /// <param name="token">Opaque value that was provided to the <see cref="GDTask{T}" />'s constructor.</param>
    /// <returns>The value passed to the completion source.</returns>
    /// <remarks>
    /// This method is used by the compiler to implement the await operator and is not intended to be called directly.
    /// </remarks>
    public bool GetResult(short token)
    {
        return completionSource.GetResult(token);
    }

    /// <summary>
    /// Gets the status of the wait started by the matching <c>MoveNextAsync()</c> call.
    /// </summary>
    /// <param name="token">Opaque value that was provided to the <see cref="GDTask{T}" />'s constructor.</param>
    /// <returns>The status of the wait.</returns>
    /// <remarks>
    /// This method is used by the compiler to implement the await operator and is not intended to be called directly.
    /// </remarks>
    public GDTaskStatus GetStatus(short token)
    {
        return completionSource.GetStatus(token);
    }

    /// <summary>
    /// Schedules the continuation of the wait started by the matching <c>MoveNextAsync()</c> call.
    /// </summary>
    /// <param name="continuation">The continuation to invoke when the wait completes.</param>
    /// <param name="state">The state object to pass to <paramref name="continuation" />.</param>
    /// <param name="token">Opaque value that was provided to the <see cref="GDTask{T}" />'s constructor.</param>
    /// <remarks>
    /// This method is used by the compiler to implement the await operator and is not intended to be called directly.
    /// </remarks>
    public void OnCompleted(Action<object> continuation, object state, short token)
    {
        completionSource.OnCompleted(continuation, state, token);
    }

    /// <summary>
    /// Gets the status of the wait started by the matching <c>MoveNextAsync()</c> call, without validating the token.
    /// </summary>
    /// <returns>The status of the wait.</returns>
    /// <remarks>
    /// This method is used by the compiler to implement the await operator and is not intended to be called directly.
    /// </remarks>
    public GDTaskStatus UnsafeGetStatus()
    {
        return completionSource.UnsafeGetStatus();
    }

    void IGDTaskSource.GetResult(short token)
    {
        completionSource.GetResult(token);
    }

    /// <summary>
    /// Reads the result of <paramref name="awaiter" />, turning a fault into the completion of
    /// <see cref="completionSource" /> instead of letting it escape.
    /// </summary>
    /// <typeparam name="T">The type of the awaited result.</typeparam>
    /// <param name="awaiter">The awaiter of a completed <see cref="GDTask{T}" />.</param>
    /// <param name="result">The result when the awaiter succeeded, otherwise <see langword="default" />.</param>
    /// <returns><see langword="true" /> when the awaiter produced a result; otherwise, <see langword="false" />.</returns>
    /// <remarks>
    /// A derived type that awaits another task inside <c>MoveNextAsync()</c> hands the awaiter here from its
    /// continuation, so the failure surfaces through <see cref="completionSource" /> at the <c>await foreach</c> site.
    /// </remarks>
    protected bool TryGetResult<T>(GDTask<T>.Awaiter awaiter, out T result)
    {
        try
        {
            result = awaiter.GetResult();
            return true;
        }
        catch (Exception ex)
        {
            completionSource.TrySetException(ex);
            result = default;
            return false;
        }
    }

    /// <summary>
    /// Reads the result of <paramref name="awaiter" />, turning a fault into the completion of
    /// <see cref="completionSource" /> instead of letting it escape.
    /// </summary>
    /// <param name="awaiter">The awaiter of a completed <see cref="GDTask" />.</param>
    /// <returns><see langword="true" /> when the awaiter completed successfully; otherwise, <see langword="false" />.</returns>
    /// <remarks>
    /// A derived type that awaits another task inside <c>MoveNextAsync()</c> hands the awaiter here from its
    /// continuation, so the failure surfaces through <see cref="completionSource" /> at the <c>await foreach</c> site.
    /// </remarks>
    protected bool TryGetResult(GDTask.Awaiter awaiter)
    {
        try
        {
            awaiter.GetResult();
            return true;
        }
        catch (Exception ex)
        {
            completionSource.TrySetException(ex);
            return false;
        }
    }
}
