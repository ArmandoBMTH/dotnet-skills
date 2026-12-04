using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.EntityFrameworkCore;
using MyApp.Resilience.Http;
using MyApp.Resilience.Pipelines;
using MyApp.Resilience.Workers;
using Sample.Orders;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// The 503 handler first: exception handlers run in registration order (before AddStandardProblemDetails if used).
builder.Services.AddExceptionHandler<DependencyUnavailableExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.AddSingleton(TimeProvider.System);

// Outbound HTTP: one typed client per dependency, its timeouts and retries in configuration.
builder.Services.AddResilientHttpClient<IInventoryClient, InventoryClient>(
    builder.Configuration.GetSection("Dependencies:Inventory"));

// Database: the provider's execution strategy retries transient failures of queries and SaveChanges.
string connectionString = builder.Configuration.GetConnectionString("Orders")
    ?? throw new InvalidOperationException("The connection string 'Orders' is missing.");
builder.Services.AddDbContext<OrdersDbContext>(options => _ = builder.Configuration["Database:Provider"] switch
{
    "SqlServer" => options.UseSqlServer(connectionString, sql => sql
        .EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null)
        .CommandTimeout(15)),
    _ => options.UseNpgsql(connectionString, npgsql => npgsql
        .EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null)
        .CommandTimeout(15)),
});

// A dependency without HttpClient (an SDK, a mail server): a named pipeline and a worker that survives its outages.
builder.Services.AddSingleton<INotificationSender, LoggingNotificationSender>();
builder.Services.AddDependencyResiliencePipeline(
    NotificationDispatcher.PipelineName,
    builder.Configuration.GetSection("Dependencies:Notifications"),
    TransientFailures.IsNetworkFailure);
builder.Services.AddResilientWorker<NotificationDispatcher>();

// Liveness and readiness check nothing shared: a database outage would take every instance out of the load balancer at
// once, so requests answer 503 instead. The database check feeds dashboards and alerts on its own endpoint.
builder.Services.AddHealthChecks().AddDbContextCheck<OrdersDbContext>(tags: ["dependencies"]);

// Inbound: every request ends after 20 seconds (above the inventory's 10-second budget), and stopping waits for
// requests in flight up to 20 seconds: with a 5-second preStop delay and the final telemetry export, it stays below the
// orchestrator's 30-second grace period.
builder.Services.AddRequestTimeouts(options => options.DefaultPolicy = new RequestTimeoutPolicy { Timeout = TimeSpan.FromSeconds(20) });
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(20));

WebApplication app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRequestTimeouts();

// The orchestrator calls the probes without a token: anonymous under any fallback authorization policy.
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
app.MapHealthChecks("/health/dependencies", new() { Predicate = check => check.Tags.Contains("dependencies") });
app.MapHealthChecks("/health/workers", new() { Predicate = check => check.Tags.Contains(ResilientWorkerServiceCollectionExtensions.HealthCheckTag) });
app.MapOrders();

app.Run();
