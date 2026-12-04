namespace MyApp.Observability;

/// <summary>
/// Configures logs, traces and metrics of a service. Bind it from the <c>Observability</c> configuration section or set it
/// in code; the standard <c>OTEL_*</c> environment variables still configure the OpenTelemetry SDK and exporter.
/// </summary>
public sealed class ObservabilityOptions
{
    /// <summary>
    /// The configuration section bound by <c>AddObservability</c>.
    /// </summary>
    public const string SectionName = "Observability";

    /// <summary>
    /// Gets or sets the service name (<c>service.name</c>). When empty, <c>OTEL_SERVICE_NAME</c> or the application name
    /// is used.
    /// </summary>
    public string? ServiceName { get; set; }

    /// <summary>
    /// Gets or sets the console log format. Console logs are always written, whether or not an OpenTelemetry collector
    /// is configured or reachable. The default is <see cref="ConsoleLogFormat.Json"/>.
    /// </summary>
    public ConsoleLogFormat ConsoleFormat { get; set; } = ConsoleLogFormat.Json;

    /// <summary>
    /// Gets or sets the fraction of new traces that are recorded, from 0 to 1. Child spans follow their parent's
    /// decision. The default is 1 (every trace); lower it for high traffic and keep errors through tail sampling in the
    /// collector.
    /// </summary>
    public double SampleRatio { get; set; } = 1.0;

    /// <summary>
    /// Gets or sets a value indicating whether the sampling decision of an incoming <c>traceparent</c> is honored. Turn it
    /// off on services that face the internet: remote parents are then sampled at random with <see cref="SampleRatio"/>,
    /// so neither the sampled flag nor a chosen trace identifier lets a client force recording. The trace identifier is
    /// still continued. The default is <see langword="true"/>.
    /// </summary>
    public bool TrustRemoteSampling { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the <c>tracestate</c> and <c>baggage</c> of incoming requests are accepted.
    /// By default ASP.NET Core and OpenTelemetry accept both and forward them to every downstream call (verified). Turn it
    /// off on services that face the internet: only the <c>traceparent</c> is kept. The setting is process-wide (it replaces
    /// the default OpenTelemetry propagator). The default is <see langword="true"/>.
    /// </summary>
    public bool TrustRemoteBaggage { get; set; } = true;

    /// <summary>
    /// Gets the names of the application's own <c>ActivitySource</c> instances to record.
    /// </summary>
    public IList<string> ActivitySources { get; } = [];

    /// <summary>
    /// Gets the names of the application's own <c>Meter</c> instances to collect.
    /// </summary>
    public IList<string> Meters { get; } = [];

    /// <summary>
    /// Gets the request path prefixes that are never traced (health checks, metrics scraping). The defaults are
    /// <c>/health</c> (which covers <c>/health/live</c> and <c>/health/ready</c>) and <c>/metrics</c>.
    /// </summary>
    public IList<string> UntracedPaths { get; } = ["/health", "/metrics"];
}

/// <summary>
/// The format of console logs.
/// </summary>
public enum ConsoleLogFormat
{
    /// <summary>
    /// One JSON object per line with trace and span identifiers: for containers and services whose output is collected.
    /// </summary>
    Json,

    /// <summary>
    /// One readable line per entry: for local development.
    /// </summary>
    Simple,

    /// <summary>
    /// No console logs: only when another provider is guaranteed to deliver them.
    /// </summary>
    None,
}
