using System.Text.Json;
using FluentValidation;
using Microsoft.Extensions.Options;
using MyApp.Results;

// The aliases avoid ambiguity with Microsoft.AspNetCore.Mvc.JsonOptions and
// System.ComponentModel.DataAnnotations.ValidationResult when those namespaces are imported.
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using ValidationResult = FluentValidation.Results.ValidationResult;

namespace MyApp.Validation.Http;

/// <summary>
/// Validates the argument of type <typeparamref name="T"/> of a Minimal API endpoint with its FluentValidation
/// validator and returns a 400 <c>ValidationProblemDetails</c> before the handler runs.
/// </summary>
/// <remarks>
/// The response uses the same contract as every other validation error of the application:
/// <see cref="ResultHttpExtensions.ToValidationProblem(IReadOnlyList{Error})"/> with error codes and property paths
/// written with the JSON naming policy of the application (<c>ConfigureHttpJsonOptions</c>).
/// The validator is resolved from the request services, so it can be scoped. The filter fails closed: an endpoint
/// that declares it without a registered validator is a configuration error and throws.
/// </remarks>
/// <typeparam name="T">The type of the validated argument.</typeparam>
public sealed class ValidationEndpointFilter<T> : IEndpointFilter
{
    /// <inheritdoc/>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        T? argument = default;
        bool found = false;
        foreach (object? candidate in context.Arguments)
        {
            if (candidate is T typed)
            {
                argument = typed;
                found = true;
                break;
            }
        }

        if (!found || argument is null)
        {
            Error missing = Error.Validation($"{typeof(T).Name}.Required", "The request body is required.");
            return ResultHttpExtensions.ToValidationProblem([missing]);
        }

        IServiceProvider services = context.HttpContext.RequestServices;
        IValidator<T> validator = services.GetService(typeof(IValidator<T>)) as IValidator<T>
            ?? throw new InvalidOperationException($"No IValidator<{typeof(T).Name}> is registered for this endpoint.");

        // Error paths follow the naming policy the endpoint uses to read JSON (camel case by default).
        JsonNamingPolicy? namingPolicy = services.GetService(typeof(IOptions<HttpJsonOptions>)) is IOptions<HttpJsonOptions> jsonOptions
            ? jsonOptions.Value.SerializerOptions.PropertyNamingPolicy
            : JsonNamingPolicy.CamelCase;
        ValidationResult validationResult = await validator
            .ValidateAsync(argument, context.HttpContext.RequestAborted)
            .ConfigureAwait(false);
        Result result = validationResult.ToResult(typeof(T).Name, namingPolicy);
        return result.IsSuccess ? await next(context).ConfigureAwait(false) : ResultHttpExtensions.ToValidationProblem(result.Errors);
    }
}
