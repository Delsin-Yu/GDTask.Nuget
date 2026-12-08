using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GodotTask;

namespace GDTaskTesting;

/// <summary>
/// Direct assertions used by the AOT smoke project, where a compact call site matters more than a fluent chain.
/// </summary>
internal static class Check
{
    public static void True(bool condition, string message)
    {
        if (!condition) throw new TestFailedException(message);
    }

    public static void False(bool condition, string message) => True(!condition, message);

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!Assertion<T>.AreEqual(expected, actual))
            throw new TestFailedException($"{message} (expected: {Describe(expected)}, actual: {Describe(actual)})");
    }

    public static void NotNull(object? value, string message) => True(value is not null, message);

    public static void Same(object? expected, object? actual, string message)
    {
        if (!ReferenceEquals(expected, actual)) throw new TestFailedException(message);
    }

    public static TException Throws<TException>(Action action, string message) where TException : Exception
    {
        try { action(); }
        catch (TException exception) { return exception; }
        catch (Exception exception)
        {
            throw new TestFailedException($"{message} (expected {typeof(TException).Name}, got {exception.GetType().Name}: {exception.Message})");
        }

        throw new TestFailedException($"{message} (expected {typeof(TException).Name}, nothing was thrown)");
    }

    public static async GDTask<TException> ThrowsAsync<TException>(Func<GDTask> action, string message) where TException : Exception
    {
        try { await action(); }
        catch (TException exception) { return exception; }
        catch (Exception exception)
        {
            throw new TestFailedException($"{message} (expected {typeof(TException).Name}, got {exception.GetType().Name}: {exception.Message})");
        }

        throw new TestFailedException($"{message} (expected {typeof(TException).Name}, nothing was thrown)");
    }

    internal static string Describe(object? value) => value switch
    {
        null => "null",
        string text => "\"" + text + "\"",
        _ => value.ToString() ?? "null",
    };
}

/// <summary>
/// The fluent surface the test suite was written against, so the existing assertions move over untouched.
/// </summary>
internal static class Assertions
{
    public static Assertion<T> AssertThat<T>(T value) => new(value);

    public static Assertion<object?> AssertThat(object? value) => new(value);
}

internal readonly struct Assertion<T>
{
    private readonly T _value;

    public Assertion(T value) => _value = value;

    public void IsTrue()
    {
        if (!AreEqual(_value, (object)true)) Fail("expected true", _value);
    }

    public void IsFalse()
    {
        if (!AreEqual(_value, (object)false)) Fail("expected false", _value);
    }

    public void IsNull()
    {
        if (_value is not null) Fail("expected null", _value);
    }

    public void IsNotNull()
    {
        if (_value is null) throw new TestFailedException("expected a non null value, actual: null");
    }

    public void IsEqual(T expected)
    {
        if (!AreEqual(_value, expected)) Fail($"expected {Check.Describe(expected)}", _value);
    }

    public void IsEqual(object? expected)
    {
        if (!AreEqual(_value, expected)) Fail($"expected {Check.Describe(expected)}", _value);
    }

    public void IsNotEqual(T expected)
    {
        if (AreEqual(_value, expected)) throw new TestFailedException($"expected anything but {Check.Describe(expected)}, actual: {Check.Describe(_value)}");
    }

    public void IsSame(object? expected)
    {
        if (!ReferenceEquals(_value, expected)) Fail($"expected the same instance as {Check.Describe(expected)}", _value);
    }

    public void IsEmpty()
    {
        switch (_value)
        {
            case null: throw new TestFailedException("expected an empty collection, actual: null");
            case string text when text.Length == 0: return;
            case string text: throw new TestFailedException($"expected an empty string, actual: \"{text}\"");
            case IEnumerable enumerable:
                foreach (var _ in enumerable) throw new TestFailedException($"expected an empty collection, actual: {Check.Describe(_value)}");
                return;
            default: throw new TestFailedException($"expected an empty collection, actual: {Check.Describe(_value)}");
        }
    }

    public void Contains(object? item)
    {
        if (_value is string text)
        {
            if (item is string textItem && text.Contains(textItem, StringComparison.Ordinal)) return;
            throw new TestFailedException($"expected \"{text}\" to contain {Check.Describe(item)}");
        }

        if (_value is not IEnumerable enumerable) throw new TestFailedException($"expected an enumerable, actual: {Check.Describe(_value)}");

        foreach (var element in enumerable)
            if (AreEqual(element, item))
                return;

        throw new TestFailedException($"expected the collection to contain {Check.Describe(item)}");
    }

    /// <summary>
    /// Asserts that the collection holds exactly the expected items, ignoring order. A single collection
    /// argument is flattened, which is how the call sites are written.
    /// </summary>
    public void ContainsExactly(params object?[] expected)
    {
        var expectedItems = expected.Length == 1 && expected[0] is IEnumerable sequence && expected[0] is not string
            ? ToList(sequence)
            : expected.ToList();

        if (_value is not IEnumerable actualSequence) throw new TestFailedException($"expected a collection, actual: {Check.Describe(_value)}");

        var actualItems = ToList(actualSequence);

        if (actualItems.Count != expectedItems.Count)
            throw new TestFailedException($"expected exactly [{string.Join(", ", expectedItems.Select(Check.Describe))}], actual: [{string.Join(", ", actualItems.Select(Check.Describe))}]");

        var remaining = new List<object?>(actualItems);

        foreach (var expectedItem in expectedItems)
        {
            var match = remaining.FindIndex(candidate => AreEqual(candidate, expectedItem));

            if (match < 0) throw new TestFailedException($"expected exactly [{string.Join(", ", expectedItems.Select(Check.Describe))}], actual: [{string.Join(", ", actualItems.Select(Check.Describe))}]");

            remaining.RemoveAt(match);
        }
    }

    public void IsBetween(double lowerBound, double upperBound)
    {
        double value;

        try { value = Convert.ToDouble(_value); }
        catch (Exception exception) { throw new TestFailedException($"expected a number, actual: {Check.Describe(_value)} ({exception.Message})"); }

        if (value < lowerBound || value > upperBound)
            throw new TestFailedException($"expected a value between {lowerBound} and {upperBound}, actual: {value}");
    }

    internal static bool AreEqual(object? left, object? right)
    {
        if (left is null || right is null) return left is null && right is null;

        if (left is string || right is string) return Equals(left, right);

        if (left is IEnumerable leftSequence && right is IEnumerable rightSequence) return SequencesEqual(leftSequence, rightSequence);

        return Equals(left, right);
    }

    private static bool SequencesEqual(IEnumerable left, IEnumerable right)
    {
        var leftEnumerator = left.GetEnumerator();
        var rightEnumerator = right.GetEnumerator();

        try
        {
            while (true)
            {
                var leftHasNext = leftEnumerator.MoveNext();
                var rightHasNext = rightEnumerator.MoveNext();

                if (leftHasNext != rightHasNext) return false;
                if (!leftHasNext) return true;
                if (!AreEqual(leftEnumerator.Current, rightEnumerator.Current)) return false;
            }
        }
        finally
        {
            if (leftEnumerator is IDisposable leftDisposable) leftDisposable.Dispose();
            if (rightEnumerator is IDisposable rightDisposable) rightDisposable.Dispose();
        }
    }

    private static List<object?> ToList(IEnumerable sequence)
    {
        var items = new List<object?>();

        foreach (var item in sequence) items.Add(item);

        return items;
    }

    private static void Fail(string expectation, T actual) => throw new TestFailedException($"{expectation}, actual: {Check.Describe(actual)}");
}
