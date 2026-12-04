# Structural patterns

They solve **how objects are composed** to integrate, extend or simplify without modifying
existing code. Domain types: [sample-domain.md](sample-domain.md).

## Contents
- [Adapter](#adapter)
- [Decorator](#decorator)
- [Facade](#facade)
- [Proxy](#proxy)
- [Composite](#composite)

## Adapter

**Problem**: an external SDK or API has a contract you do not control and that does not fit your
model. If its type is used throughout the application, switching providers forces you to touch everything.

**Use it when** you integrate external services (email, payments, shipping, storage) or
legacy code. **Avoid it when** you control both sides: change the interface directly.

```csharp
// Our own contract, expressed in the domain language.
public interface IEmailSender
{
    Task<Result> SendAsync(string recipient, string subject, string htmlBody, CancellationToken cancellationToken = default);
}

// External SDK (simulated): foreign signature and types.
public sealed class ThirdPartyMailClient
{
    public Task<int> DispatchAsync(ThirdPartyMessage message, CancellationToken cancellationToken) => Task.FromResult(202);
}

public sealed record ThirdPartyMessage(string Recipient, string Title, string Content, bool IsHtml);

// Adapter: translates our contract to the provider's and its codes to Result.
public sealed partial class ThirdPartyEmailSenderAdapter(ThirdPartyMailClient client, ILogger<ThirdPartyEmailSenderAdapter> logger)
    : IEmailSender
{
    public async Task<Result> SendAsync(string recipient, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        int status = await client.DispatchAsync(new ThirdPartyMessage(recipient, subject, htmlBody, IsHtml: true), cancellationToken);
        if (status is >= 200 and < 300)
        {
            return Result.Success();
        }

        // The provider's status is logged for operators, never returned to the caller.
        LogProviderRejected(logger, status);
        return Error.Unexpected("Email.SendFailed", "The email could not be sent.");
    }

    // High-performance logging generated at compile time (no boxing or template parsing per call).
    [LoggerMessage(Level = LogLevel.Warning, Message = "The email provider responded with status code {Status}")]
    private static partial void LogProviderRejected(ILogger logger, int status);
}
```

Rule: the provider's types (`ThirdPartyMessage`) **never leave** the adapter.

## Decorator

**Problem**: adding cross-cutting behavior (caching, logging, metrics, validation,
retries) by mixing it with business logic violates single responsibility.

**Use it when** the extra behavior wraps the operation without changing its logical
result. **Avoid it when** the behavior is part of the core of the business rule.

```csharp
public sealed record CustomerSummary(Guid Id, string Name);

public interface ICustomerReader
{
    Task<CustomerSummary?> GetAsync(Guid id, CancellationToken cancellationToken = default);
}

public sealed class CustomerReader(SalesDbContext dbContext) : ICustomerReader
{
    public Task<CustomerSummary?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Customers.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CustomerSummary(c.Id, c.Name))
            .FirstOrDefaultAsync(cancellationToken);
}

// Cache decorator: same interface, wraps the real implementation. Versioned key, only found values cached
// (the id comes from the client), no personal data in the cached DTO (dotnet-input-validation, dotnet-redis-patterns).
public sealed class CachedCustomerReader(ICustomerReader inner, HybridCache cache) : ICustomerReader
{
    private static readonly HybridCacheEntryOptions s_readOnly = new() { Flags = HybridCacheEntryFlags.DisableUnderlyingData };

    public async Task<CustomerSummary?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        string key = $"customer-summary:v1:{id:N}";
        CustomerSummary? cached = await cache.GetOrCreateAsync<CustomerSummary?>(
            key, static _ => ValueTask.FromResult<CustomerSummary?>(null), s_readOnly, cancellationToken: cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        CustomerSummary? summary = await inner.GetAsync(id, cancellationToken);
        if (summary is not null)
        {
            await cache.SetAsync(key, summary, cancellationToken: cancellationToken);
        }

        return summary;
    }
}

public static class CustomerReaderServiceCollectionExtensions
{
    public static IServiceCollection AddCustomerReader(this IServiceCollection services)
    {
        services.AddHybridCache();
        services.AddScoped<CustomerReader>();
        services.AddScoped<ICustomerReader>(serviceProvider =>
            new CachedCustomerReader(
                serviceProvider.GetRequiredService<CustomerReader>(),
                serviceProvider.GetRequiredService<HybridCache>()));
        return services;
    }
}
```

With the **Scrutor** library (MIT) the registration becomes
`services.AddScoped<ICustomerReader, CustomerReader>().Decorate<ICustomerReader, CachedCustomerReader>();`.
The order of the decorators matters: the last one registered is the outermost.

## Facade

**Problem**: an operation requires coordinating several subsystems (calculation, payment,
storage, email) and every consumer repeats that coordination.

**Use it when** you want a simple entry point to a multi-step process.
**Avoid it when** it would wrap a single call or turns into a "god class" holding the whole domain.

```csharp
public sealed partial class OrderConfirmationFacade(
    IOrderExporterFactory exporters,
    IEmailSender email,
    ILogger<OrderConfirmationFacade> logger)
{
    public async Task<Result> DeliverAsync(Order order, string recipient, CancellationToken cancellationToken = default)
    {
        if (order.Status != OrderStatus.Placed)
        {
            return OrderErrors.NotPlaced;
        }

        byte[] pdf = await exporters.Create("pdf").ExportAsync(order, cancellationToken);
        LogExported(logger, order.Number, pdf.Length);

        return await email.SendAsync(recipient, $"Order {order.Number}",
            string.Create(CultureInfo.InvariantCulture, $"<p>Your order {order.Number} for {order.Total:N2} {order.Currency} was placed.</p>"), cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {Number} exported ({Bytes} bytes)")]
    private static partial void LogExported(ILogger logger, string? number, int bytes);
}
```

In an application with CQRS, the **command handler** usually plays the role of the facade.

## Proxy

**Problem**: controlling access to an object: creating it only when it is used (lazy loading),
restricting it by permissions, or representing a remote resource.

**Use it when** creation is expensive and may not be needed, or permissions must be checked
before delegating. **Avoid it when** a Decorator expresses the same thing: the difference is one of
intent (Proxy controls access; Decorator adds behavior).

```csharp
public interface IReportGenerator
{
    Task<Result<byte[]>> GenerateAsync(Guid customerId, CancellationToken cancellationToken = default);
}

// The permission abstraction of dotnet-owasp-security and dotnet-clean-architecture.
public interface IPermissionChecker
{
    Task<bool> HasPermissionAsync(string permission, CancellationToken cancellationToken = default);
}

// Protection proxy + lazy loading of the real generator (expensive to initialize).
public sealed class ProtectedReportGenerator(Lazy<IReportGenerator> real, IPermissionChecker permissions) : IReportGenerator
{
    public async Task<Result<byte[]>> GenerateAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        // A missing permission is an expected outcome (403), not an exception.
        if (!await permissions.HasPermissionAsync("read:reports", cancellationToken))
        {
            return Error.Forbidden("Reports.Forbidden", "No permission to generate reports.");
        }

        return await real.Value.GenerateAsync(customerId, cancellationToken);
    }
}
```

Other proxies .NET already provides: the *typed clients* of `IHttpClientFactory` (remote proxy),
EF Core lazy-loading proxies and `System.Reflection.DispatchProxy` for dynamic proxies.

## Composite

**Problem**: tree structures (composite rules, menus, categories) where a leaf and a
group must be treated the same way.

**Use it when** the rules combine into hierarchies and the client must not distinguish a leaf from a
group. **Avoid it when** the structure is a flat list.

```csharp
public interface IDiscountRule
{
    decimal Calculate(Order order);
}

public sealed class PercentageDiscount(decimal percentage) : IDiscountRule
{
    public decimal Calculate(Order order) => order.Subtotal * percentage;
}

public sealed class VolumeDiscount(decimal minimumSubtotal, decimal amount) : IDiscountRule
{
    public decimal Calculate(Order order) => order.Subtotal >= minimumSubtotal ? amount : 0m;
}

// Composite: combines child rules and behaves like one more rule.
public sealed class BestOfDiscount(params IReadOnlyList<IDiscountRule> rules) : IDiscountRule
{
    public decimal Calculate(Order order) => rules.Count == 0 ? 0m : rules.Max(r => r.Calculate(order));
}

public sealed class SumOfDiscounts(params IReadOnlyList<IDiscountRule> rules) : IDiscountRule
{
    public decimal Calculate(Order order) => rules.Sum(r => r.Calculate(order));
}
```

`new SumOfDiscounts(new VolumeDiscount(50_000m, 1_000m), new BestOfDiscount(new PercentageDiscount(0.05m), new PercentageDiscount(0.03m)))`
composes a tree of rules evaluated with a single call. For deep trees or trees evaluated
on *hot paths*, validate the cost with the **csharp-algorithm-complexity** skill.
