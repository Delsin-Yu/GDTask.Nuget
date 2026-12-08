using System;
using System.Collections.Generic;
using GodotTask;

namespace GDTaskSmoke;

/// <summary>
/// The whole assertion surface. Deliberately tiny: four checks plus async throws, because a smoke run
/// only needs to answer "did it complete, and did it complete with the expected value".
/// </summary>
internal static class SmokeCheck
{
    public static void True(bool condition, string message)
    {
        if (!condition) throw new SmokeFailure(message);
    }

    public static void False(bool condition, string message) => True(!condition, message);

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new SmokeFailure($"{message} (expected: {expected}, actual: {actual})");
    }

    public static void NotNull(object? value, string message) => True(value is not null, message);

    public static void Same(object? expected, object? actual, string message)
    {
        if (!ReferenceEquals(expected, actual)) throw new SmokeFailure(message);
    }

    public static TException Throws<TException>(Action action, string message) where TException : Exception
    {
        try { action(); }
        catch (TException exception) { return exception; }
        catch (Exception exception)
        {
            throw new SmokeFailure($"{message} (expected {typeof(TException).Name}, got {exception.GetType().Name}: {exception.Message})");
        }

        throw new SmokeFailure($"{message} (expected {typeof(TException).Name}, nothing was thrown)");
    }

    public static async GDTask<TException> ThrowsAsync<TException>(Func<GDTask> action, string message) where TException : Exception
    {
        try { await action(); }
        catch (TException exception) { return exception; }
        catch (Exception exception)
        {
            throw new SmokeFailure($"{message} (expected {typeof(TException).Name}, got {exception.GetType().Name}: {exception.Message})");
        }

        throw new SmokeFailure($"{message} (expected {typeof(TException).Name}, nothing was thrown)");
    }
}
