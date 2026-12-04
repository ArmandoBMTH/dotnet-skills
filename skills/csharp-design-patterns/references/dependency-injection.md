# Dependency injection in .NET 10

Almost every pattern in the skill is wired up through the
`Microsoft.Extensions.DependencyInjection` container. An incorrect registration breaks the pattern even if
the pattern's code is correct.

## Contents
- [Lifetimes](#lifetimes)
- [Captive dependencies](#captive-dependencies)
- [Keyed services](#keyed-services)
- [One extension method per feature](#one-extension-method-per-feature)
- [Validate the container at startup](#validate-the-container-at-startup)
- [Rules](#rules)

## Lifetimes

| Lifetime | One instance per… | Use it for | Examples in the skill |
|---|---|---|---|
| Singleton | Application | Stateless or thread-safe services, caches, catalogs | `ShippingCostCalculator`, `CurrencyCatalog`, `OrderEmailChannel`, strategies |
| Scoped | HTTP request (or manually created scope) | `DbContext` and everything that uses it | Repositories, Unit of Work, handlers, handler decorators, validators (they may query the database) |
| Transient | Each resolution | Lightweight objects with no shared state | Injected builders |

## Captive dependencies

A long-lived service must **not** depend on a shorter-lived one: the scoped service would be
"captured" forever (a `DbContext` shared across threads = data corruption).

| Consumer ↓ / Dependency → | Singleton | Scoped | Transient |
|---|---|---|---|
| Singleton | ✅ | ❌ | ⚠️ (lives as a singleton) |
| Scoped | ✅ | ✅ | ✅ |
| Transient | ✅ | ✅ | ✅ |

If a singleton (`BackgroundService`, cache) needs something scoped, inject
`IServiceScopeFactory` and create a scope per unit of work:

```csharp
public sealed class NightlyReconciliation(IServiceScopeFactory scopeFactory)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IOrderRepository orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        IReadOnlyList<Order> placed = await orders.ListAsync(new OrdersInStatus(OrderStatus.Placed), cancellationToken);
        // ... Reconcile.
        _ = placed.Count;
    }
}
```

## Keyed services

Since .NET 8, several implementations of the same interface are registered with a key, the basis
for Strategy and Factory without a `switch`:

```csharp
public sealed class OrderExportService([FromKeyedServices("pdf")] IOrderExporter pdfExporter)
{
    public Task<byte[]> ExportPdfAsync(Order order, CancellationToken cancellationToken = default) =>
        pdfExporter.ExportAsync(order, cancellationToken);
}
```

| Need | Form |
|---|---|
| Fixed key in code | `[FromKeyedServices("key")]` on the constructor or on the endpoint parameter |
| Key at runtime | A factory that calls `GetRequiredKeyedService<T>(key)` ([creational.md](creational.md#factory)) |
| All implementations | Inject `IEnumerable<T>` |

## One extension method per feature

`Program.cs` only composes; each feature registers its own services:

```csharp
public static class SalesModule
{
    public static IServiceCollection AddSales(
        this IServiceCollection services, IConfiguration configuration, Action<DbContextOptionsBuilder> configureDatabase)
    {
        services.AddSalesOptions();
        services.AddSalesPersistence(configureDatabase);
        services.AddSalesUseCases();
        services.AddShippingCosts();
        services.AddCatalogs();
        services.AddOrderExport();
        services.AddNotifications(configuration);
        services.AddScoped<IDomainEventSubscriber<OrderPlaced>, LogOrderPlacedSubscriber>();
        return services;
    }

    public static WebApplication UseSales(this WebApplication app)
    {
        app.MapOrderEndpoints();
        return app;
    }
}
```

## Validate the container at startup

```csharp
public static class HostConfiguration
{
    public static WebApplicationBuilder ValidateServices(this WebApplicationBuilder builder)
    {
        builder.Host.UseDefaultServiceProvider(options =>
        {
            // Detects captive dependencies.
            options.ValidateScopes = true;

            // Detects unregistered services at build time.
            options.ValidateOnBuild = true;
        });
        return builder;
    }
}
```

In the `Development` environment, ASP.NET Core already enables both validations; enable them in
integration tests too, to catch registration errors before production.

## Rules

- Inject through the constructor (primary constructors). Avoid `IServiceProvider` in business
  logic: only factories and infrastructure may use it.
- Register interfaces, not concrete classes, except for internal services with no variation.
- In reusable libraries use `TryAdd*` so you do not overwrite the consumer's registrations.
- Do not call `BuildServiceProvider()` inside `ConfigureServices`: it creates a second container
  with duplicate singletons.
- Decorators must have the same lifetime as (or a shorter one than) the decorated service.
