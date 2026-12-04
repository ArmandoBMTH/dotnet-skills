namespace MyApp.Validation.Http;

/// <summary>
/// Adds FluentValidation to Minimal API endpoints.
/// </summary>
public static class ValidationEndpointFilterExtensions
{
    /// <summary>
    /// Validates the argument of type <typeparamref name="T"/> before the endpoint handler runs.
    /// </summary>
    /// <remarks>
    /// Register the validators with <c>services.AddValidatorsFromAssemblyContaining&lt;TMarker&gt;()</c>. Do not combine
    /// this filter with the built-in <c>AddValidation()</c> on the same type: the client would receive two 400 formats.
    /// A handler without a parameter of type <typeparamref name="T"/> is a configuration error: the endpoint throws
    /// <see cref="InvalidOperationException"/> when it is built instead of rejecting every request.
    /// </remarks>
    /// <typeparam name="T">The type of the validated argument, usually the request body.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static RouteHandlerBuilder WithValidation<T>(this RouteHandlerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .AddEndpointFilterFactory(static (factoryContext, next) =>
            {
                bool hasArgument = factoryContext.MethodInfo.GetParameters()
                    .Any(static parameter => parameter.ParameterType.IsAssignableTo(typeof(T)));
                if (!hasArgument)
                {
                    throw new InvalidOperationException(
                        $"WithValidation<{typeof(T).Name}>() is applied to an endpoint without a {typeof(T).Name} parameter.");
                }

                ValidationEndpointFilter<T> filter = new();
                return invocationContext => filter.InvokeAsync(invocationContext, next);
            })
            .ProducesValidationProblem();
    }
}
