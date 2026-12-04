namespace MyApp.Results.Benchmarks;

/// <summary>
/// The exception that the exception-based variants throw for a missing order.
/// </summary>
/// <param name="message">The message that describes the error.</param>
public sealed class OrderNotFoundException(string message) : Exception(message);
