using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using OpenTelemetry.Trace;

namespace MyApp.Observability.Tests;

/// <summary>
/// Hosts the sample in memory and captures its spans (in-memory exporter) and logs (fake logger) for assertions.
/// </summary>
/// <param name="settings">Configuration values for the sample, such as the inventory address or sampling options.</param>
public class OrdersAppFactory(IReadOnlyDictionary<string, string?> settings) : WebApplicationFactory<Program>
{
    public OrdersAppFactory()
        : this(new Dictionary<string, string?>())
    {
    }

    /// <summary>
    /// Gets the spans exported so far.
    /// </summary>
    public ExportedSpanCollection Spans { get; } = new();

    /// <summary>
    /// Gets the logs written so far, with their scopes.
    /// </summary>
    public FakeLogCollector Logs => Services.GetFakeLogCollector();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach ((string key, string? value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddLogging(logging => logging.AddFakeLogging());
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(Spans));
        });
    }
}
