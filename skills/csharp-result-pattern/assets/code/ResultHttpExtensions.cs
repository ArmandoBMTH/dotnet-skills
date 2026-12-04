using Microsoft.AspNetCore.Http.HttpResults;

namespace MyApp.Results;

/// <summary>
/// Translates results into HTTP responses with <see cref="TypedResults"/> and Problem Details (RFC 9457).
/// </summary>
/// <remarks>
/// The <c>Results&lt;...&gt;</c> return types document every possible response in OpenAPI. Use these members
/// only in the HTTP layer: the domain and the application know nothing about status codes.
/// </remarks>
public static class ResultHttpExtensions
{
    /// <summary>
    /// Maps the category of an error to its HTTP status code.
    /// </summary>
    /// <remarks>
    /// This is the only place where an error category becomes an HTTP status code.
    /// </remarks>
    /// <param name="error">The error to map.</param>
    /// <returns>The HTTP status code for the error category; 500 for unexpected or unknown categories.</returns>
    public static int ToStatusCode(this Error error) => error.Type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.Failure => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status500InternalServerError,
    };

    /// <summary>
    /// Provides HTTP translation for results with a value.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="result">The result to translate.</param>
    extension<T>(Result<T> result)
    {
        /// <summary>
        /// Translates the result into 200 OK with the value, or into the matching problem response.
        /// </summary>
        /// <returns>The typed HTTP result for the outcome.</returns>
        public Results<Ok<T>, ValidationProblem, ProblemHttpResult> ToHttpResult()
        {
            if (result.IsSuccess)
            {
                return TypedResults.Ok(result.Value);
            }

            return IsValidationOnly(result.Errors) ? ToValidationProblem(result.Errors) : ToProblem(result.Errors);
        }

        /// <summary>
        /// Translates the result into 201 Created with the location of the created resource, or into the
        /// matching problem response.
        /// </summary>
        /// <param name="location">The function that builds the URI of the created resource from the value.</param>
        /// <returns>The typed HTTP result for the outcome.</returns>
        public Results<Created<T>, ValidationProblem, ProblemHttpResult> ToCreatedHttpResult(Func<T, string> location)
        {
            if (result.IsSuccess)
            {
                return TypedResults.Created(location(result.Value), result.Value);
            }

            return IsValidationOnly(result.Errors) ? ToValidationProblem(result.Errors) : ToProblem(result.Errors);
        }
    }

    /// <summary>
    /// Provides HTTP translation for results without a value.
    /// </summary>
    /// <param name="result">The result to translate.</param>
    extension(Result result)
    {
        /// <summary>
        /// Translates the result into 204 No Content for successful commands, or into the matching problem response.
        /// </summary>
        /// <returns>The typed HTTP result for the outcome.</returns>
        public Results<NoContent, ValidationProblem, ProblemHttpResult> ToHttpResult()
        {
            if (result.IsSuccess)
            {
                return TypedResults.NoContent();
            }

            return IsValidationOnly(result.Errors) ? ToValidationProblem(result.Errors) : ToProblem(result.Errors);
        }
    }

    private static bool IsValidationOnly(IReadOnlyList<Error> errors) =>
        errors.All(static error => error.Type == ErrorType.Validation);

    /// <summary>
    /// Creates a 400 response with the errors grouped by input property, in the standard
    /// <c>ValidationProblemDetails</c> format.
    /// </summary>
    /// <param name="errors">The validation errors.</param>
    /// <returns>A validation problem that also lists the error codes in the <c>errorCodes</c> extension.</returns>
    public static ValidationProblem ToValidationProblem(IReadOnlyList<Error> errors) =>
        TypedResults.ValidationProblem(
            errors.GroupBy(static error => error.Property ?? string.Empty)
                  .ToDictionary(static group => group.Key, static group => group.Select(static error => error.Description).ToArray()),
            title: "One or more validation errors occurred.",
            extensions: new Dictionary<string, object?> { ["errorCodes"] = errors.Select(static error => error.Code).ToArray() });

    /// <summary>
    /// Creates a problem response for the first non-validation error, with its HTTP status code.
    /// </summary>
    /// <remarks>
    /// Follows RFC 9457: <c>title</c> is left to the default of the status code (or to the problem type catalog of the
    /// <c>dotnet-problem-details</c> skill), <c>detail</c> carries the description and the stable codes go in the
    /// <c>errorCodes</c> extension. Unexpected errors never expose internal details: they produce a generic 500 response.
    /// </remarks>
    /// <param name="errors">The errors of the failed operation; at least one.</param>
    /// <returns>A problem response that also lists the error codes in the <c>errorCodes</c> extension.</returns>
    public static ProblemHttpResult ToProblem(IReadOnlyList<Error> errors)
    {
        Error error = errors.FirstOrDefault(static candidate => candidate.Type != ErrorType.Validation) ?? errors[0];
        if (error.Type == ErrorType.Unexpected)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError);
        }

        return TypedResults.Problem(
            detail: error.Description,
            statusCode: error.ToStatusCode(),
            extensions: new Dictionary<string, object?> { ["errorCodes"] = errors.Select(static item => item.Code).ToArray() });
    }
}
