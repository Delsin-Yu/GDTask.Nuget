using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GodotTask;

/// <summary>
/// Provides extensions methods for <see cref="IGDTaskAsyncEnumerable{T}" /> and <see cref="IAsyncEnumerable{T}" />.
/// </summary>
public static class GDTaskAsyncEnumerableExtensions
{
    /// <summary>
    /// Converts the <see cref="IAsyncEnumerable{T}" /> to an <see cref="IGDTaskAsyncEnumerable{T}" />.
    /// </summary>
    public static IGDTaskAsyncEnumerable<T> AsGDTaskAsyncEnumerable<T>(this IAsyncEnumerable<T> source) => new AsyncEnumerableToGDTaskAsyncEnumerable<T>(source);

    /// <summary>
    /// Converts the <see cref="IGDTaskAsyncEnumerable{T}" /> to an <see cref="IAsyncEnumerable{T}" />.
    /// </summary>
    public static IAsyncEnumerable<T> AsAsyncEnumerable<T>(this IGDTaskAsyncEnumerable<T> source) => new GDTaskAsyncEnumerableToAsyncEnumerable<T>(source);

    /// <summary>
    /// Binds a <see cref="CancellationToken" /> to the <see cref="IGDTaskAsyncEnumerable{T}" /> so that an
    /// <c>await foreach</c> over it can be cancelled.
    /// </summary>
    /// <param name="source">The source sequence to enumerate.</param>
    /// <param name="cancellationToken">The cancellation token handed to <see cref="IGDTaskAsyncEnumerable{T}.GetAsyncEnumerator" />.</param>
    /// <typeparam name="T">The type of the items produced by the sequence.</typeparam>
    /// <returns>
    /// A value the compiler can enumerate, created with <paramref name="cancellationToken" />.
    /// </returns>
    public static GDTaskCancelableAsyncEnumerable<T> WithCancellation<T>(this IGDTaskAsyncEnumerable<T> source, CancellationToken cancellationToken)
#if NET9_0_OR_GREATER
        where T : allows ref struct
#endif
        => new(source, cancellationToken);

    private sealed class AsyncEnumerableToGDTaskAsyncEnumerable<T>(IAsyncEnumerable<T> source) : IGDTaskAsyncEnumerable<T>
    {
        public IGDTaskAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) => new Enumerator(source.GetAsyncEnumerator(cancellationToken));

        private sealed class Enumerator(IAsyncEnumerator<T> enumerator) : IGDTaskAsyncEnumerator<T>
        {
            public T Current => enumerator.Current;

            public async GDTask DisposeAsync() => await enumerator.DisposeAsync();

            public async GDTask<bool> MoveNextAsync() => await enumerator.MoveNextAsync();
        }
    }

    private sealed class GDTaskAsyncEnumerableToAsyncEnumerable<T>(IGDTaskAsyncEnumerable<T> source) : IAsyncEnumerable<T>
    {
        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) => new Enumerator(source.GetAsyncEnumerator(cancellationToken));

        private sealed class Enumerator(IGDTaskAsyncEnumerator<T> enumerator) : IAsyncEnumerator<T>
        {
            public T Current => enumerator.Current;

            public ValueTask DisposeAsync() => enumerator.DisposeAsync().AsValueTask();

            public ValueTask<bool> MoveNextAsync() => enumerator.MoveNextAsync().AsValueTask();
        }
    }
}