using System;
using System.Collections.Generic;

namespace GodotTask;

/// <summary>
/// Provides the <c>Select</c> overloads that let a selector returning a <see cref="GDTask" /> produce a
/// sequence of tasks instead of a sequence of delegates. Without them a call such as
/// <c>values.Select(async value => await WorkAsync(value))</c> binds to the <see cref="System.Linq.Enumerable" />
/// overload and yields a lazy sequence of delegates that nobody runs.
/// </summary>
public static class EnumerableAsyncExtensions
{
    /// <summary>
    /// Projects each element of a sequence into a <see cref="GDTask" />.
    /// </summary>
    public static IEnumerable<GDTask> Select<T>(this IEnumerable<T> source, Func<T, GDTask> selector) => System.Linq.Enumerable.Select(source, selector);

    /// <summary>
    /// Projects each element of a sequence into a <see cref="GDTask{T}" />.
    /// </summary>
    public static IEnumerable<GDTask<TR>> Select<T, TR>(this IEnumerable<T> source, Func<T, GDTask<TR>> selector) => System.Linq.Enumerable.Select(source, selector);

    /// <inheritdoc cref="Select{T}(IEnumerable{T},Func{T,GDTask})" />
    public static IEnumerable<GDTask> Select<T>(this IEnumerable<T> source, Func<T, int, GDTask> selector) => System.Linq.Enumerable.Select(source, selector);

    /// <inheritdoc cref="Select{T,TR}(IEnumerable{T},Func{T,GDTask{TR}})" />
    public static IEnumerable<GDTask<TR>> Select<T, TR>(this IEnumerable<T> source, Func<T, int, GDTask<TR>> selector) => System.Linq.Enumerable.Select(source, selector);
}
