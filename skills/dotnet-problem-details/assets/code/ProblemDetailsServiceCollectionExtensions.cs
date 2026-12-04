namespace MyApp.Problems;

/// <summary>
/// Registers the problem details conventions of the API.
/// </summary>
public static class ProblemDetailsServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IProblemDetailsService"/> with the API conventions, the problem type catalog and the
    /// <see cref="ProblemExceptionHandler"/>.
    /// </summary>
    /// <remarks>
    /// Add <c>app.UseExceptionHandler()</c> and <c>app.UseStatusCodePages()</c> at the start of the pipeline, so that
    /// exceptions and responses without a body (404, 405, 401, 415...) also become problem details. A customization
    /// configured before this call is kept and runs first. <c>CustomizeProblemDetails</c> is a single delegate: code that
    /// assigns it later must chain the previous value, or it replaces these conventions.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="catalog">The problem types of the API; <see langword="null"/> keeps the default type of each status code.</param>
    /// <param name="customize">An optional extra customization that runs after the conventions.</param>
    /// <returns>The same service collection, for chaining.</returns>
    /// <exception cref="InvalidOperationException">The conventions are already registered.</exception>
    public static IServiceCollection AddStandardProblemDetails(
        this IServiceCollection services,
        ProblemTypeCatalog? catalog = null,
        Action<ProblemDetailsContext>? customize = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.Any(static descriptor => descriptor.ServiceType == typeof(Registration)))
        {
            throw new InvalidOperationException("AddStandardProblemDetails is already registered; call it once.");
        }

        services.AddSingleton<Registration>();
        if (catalog is not null)
        {
            catalog.Freeze();
            services.AddSingleton(catalog);
        }

        services.AddProblemDetails(options =>
        {
            Action<ProblemDetailsContext>? previous = options.CustomizeProblemDetails;
            options.CustomizeProblemDetails = context =>
            {
                previous?.Invoke(context);
                ProblemDetailsConventions.Apply(context, catalog);
                customize?.Invoke(context);
            };
        });
        services.AddExceptionHandler<ProblemExceptionHandler>();
        return services;
    }

    // Marks the registration, so that a second call fails instead of silently replacing the conventions.
    private sealed class Registration;
}
