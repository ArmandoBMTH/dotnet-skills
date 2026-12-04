namespace MyApp.Results.Testing;

/// <summary>
/// The exception thrown when a result assertion fails.
/// </summary>
/// <remarks>
/// It does not depend on any test framework (xUnit, NUnit, MSTest): every runner reports an unhandled
/// exception as a failed test with its message.
/// </remarks>
/// <param name="message">The message that describes the failed assertion.</param>
public sealed class ResultAssertionException(string message) : Exception(message);
