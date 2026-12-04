using Microsoft.Extensions.Http.Resilience;
using MyApp.Observability;
using MyApp.Observability.Http;
using Sample.Orders;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Console logs always; OTLP export only when OTEL_EXPORTER_OTLP_ENDPOINT is set (for example by the container platform).
builder.AddObservability(options =>
{
    options.ActivitySources.Add(OrderTelemetry.Name);
    options.Meters.Add(OrderTelemetry.Name);
});

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<ShipmentBus>();
builder.Services.AddHostedService<ShipmentConsumer>();
// Outbound resilience as in dotnet-resilience: the standard handler (its retries, timeouts and circuit breaker publish the
// Polly meter), with retries off for POST, which this call uses and the inventory does not deduplicate.
builder.Services.AddHttpClient<InventoryClient>(client =>
        client.BaseAddress = new Uri(builder.Configuration["Inventory:BaseUrl"] ?? "http://localhost:5080/"))
    .AddStandardResilienceHandler(options => options.Retry.DisableFor(HttpMethod.Post, HttpMethod.Patch));

WebApplication app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseServerTimingTraceparent();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapOrders();

app.Run();
