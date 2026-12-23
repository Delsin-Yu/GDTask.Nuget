using System;

namespace GodotTask;

/// <summary>
/// Provides extension methods for <see cref="Exception" />.
/// </summary>
public static class ExceptionExtensions
{
    /// <summary>
    /// Determines whether the exception stands for a cancellation, that is an
    /// <see cref="OperationCanceledException" /> or one of its descendants.
    /// </summary>
    public static bool IsOperationCanceledException(this Exception exception) => exception is OperationCanceledException;
}
