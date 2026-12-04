using System.Diagnostics;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Console;
using MyApp.Observability.Diagnostics;
using MyApp.Observability.Http;
using MyApp.Observability.Sampling;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace MyApp.Observability;

/// <summary>
/// Configures logs, traces and metrics with OpenTelemetry, keeping console logs as the output that never depends on a
/// collector.
/// </summary>
public static class ObservabilityHostApplicationBuilderExtensions
{
    /// <summary>
    /// The environment variable that enables the OTLP exporter for every signal.
    /// </summary>
    public const string OtlpEndpointVariable = "OTEL_EXPORTER_OTLP_ENDPOINT";

    extension(IHostApplicationBuilder builder)
    {
        /// <summary>
        /// Adds console logs with trace correlation, OpenTelemetry traces, metrics and logs for ASP.NET Core and
        /// <see cref="HttpClient"/>, and the OTLP exporter only when <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is configured.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Console logs are written in every case: without a collector, with a collector that is down, and with one that
        /// works. Exports run in the background with bounded queues, so an unreachable collector never blocks requests;
        /// lower <c>OTEL_EXPORTER_OTLP_TIMEOUT</c> (milliseconds) to shorten the final flush on shutdown.
        /// </para>
        /// <para>
        /// Export failures of the OpenTelemetry SDK, which are otherwise silent, are written as rate-limited warnings to
        /// the console under the category <see cref="OpenTelemetryDiagnosticsLogger.CategoryName"/>.
        /// </para>
        /// </remarks>
        /// <param name="configure">An optional change to the options bound from the <c>Observability</c> section.</param>
        /// <returns>The same builder, for chaining.</returns>
        public IHostApplicationBuilder AddObservability(Action<ObservabilityOptions>? configure = null)
        {
            ObservabilityOptions options = new();
            builder.Configuration.GetSection(ObservabilityOptions.SectionName).Bind(options);
            configure?.Invoke(options);
            ArgumentOutOfRangeException.ThrowIfLessThan(options.SampleRatio, 0.0, nameof(configure));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(options.SampleRatio, 1.0, nameof(configure));

            ConfigureConsole(builder.Logging, options.ConsoleFormat);

            // Every log entry carries the identifiers of the current trace and span, also without OpenTelemetry. The default
            // hosts already set this; empty and custom hosts do not.
            builder.Logging.Configure(logging => logging.ActivityTrackingOptions =
                ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId | ActivityTrackingOptions.ParentId);

            string serviceName = string.IsNullOrWhiteSpace(options.ServiceName)
                ? builder.Configuration["OTEL_SERVICE_NAME"] ?? builder.Environment.ApplicationName
                : options.ServiceName;

            OpenTelemetryBuilder openTelemetry = builder.Services.AddOpenTelemetry()
                .ConfigureResource(resource => resource
                    .AddService(serviceName, serviceVersion: ServiceVersion())
                    .AddAttributes([new KeyValuePair<string, object>("deployment.environment.name", builder.Environment.EnvironmentName)]))
                .WithTracing(tracing => tracing
                    .SetSampler(ObservabilitySampler.Create(options.SampleRatio, options.TrustRemoteSampling))
                    .AddAspNetCoreInstrumentation(aspNetCore => aspNetCore.Filter = context => !IsUntraced(context.Request.Path, options.UntracedPaths))
                    .AddHttpClientInstrumentation()
                    .AddSource([.. options.ActivitySources]))
                .WithMetrics(metrics => metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddMeter("System.Runtime")
                    .AddMeter([.. options.Meters]))
                .WithLogging(configureBuilder: null, configureOptions: logging =>
                {
                    logging.IncludeFormattedMessage = true;
                    logging.IncludeScopes = true;
                });

            if (!options.TrustRemoteBaggage)
            {
                // Both are needed (verified): ASP.NET Core extracts with the propagator registered in DI, and the
                // OpenTelemetry instrumentation extracts again with its own propagator unless it is the W3C trace context one.
                builder.Services.Replace(ServiceDescriptor.Singleton<DistributedContextPropagator>(
                    new TraceParentOnlyPropagator(DistributedContextPropagator.CreateDefaultPropagator())));
                Sdk.SetDefaultTextMapPropagator(new TraceContextPropagator());
            }

            if (!string.IsNullOrWhiteSpace(builder.Configuration[OtlpEndpointVariable]))
            {
                openTelemetry.UseOtlpExporter();
            }

            // The SDK's own warnings go to the console only: exporting them through a failing exporter would loop.
            builder.Logging.AddFilter<OpenTelemetryLoggerProvider>(OpenTelemetryDiagnosticsLogger.CategoryName, LogLevel.None);
            builder.Services.AddHostedService<OpenTelemetryDiagnosticsLogger>();
            builder.Services.TryAddSingleton(TimeProvider.System);
            return builder;
        }
    }

    private static void ConfigureConsole(ILoggingBuilder logging, ConsoleLogFormat format)
    {
        // The other default providers stay (EventSource feeds dotnet-trace and dotnet-monitor); the console provider is
        // configured once with the chosen formatter.
        switch (format)
        {
            case ConsoleLogFormat.Json:
                logging.AddJsonConsole(console =>
                {
                    console.IncludeScopes = true;
                    console.UseUtcTimestamp = true;
                    console.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
                    console.JsonWriterOptions = new() { Indented = false };
                });
                break;
            case ConsoleLogFormat.Simple:
                logging.AddSimpleConsole(console =>
                {
                    console.IncludeScopes = true;
                    console.SingleLine = true;
                    console.UseUtcTimestamp = true;
                    console.TimestampFormat = "HH:mm:ss.fff ";
                    console.ColorBehavior = LoggerColorBehavior.Default;
                });
                break;
            case ConsoleLogFormat.None:
                logging.AddFilter<ConsoleLoggerProvider>(category: null, LogLevel.None);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown console log format.");
        }
    }

    private static bool IsUntraced(PathString path, IList<string> prefixes)
    {
        foreach (string prefix in prefixes)
        {
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string? ServiceVersion() =>
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
}
