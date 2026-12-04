namespace EnterprisePlatform.Host.Bootstrap;

/// <summary>
/// The request pipeline, in order.
/// </summary>
internal static class MiddlewareRegistration
{
    /// <summary>
    /// Adds the middleware: errors first (every environment), then authentication and authorization.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application.</returns>
    public static WebApplication UsePlatformMiddleware(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseAuthentication();
        app.UseAuthorization();
        return app;
    }
}
