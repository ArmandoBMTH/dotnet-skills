using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;

namespace MyApp.Results;

/// <summary>
/// Translates results into action results for MVC controllers.
/// </summary>
/// <remarks>
/// <para>
/// Failures are built with <c>ProblemDetailsFactory</c> (defaults, <c>traceId</c> and <c>CustomizeProblemDetails</c>) and
/// carry the same members as the Minimal API translation: <c>errors</c> for validation and the <c>errorCodes</c> extension.
/// </para>
/// <para>
/// The factory runs <c>CustomizeProblemDetails</c> before <c>errorCodes</c> exists, so the customization runs once more after
/// the codes are added; conventions that read them (the problem type catalog of the <c>dotnet-problem-details</c> skill) then
/// apply. Keep customizations idempotent. Returning a Minimal API <c>IResult</c> from an <c>[ApiController]</c> does not
/// work as well: MVC's problem writer rebuilds the problem and drops the validation <c>errors</c>.
/// </para>
/// </remarks>
public static class ResultActionResultExtensions
{
    /// <summary>
    /// Provides action result translation for results with a value.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="result">The result to translate.</param>
    extension<T>(Result<T> result)
    {
        /// <summary>
        /// Translates the result into 200 OK with the value, or into the matching problem response.
        /// </summary>
        /// <param name="controller">The controller that builds the response.</param>
        /// <returns>The action result for the outcome.</returns>
        public ActionResult<T> ToActionResult(ControllerBase controller) =>
            result.IsSuccess ? controller.Ok(result.Value) : ToFailure(controller, result.Errors);
    }

    /// <summary>
    /// Provides action result translation for results without a value.
    /// </summary>
    /// <param name="result">The result to translate.</param>
    extension(Result result)
    {
        /// <summary>
        /// Translates the result into 204 No Content, or into the matching problem response.
        /// </summary>
        /// <param name="controller">The controller that builds the response.</param>
        /// <returns>The action result for the outcome.</returns>
        public ActionResult ToActionResult(ControllerBase controller) =>
            result.IsSuccess ? controller.NoContent() : ToFailure(controller, result.Errors);
    }

    private static ObjectResult ToFailure(ControllerBase controller, IReadOnlyList<Error> errors)
    {
        HttpContext httpContext = controller.HttpContext;
        ProblemDetails problem;
        if (errors.All(static error => error.Type == ErrorType.Validation))
        {
            var modelState = new ModelStateDictionary();
            foreach (Error error in errors)
            {
                modelState.AddModelError(error.Property ?? string.Empty, error.Description);
            }

            problem = controller.ProblemDetailsFactory.CreateValidationProblemDetails(
                httpContext,
                modelState,
                title: "One or more validation errors occurred.");
        }
        else
        {
            Error firstError = errors.First(static error => error.Type != ErrorType.Validation);
            if (firstError.Type == ErrorType.Unexpected)
            {
                // Unexpected errors expose nothing: no detail and no codes.
                problem = controller.ProblemDetailsFactory.CreateProblemDetails(httpContext, StatusCodes.Status500InternalServerError);
                return new ObjectResult(problem) { StatusCode = problem.Status };
            }

            problem = controller.ProblemDetailsFactory.CreateProblemDetails(
                httpContext,
                statusCode: firstError.ToStatusCode(),
                detail: firstError.Description);
        }

        problem.Extensions["errorCodes"] = errors.Select(static error => error.Code).ToArray();
        if (httpContext.RequestServices.GetService(typeof(IOptions<ProblemDetailsOptions>)) is IOptions<ProblemDetailsOptions> options)
        {
            options.Value.CustomizeProblemDetails?.Invoke(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem });
        }

        return new ObjectResult(problem) { StatusCode = problem.Status };
    }
}
