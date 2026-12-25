using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace GodotTask;

/// <inheritdoc cref="IAsyncEnumerable{T}" />
public interface IGDTaskAsyncEnumerable<out T>
#if NET9_0_OR_GREATER
    where T : allows ref struct
#endif
{
    /// <inheritdoc cref="IAsyncEnumerable{T}.GetAsyncEnumerator(CancellationToken)" />
    public IGDTaskAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IAsyncEnumerator{T}" />
public interface IGDTaskAsyncEnumerator<out T> : IGDTaskAsyncDisposable
#if NET9_0_OR_GREATER
    where T : allows ref struct
#endif
{
    /// <inheritdoc cref="IAsyncEnumerator{T}.Current" />
    public T Current { get; }

    /// <inheritdoc cref="IAsyncEnumerator{T}.MoveNextAsync()" />
    public GDTask<bool> MoveNextAsync();
}

/// <inheritdoc cref="IAsyncDisposable" />
public interface IGDTaskAsyncDisposable
{
    /// <inheritdoc cref="IAsyncDisposable.DisposeAsync()" />
    public GDTask DisposeAsync();
}

/// <summary>
/// An <see cref="IGDTaskAsyncEnumerable{T}" /> bound to a <see cref="CancellationToken" />.
/// </summary>
/// <remarks>
/// Obtained through <see cref="GDTaskAsyncEnumerableExtensions.WithCancellation{T}" />. The type exists so that
/// <c>await foreach</c> can carry a cancellation token: the compiler looks for a <c>WithCancellation</c> method on
/// the source, then creates the enumerator without arguments on the value that method returned.
/// </remarks>
/// <typeparam name="T">The type of the items produced by the sequence.</typeparam>
[StructLayout(LayoutKind.Auto)]
public readonly struct GDTaskCancelableAsyncEnumerable<T>
#if NET9_0_OR_GREATER
    where T : allows ref struct
#endif
{
    private readonly IGDTaskAsyncEnumerable<T> _enumerable;
    private readonly CancellationToken _cancellationToken;

    internal GDTaskCancelableAsyncEnumerable(IGDTaskAsyncEnumerable<T> enumerable, CancellationToken cancellationToken)
    {
        _enumerable = enumerable;
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    /// Gets an enumerator over the source, created with the bound cancellation token.
    /// </summary>
    public Enumerator GetAsyncEnumerator() => new(_enumerable.GetAsyncEnumerator(_cancellationToken));

    /// <summary>
    /// Enumerates the bound <see cref="IGDTaskAsyncEnumerable{T}" />.
    /// </summary>
    [StructLayout(LayoutKind.Auto)]
    public readonly struct Enumerator : IGDTaskAsyncEnumerator<T>
    {
        private readonly IGDTaskAsyncEnumerator<T> _enumerator;

        internal Enumerator(IGDTaskAsyncEnumerator<T> enumerator)
        {
            _enumerator = enumerator;
        }

        /// <inheritdoc />
        public T Current => _enumerator.Current;

        /// <inheritdoc />
        public GDTask<bool> MoveNextAsync() => _enumerator.MoveNextAsync();

        /// <inheritdoc />
        public GDTask DisposeAsync() => _enumerator.DisposeAsync();
    }
}