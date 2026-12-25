using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GDTaskTesting;

namespace GodotTask.Tests;

/// <summary>
/// <c>await foreach</c> has no syntax for a cancellation token, the compiler only picks one up through a
/// <c>WithCancellation</c> method on the source. These cases cover that path and the token reaching the
/// enumerator.
/// </summary>
[TestSuite]
public class GDTaskTest_CancelableAsyncEnumerable
{
    [TestCase, RequireGodotRuntime]
    public static async Task WithCancellation_PassesTheTokenToTheEnumerator()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        var source = new CountingEnumerable(3);
        var items = new List<int>();

        await foreach (var item in source.WithCancellation(cancellationTokenSource.Token)) items.Add(item);

        Assertions.AssertThat(source.EnumeratorToken).IsEqual(cancellationTokenSource.Token);
        Assertions.AssertThat(string.Join(", ", items)).IsEqual("0, 1, 2");
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WithCancellation_CancelledToken_CancelsTheEnumeration()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();
        var source = new CountingEnumerable(3);

        await Check.ThrowsAsync<OperationCanceledException>(
            async () =>
            {
                await foreach (var _ in source.WithCancellation(cancellationTokenSource.Token)) { }
            },
            "an already cancelled token should cancel the enumeration before the first item"
        );
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WithCancellation_CancelMidway_CancelsTheEnumeration()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        var source = new PacedEnumerable(cancellationTokenSource);
        var items = new List<int>();

        await Check.ThrowsAsync<OperationCanceledException>(
            async () =>
            {
                await foreach (var item in source.WithCancellation(cancellationTokenSource.Token)) items.Add(item);
            },
            "cancelling the token while the enumeration waits should cancel the enumeration"
        );

        Assertions.AssertThat(items).ContainsExactly(0);
    }

    [TestCase, RequireGodotRuntime]
    public static async Task WithCancellation_OverWhenEach_EnumeratesTheCompletedTasks()
    {
        await Constants.WaitForTaskReadyAsync();
        using var cancellationTokenSource = new CancellationTokenSource();
        var results = new List<int>();

        await foreach (GDTask<int> task in GDTask.WhenEach(
            GDTask.DelayFrame(5).ContinueWith(() => 1),
            GDTask.DelayFrame(10).ContinueWith(() => 2)
        ).WithCancellation(cancellationTokenSource.Token))
        {
            results.Add(task.GetAwaiter().GetResult());
        }

        Assertions.AssertThat(string.Join(", ", results)).IsEqual("1, 2");
    }

    private sealed class CountingEnumerable(int count) : IGDTaskAsyncEnumerable<int>
    {
        public CancellationToken EnumeratorToken { get; private set; }

        public IGDTaskAsyncEnumerator<int> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            EnumeratorToken = cancellationToken;
            return new Enumerator(count, cancellationToken);
        }

        private sealed class Enumerator(int count, CancellationToken cancellationToken) : IGDTaskAsyncEnumerator<int>
        {
            private int _index = -1;

            public int Current { get; private set; }

            public GDTask<bool> MoveNextAsync()
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_index + 1 >= count) return GDTask.FromResult(false);

                _index++;
                Current = _index;
                return GDTask.FromResult(true);
            }

            public GDTask DisposeAsync() => default;
        }
    }

    /// <summary>
    /// Hands out one item, waits a frame, then cancels the source it was given before handing out the next.
    /// </summary>
    private sealed class PacedEnumerable(CancellationTokenSource cancellationTokenSource) : IGDTaskAsyncEnumerable<int>
    {
        public IGDTaskAsyncEnumerator<int> GetAsyncEnumerator(CancellationToken cancellationToken = default) => new Enumerator(cancellationTokenSource, cancellationToken);

        private sealed class Enumerator(CancellationTokenSource cancellationTokenSource, CancellationToken cancellationToken) : IGDTaskAsyncEnumerator<int>
        {
            private int _index = -1;

            public int Current { get; private set; }

            public async GDTask<bool> MoveNextAsync()
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_index >= 0)
                {
                    await GDTask.Yield();
                    cancellationTokenSource.Cancel();
                    cancellationToken.ThrowIfCancellationRequested();
                }

                _index++;
                Current = _index;
                return true;
            }

            public GDTask DisposeAsync() => default;
        }
    }
}
