using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Time.Testing;
using MyApp.Testing.Http;

namespace MyApp.Testing.Web;

/// <summary>
/// Hosts the real application in memory for integration tests (<see cref="WebApplicationFactory{TEntryPoint}"/>)
/// and replaces only what a test cannot control: the clock, outbound HTTP calls and the identity provider.
/// </summary>
/// <remarks>
/// Everything else is the production composition: routing, filters, validation, serialization,
/// authorization, the problem details pipeline and the real database (given through settings).
/// Share one instance per test class or collection: building the host is the expensive part.
/// </remarks>
/// <typeparam name="TEntryPoint">A type of the application's assembly, usually <c>Program</c>.</typeparam>
public class TestApplicationFactory<TEntryPoint> : WebApplicationFactory<TEntryPoint>
    where TEntryPoint : class
{
    private readonly Dictionary<string, string?> _settings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the application's clock; advance it to test expirations, deadlines and schedules.</summary>
    /// <remarks>Starts at a fixed instant, so dates in tests are reproducible.</remarks>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2030, 1, 7, 9, 0, 0, TimeSpan.Zero));

    /// <summary>Gets the handler that answers every outbound <see cref="HttpClient"/> call of the application.</summary>
    public StubHttpMessageHandler OutboundHttp { get; } = new();

    /// <summary>Overrides a configuration value, such as a connection string; call it before the first client is created.</summary>
    /// <param name="key">Configuration key, such as <c>ConnectionStrings:Main</c>.</param>
    /// <param name="value">Value for the test run.</param>
    /// <returns>This factory, for chaining.</returns>
    public TestApplicationFactory<TEntryPoint> WithSetting(string key, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        _settings[key] = value;
        return this;
    }

    /// <summary>Creates a client whose requests are authenticated as the given user.</summary>
    /// <param name="user">The user.</param>
    /// <returns>The client.</returns>
    public HttpClient CreateClientAs(TestUser user) => CreateClient().AsUser(user);

    /// <inheritdoc/>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Testing");

        // Only Development enables these checks by default: a missing or captive registration then fails
        // when the host starts in any test, instead of at the first request that needs it in production.
        builder.UseDefaultServiceProvider(options =>
        {
            options.ValidateScopes = true;
            options.ValidateOnBuild = true;
        });
        foreach (KeyValuePair<string, string?> setting in _settings)
        {
            builder.UseSetting(setting.Key, setting.Value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            // Registered after the application's configuration, so it replaces the primary handler of every
            // client, including clients that configure their own handler.
            services.ConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(handlerBuilder => handlerBuilder.PrimaryHandler = OutboundHttp));

            services.AddTestAuthentication();
            ConfigureTestServices(services);
        });
    }

    /// <summary>Replaces further services for the tests; the default implementation does nothing.</summary>
    /// <param name="services">The application's services, after its own registrations.</param>
    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            OutboundHttp.Dispose();
        }

        base.Dispose(disposing);
    }
}
