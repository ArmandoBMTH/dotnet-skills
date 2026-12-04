namespace MyApp.Results.Testing;

/// <summary>
/// Provides framework-independent assertions for results.
/// </summary>
/// <remarks>
/// Copy this file into the test project, not into production code.
/// </remarks>
public static class ResultAssertions
{
    /// <summary>
    /// Provides assertions for results with a value.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="result">The result under test.</param>
    extension<T>(Result<T> result)
    {
        /// <summary>
        /// Asserts that the result succeeded and returns its value so that the test can keep asserting on it.
        /// </summary>
        /// <returns>The value of the result.</returns>
        /// <exception cref="ResultAssertionException">The result is a failure.</exception>
        public T ShouldBeSuccess() => result.IsSuccess
            ? result.Value
            : throw new ResultAssertionException($"Expected success, but it failed with: {Describe(result.Errors)}");

        /// <summary>
        /// Asserts that the result failed with the expected error.
        /// </summary>
        /// <param name="expected">The expected error, compared by code and type.</param>
        /// <returns>The same result, to chain more assertions.</returns>
        /// <exception cref="ResultAssertionException">The result succeeded or does not contain <paramref name="expected"/>.</exception>
        public Result<T> ShouldFailWith(Error expected) => Check(result.IsSuccess, result.Errors, expected, result);

        /// <summary>
        /// Asserts that the result failed with at least one error of the expected type.
        /// </summary>
        /// <param name="expected">The expected error type.</param>
        /// <returns>The same result, to chain more assertions.</returns>
        /// <exception cref="ResultAssertionException">The result succeeded or has no error of type <paramref name="expected"/>.</exception>
        public Result<T> ShouldFailWithType(ErrorType expected) => CheckType(result.IsSuccess, result.Errors, expected, result);
    }

    /// <summary>
    /// Provides assertions for results without a value.
    /// </summary>
    /// <param name="result">The result under test.</param>
    extension(Result result)
    {
        /// <summary>
        /// Asserts that the result succeeded.
        /// </summary>
        /// <exception cref="ResultAssertionException">The result is a failure.</exception>
        public void ShouldBeSuccess()
        {
            if (result.IsFailure)
            {
                throw new ResultAssertionException($"Expected success, but it failed with: {Describe(result.Errors)}");
            }
        }

        /// <summary>
        /// Asserts that the result failed with the expected error.
        /// </summary>
        /// <param name="expected">The expected error, compared by code and type.</param>
        /// <returns>The same result, to chain more assertions.</returns>
        /// <exception cref="ResultAssertionException">The result succeeded or does not contain <paramref name="expected"/>.</exception>
        public Result ShouldFailWith(Error expected) => Check(result.IsSuccess, result.Errors, expected, result);

        /// <summary>
        /// Asserts that the result failed with at least one error of the expected type.
        /// </summary>
        /// <param name="expected">The expected error type.</param>
        /// <returns>The same result, to chain more assertions.</returns>
        /// <exception cref="ResultAssertionException">The result succeeded or has no error of type <paramref name="expected"/>.</exception>
        public Result ShouldFailWithType(ErrorType expected) => CheckType(result.IsSuccess, result.Errors, expected, result);

        /// <summary>
        /// Asserts that the result failed with exactly the expected set of error codes, in any order.
        /// </summary>
        /// <remarks>
        /// Useful for accumulated validations, where several errors are expected at once.
        /// </remarks>
        /// <param name="codes">The expected error codes.</param>
        /// <returns>The same result, to chain more assertions.</returns>
        /// <exception cref="ResultAssertionException">The result succeeded or its error codes differ from <paramref name="codes"/>.</exception>
        public Result ShouldFailWithCodes(params string[] codes)
        {
            if (result.IsSuccess)
            {
                throw new ResultAssertionException("Expected a failure, but it succeeded.");
            }

            string[] actual = [.. result.Errors.Select(static error => error.Code).Order(StringComparer.Ordinal)];
            string[] expected = [.. codes.Order(StringComparer.Ordinal)];
            if (!actual.SequenceEqual(expected))
            {
                throw new ResultAssertionException($"Expected codes [{string.Join(", ", expected)}], actual [{string.Join(", ", actual)}].");
            }

            return result;
        }
    }

    private static TResult Check<TResult>(bool isSuccess, IReadOnlyList<Error> errors, Error expected, TResult result)
    {
        if (isSuccess)
        {
            throw new ResultAssertionException($"Expected the failure {expected.Code}, but it succeeded.");
        }

        if (!errors.Contains(expected))
        {
            throw new ResultAssertionException($"Expected {expected.Type}:{expected.Code}, actual: {Describe(errors)}");
        }

        return result;
    }

    private static TResult CheckType<TResult>(bool isSuccess, IReadOnlyList<Error> errors, ErrorType expected, TResult result)
    {
        if (isSuccess)
        {
            throw new ResultAssertionException($"Expected a {expected} failure, but it succeeded.");
        }

        if (errors.All(error => error.Type != expected))
        {
            throw new ResultAssertionException($"Expected a {expected} error, actual: {Describe(errors)}");
        }

        return result;
    }

    private static string Describe(IReadOnlyList<Error> errors) =>
        string.Join(", ", errors.Select(static error => $"{error.Type}:{error.Code}"));
}
