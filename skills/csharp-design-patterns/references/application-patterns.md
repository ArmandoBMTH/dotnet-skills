# Application and infrastructure patterns

Patterns that are not part of the GoF catalog but that the .NET community uses daily in backend
services. Domain types: [sample-domain.md](sample-domain.md).

## Contents
- [Result](#result)
- [Options](#options)
- [Retry and Circuit Breaker](#retry-and-circuit-breaker)
- [Cache-aside](#cache-aside)
- [Outbox](#outbox)
- [Producer/Consumer](#producerconsumer)

## Result

**Problem**: using exceptions for expected business errors (nonexistent customer,
order already canceled) is expensive, hides the flow and forces `try/catch` in every layer.

| Use Result for | Use exceptions for |
|---|---|
| Validations and business rules | Invalid arguments caused by programming errors (`ArgumentException`) |
| "Not found", "state not allowed", conflicts | Infrastructure failures (network, database down) |
| Results the client must see and correct | Situations that cannot be handled locally |

The `Result`, `Result<T>` and `Error` types are those of the `csharp-result-pattern` skill (see
[sample-domain.md](sample-domain.md#building-blocks-error-result-and-events)). The translation to
HTTP with *Problem Details* (RFC 9457) depends only on `ErrorType`, never on the text of the code:

```csharp
// From csharp-result-pattern: Validation → 400 (ValidationProblem), NotFound → 404,
// Conflict → 409, Failure → 422, Unexpected → 500 without details.
group.MapGet("/{id}", async (Guid id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
    (await dispatcher.QueryAsync(new GetOrderQuery(id), cancellationToken)).ToHttpResult());
```

Register `services.AddProblemDetails()` together with `app.UseExceptionHandler()` and
`app.UseStatusCodePages()` so that unhandled exceptions and empty error responses also respond
with Problem Details (the full pipeline is in the `dotnet-problem-details` skill).

This section is a summary. For the full implementation (`Error` with `ErrorType`,
`Result<T>` as a `readonly struct`, composition, typed `Results<...>`, translation of
EF Core exceptions, tests and usage audit) apply the `csharp-result-pattern` skill.

## Options

**Problem**: reading configuration with `configuration["Shipping:Url"]` scattered across the code
is not typed, does not validate and fails late.

**Use it** for all external configuration (URLs, limits, flags). **Avoid it** for
constants that never change between environments.

```csharp
public sealed class SalesOptions
{
    public const string SectionName = "Sales";

    [Required, StringLength(3, MinimumLength = 3)]
    public string DefaultCurrency { get; set; } = "USD";

    [Range(1, 1_000)]
    public int MaxLinesPerOrder { get; set; } = 200;

    [Required, Url]
    public string ShippingApiBaseUrl { get; set; } = string.Empty;
}

public static class SalesOptionsServiceCollectionExtensions
{
    public static IServiceCollection AddSalesOptions(this IServiceCollection services)
    {
        services.AddOptions<SalesOptions>()
            .BindConfiguration(SalesOptions.SectionName)
            .ValidateDataAnnotations()
            // The app does not start with invalid configuration.
            .ValidateOnStart();
        return services;
    }
}
```

| Interface | Lifetime | Reloads changes | Usage |
|---|---|---|---|
| `IOptions<T>` | Singleton | No | Fixed configuration; the most common |
| `IOptionsSnapshot<T>` | Scoped | Yes, per request | Scoped services that must see changes |
| `IOptionsMonitor<T>` | Singleton | Yes, with `OnChange` | Singletons and background services |

For Native AOT applications, replace `ValidateDataAnnotations` with a validator generated
with `[OptionsValidator]` (source generator from `Microsoft.Extensions.Options`).

## Retry and Circuit Breaker

**Problem**: external services fail transiently (timeouts, 503). Without
retries, operations are lost; with naive retries, the failing service gets overwhelmed.

**Use it** on every HTTP call to third parties. **Be careful** with non-idempotent operations
(`POST` for a charge or for creating a shipment): do not retry them without an idempotency key.

Package: `Microsoft.Extensions.Http.Resilience` (based on Polly v8).

```csharp
public sealed class ShippingApiClient(HttpClient httpClient)
{
    public async Task<Result<string>> GetTrackingStatusAsync(string trackingNumber, CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await httpClient.GetAsync($"tracking/{Uri.EscapeDataString(trackingNumber)}", cancellationToken);
        // A Result for callers that degrade (show "tracking unavailable"); callers that cannot should let the failure
        // propagate so it is answered 503 with Retry-After (dotnet-resilience), not a 500.
        return response.IsSuccessStatusCode
            ? await response.Content.ReadAsStringAsync(cancellationToken)
            : Error.Unexpected("Shipping.Unavailable", "The shipping service is unavailable.");
    }
}

public static class ShippingHttpServiceCollectionExtensions
{
    public static IServiceCollection AddShippingHttpClient(this IServiceCollection services)
    {
        services.AddHttpClient<ShippingApiClient>((serviceProvider, client) =>
            {
                SalesOptions options = serviceProvider.GetRequiredService<IOptions<SalesOptions>>().Value;
                client.BaseAddress = new Uri(options.ShippingApiBaseUrl);
            })
            // Standard pipeline: concurrency limit, total timeout, retries with exponential
            // backoff and jitter, circuit breaker and per-attempt timeout.
            // Timeouts from the caller's budget; idempotent methods only (PUT and DELETE are idempotent by RFC 9110).
            // AddResilientHttpClient of dotnet-resilience applies the same rules from configuration and also retries
            // POST/PATCH that carry an Idempotency-Key.
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 2;
                options.Retry.DisableFor(HttpMethod.Post, HttpMethod.Patch);
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15);
                options.CircuitBreaker.MinimumThroughput = 20;
            });
        return services;
    }
}
```

- `IHttpClientFactory` (via `AddHttpClient`) is itself a **Factory** that manages the
  lifetime of the handlers: never create `new HttpClient()` per request.
- Add a single resilience handler per client; for custom pipelines use
  `AddResilienceHandler("name", builder => ...)`.
- Timeouts from the caller's budget, retries only for idempotent requests or with an `Idempotency-Key`, pipelines
  for non-HTTP dependencies and workers that survive outages: `dotnet-resilience` (`AddResilientHttpClient`).

## Cache-aside

**Problem**: the same expensive read (catalogs, customer data) is repeated many times.

**Use it** when the data is read far more often than it changes and a window of
staleness is tolerable. **Avoid it** with data that must be exact at every instant (balances).

`HybridCache` (package `Microsoft.Extensions.Caching.Hybrid`) combines in-memory and
distributed caching, and prevents a *stampede* (several requests computing the same value at once):

```csharp
// Only what the screen needs: email and account number stay out of a cache that may be distributed.
public sealed record CustomerProfile(Guid Id, string Name);

public sealed class CustomerProfileService(SalesDbContext dbContext, HybridCache cache)
{
    private static readonly HybridCacheEntryOptions s_readOnly = new() { Flags = HybridCacheEntryFlags.DisableUnderlyingData };

    private static readonly HybridCacheEntryOptions s_entryOptions = new()
    {
        Expiration = TimeSpan.FromMinutes(10),
        // Short: HybridCache does not clear the in-memory copy of other instances on RemoveAsync.
        LocalCacheExpiration = TimeSpan.FromSeconds(30),
    };

    public async ValueTask<CustomerProfile?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        CustomerProfile? cached = await cache.GetOrCreateAsync<CustomerProfile?>(
            Key(id),
            static _ => ValueTask.FromResult<CustomerProfile?>(null),
            s_readOnly,
            cancellationToken: cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        CustomerProfile? profile = await dbContext.Customers.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CustomerProfile(c.Id, c.Name))
            .FirstOrDefaultAsync(cancellationToken);
        if (profile is not null)
        {
            // Only found values: the identifier comes from the client, and cached misses would fill the cache.
            await cache.SetAsync(Key(id), profile, s_entryOptions, tags: ["customers"], cancellationToken: cancellationToken);
        }

        return profile;
    }

    // Invalidate after every committed write that affects the data. This clears the local copy and
    // the distributed copy; other instances keep their local copy until LocalCacheExpiration.
    public ValueTask InvalidateAsync(Guid id, CancellationToken cancellationToken = default) =>
        cache.RemoveAsync(Key(id), cancellationToken);

    // Area and version first, then the validated identifier; raise the version when CustomerProfile changes shape.
    private static string Key(Guid id) => $"customer-profile:v1:{id:N}";
}
```

- Misses are not cached because the identifier comes from the client (the negative caching rule of
  `dotnet-input-validation`). When identifiers come from the server, a plain `GetOrCreateAsync` with the query as
  factory is simpler and keeps the stampede protection (`dotnet-redis-patterns`, caching).
- Cached DTOs leave personal data out: with Valkey as L2 the values are readable by anyone with access to the server.

Registration: `services.AddHybridCache();`. With a single instance that is enough. With several
instances, add Valkey as the distributed (L2) cache and broadcast invalidations to every instance:
the **dotnet-redis-patterns** skill has the registration, the cross-instance invalidation bus,
TTL jitter and the rules for invalidating after commit. The memory cost of the cache is analyzed
with the **csharp-algorithm-complexity** skill.

## Outbox

**Problem**: saving to the database and publishing an event/message are two operations; if the
process crashes between them, the event is lost or published without the data existing.

**Use it** when the reaction to an event **must** happen (charging, notifying accounting,
integrating with another system). **Avoid it** for *best-effort* notifications: the Unit of Work's
immediate dispatch is enough.

How it works: events are saved as rows in the **same transaction** as the data;
a background process reads and dispatches them, retrying on failure.

```csharp
public sealed class OutboxMessage
{
    // Generated by EF when added.
    public Guid Id { get; init; }

    public required string Type { get; init; }
    public required string Content { get; init; }

    // UTC: sortable in SQL Server and timestamptz in PostgreSQL.
    public DateTime OccurredAtUtc { get; init; }

    // W3C traceparent of the request that produced the event (55 characters), to link the dispatch to it.
    public string? TraceParent { get; init; }

    public DateTime? ProcessedAtUtc { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

// Turns domain events into outbox rows within the same SaveChanges.
public sealed class DomainEventsToOutboxInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is SalesDbContext dbContext)
        {
            // ToList(): adding OutboxMessages modifies the ChangeTracker being iterated.
            List<Order> withEvents = dbContext.ChangeTracker.Entries<Order>()
                .Select(e => e.Entity)
                .Where(order => order.DomainEvents.Count > 0)
                .ToList();

            foreach (Order order in withEvents)
            {
                foreach (IDomainEvent domainEvent in order.DomainEvents)
                {
                    dbContext.OutboxMessages.Add(new OutboxMessage
                    {
                        Type = domainEvent.GetType().Name,
                        Content = JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
                        OccurredAtUtc = domainEvent.OccurredAt.UtcDateTime,
                        TraceParent = Activity.Current?.Id,
                    });
                }

                order.ClearDomainEvents();
            }
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

public sealed partial class OutboxProcessor(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<OutboxProcessor> logger) : BackgroundService
{
    private static readonly FrozenDictionary<string, Type> s_knownEvents =
        new Dictionary<string, Type> { [nameof(OrderPlaced)] = typeof(OrderPlaced) }.ToFrozenDictionary();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The injected TimeProvider drives the timer too, so tests advance it with FakeTimeProvider.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5), timeProvider);
        do
        {
            try
            {
                await ProcessPendingAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogBatchFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Error processing the outbox")]
    private static partial void LogBatchFailed(ILogger logger, Exception exception);

    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        SalesDbContext dbContext = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        IDomainEventDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>();

        List<OutboxMessage> pending = await dbContext.OutboxMessages
            .Where(m => m.ProcessedAtUtc == null && m.Attempts < 5)
            // Real chronological order (Guid keys do not guarantee it in SQL Server).
            .OrderBy(m => m.OccurredAtUtc)
            .ThenBy(m => m.Id)
            .Take(50)
            .ToListAsync(cancellationToken);

        foreach (OutboxMessage message in pending)
        {
            try
            {
                var domainEvent = (IDomainEvent)JsonSerializer.Deserialize(message.Content, s_knownEvents[message.Type])!;
                await dispatcher.DispatchAsync([domainEvent], cancellationToken);
                message.ProcessedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = exception.Message;
            }

            // Saved one by one: a failure later in the batch does not dispatch the earlier messages again.
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return pending.Count;
    }
}
```

- Registration: `services.AddDbContext<SalesDbContext>((serviceProvider, o) => o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null)).AddInterceptors(new DomainEventsToOutboxInterceptor()))`,
  `services.AddSingleton(TimeProvider.System)` and `services.AddHostedService<OutboxProcessor>()`.
- Delivery is **at least once**: handlers must be idempotent.
- With a database or broker outage, the loop above logs every 5 seconds; `ResilientBackgroundService` of
  `dotnet-resilience` backs off exponentially instead and reports a health check.
- `TraceParent` (`HasMaxLength(55)`) keeps the trace of the request. Inside the `foreach` of `ProcessPendingAsync`, start
  each dispatch in a span linked to it, so the dispatch is found from the request that caused it:
  `using Activity? activity = MessageTraceContext.StartConsumerActivity(s_source, "dispatch " + message.Type, message.TraceParent, continueTrace: false);`
  (`dotnet-opentelemetry` skill).
- With several instances of the service, lock the rows when reading (e.g. `UPDLOCK, READPAST` in
  SQL Server) or use a permissive messaging library with a built-in outbox, such as Wolverine
  (MIT). MassTransit 9+ is commercial: do not use it (see [licensing.md](licensing.md)).

## Producer/Consumer

**Problem**: a request triggers slow work (sending emails, generating PDFs) that must not
make the client wait.

**Use it** for background work within the same process. **Avoid it** if the work
must survive a restart: use Outbox or an external queue.

```csharp
public sealed class OrderEmailChannel
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(1_000)
    {
        // Backpressure: the producer waits if the queue is full.
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
    });

    public ValueTask EnqueueAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(orderId, cancellationToken);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

public sealed partial class OrderEmailWorker(
    OrderEmailChannel queue,
    IServiceScopeFactory scopeFactory,
    ILogger<OrderEmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (Guid orderId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                // One scope per message.
                await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
                IEmailSender sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                Result sent = await sender.SendAsync("orders@example.com", $"Order {orderId}", "<p>Attached.</p>", stoppingToken);
                if (sent.IsFailure)
                {
                    LogSendRejected(logger, orderId, sent.Error.Code);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogSendFailed(logger, exception, orderId);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not send the email for order {OrderId}")]
    private static partial void LogSendFailed(ILogger logger, Exception exception, Guid orderId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The email for order {OrderId} was rejected: {ErrorCode}")]
    private static partial void LogSendRejected(ILogger logger, Guid orderId, string errorCode);
}
```

Registration: `services.AddSingleton<OrderEmailChannel>(); services.AddHostedService<OrderEmailWorker>();`.
The `BackgroundService` is a singleton: it obtains scoped services (`DbContext`) by creating a scope
per unit of work, never by injecting them into the constructor.
