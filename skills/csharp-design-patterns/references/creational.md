# Creational patterns

They solve **how objects are created** when a direct `new` couples or complicates the code.
Domain types: [sample-domain.md](sample-domain.md).

## Contents
- [Factory](#factory)
- [Abstract Factory](#abstract-factory)
- [Builder](#builder)
- [Prototype](#prototype)
- [Singleton](#singleton)

## Factory

**Problem**: the concrete type depends on a runtime value (format, country,
provider) or creation requires validation.

**Use it when**
- You must choose among several implementations of an interface based on a value (`"pdf"`, `"xml"`).
- Creating a valid object requires rules (static factory method that returns `Result`).

**Avoid it when** there is only one implementation: inject the interface directly.

### Variant 1: static factory method (value objects with validation)

```csharp
public sealed record Sku
{
    private Sku(string value) => Value = value;

    public string Value { get; }

    public static Result<Sku> Create(string? raw)
    {
        string value = (raw ?? string.Empty).Trim().ToUpperInvariant();
        bool validLength = value.Length is >= 3 and <= 50;
        bool validChars = value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
        return validLength && validChars
            ? new Sku(value)
            : Error.Validation("Sku.Invalid", "The SKU must have 3 to 50 characters: letters, digits or hyphens.");
    }
}
```

The private constructor guarantees that an invalid `Sku` **cannot exist** in the system.

### Variant 2: factory over DI with keyed services (.NET 8+)

```csharp
public interface IOrderExporter
{
    Task<byte[]> ExportAsync(Order order, CancellationToken cancellationToken = default);
}

public sealed class PdfOrderExporter : IOrderExporter
{
    public Task<byte[]> ExportAsync(Order order, CancellationToken cancellationToken = default) =>
        // Real implementation: SkiaSharp SKDocument.CreatePdf (MIT).
        Task.FromResult("%PDF-1.7"u8.ToArray());
}

public sealed class XmlOrderExporter : IOrderExporter
{
    public Task<byte[]> ExportAsync(Order order, CancellationToken cancellationToken = default) =>
        Task.FromResult(Encoding.UTF8.GetBytes($"<Order Id=\"{order.Id}\" Total=\"{order.Total}\" />"));
}

public interface IOrderExporterFactory
{
    IOrderExporter Create(string format);
}

public sealed class OrderExporterFactory(IServiceProvider services) : IOrderExporterFactory
{
    public IOrderExporter Create(string format) =>
        services.GetKeyedService<IOrderExporter>(format.ToLowerInvariant())
        ?? throw new NotSupportedException($"Unsupported export format: {format}");
}

public static class OrderExportServiceCollectionExtensions
{
    public static IServiceCollection AddOrderExport(this IServiceCollection services)
    {
        services.AddKeyedSingleton<IOrderExporter, PdfOrderExporter>("pdf");
        services.AddKeyedSingleton<IOrderExporter, XmlOrderExporter>("xml");
        services.AddSingleton<IOrderExporterFactory, OrderExporterFactory>();
        return services;
    }
}
```

- The factory is the **only** place that uses `IServiceProvider`; the business logic receives
  `IOrderExporterFactory`. That way it does not become a *Service Locator*.
- If the key is known at compile time, inject directly:
  `([FromKeyedServices("pdf")] IOrderExporter exporter)`.
- Adding a format = one class + one registration line. No `switch` changes.

### Variant 3: classic Factory Method (GoF)

A base class defines the algorithm and delegates creation to a virtual method that subclasses
override. In modern .NET, variant 2 (composition) is preferred; use the classic one only
when a justified inheritance hierarchy already exists (see
[behavioral.md](behavioral.md#template-method)).

## Abstract Factory

**Problem**: you create **families** of objects that must be compatible with each other. Example:
each payment gateway has its charge client and its refund client; mixing
gateways would be a bug.

**Use it when** switching provider/platform means changing several objects at once.
**Avoid it when** the objects are unrelated: use independent factories.

```csharp
public interface IPaymentClient
{
    Task<string> ChargeAsync(Order order, CancellationToken cancellationToken = default);
}

public interface IRefundClient
{
    Task RefundAsync(string transactionId, decimal amount, CancellationToken cancellationToken = default);
}

public interface IPaymentGatewayFactory
{
    IPaymentClient CreatePaymentClient();
    IRefundClient CreateRefundClient();
}

public sealed class AlphaGatewayFactory : IPaymentGatewayFactory
{
    public IPaymentClient CreatePaymentClient() => new AlphaPaymentClient();
    public IRefundClient CreateRefundClient() => new AlphaRefundClient();

    private sealed class AlphaPaymentClient : IPaymentClient
    {
        public Task<string> ChargeAsync(Order order, CancellationToken cancellationToken = default) =>
            Task.FromResult($"ALPHA-{order.Id:N}");
    }

    private sealed class AlphaRefundClient : IRefundClient
    {
        public Task RefundAsync(string transactionId, decimal amount, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}

public sealed class PaymentGatewayOptions
{
    public const string SectionName = "PaymentGateway";
    public string Provider { get; set; } = "alpha";
}

public static class PaymentGatewayServiceCollectionExtensions
{
    public static IServiceCollection AddPaymentGateway(this IServiceCollection services)
    {
        services.AddOptions<PaymentGatewayOptions>().BindConfiguration(PaymentGatewayOptions.SectionName);
        services.AddKeyedSingleton<IPaymentGatewayFactory, AlphaGatewayFactory>("alpha");
        // Each additional provider is registered with its own key (for example, "beta").
        services.AddSingleton(serviceProvider =>
        {
            string provider = serviceProvider.GetRequiredService<IOptions<PaymentGatewayOptions>>().Value.Provider;
            return serviceProvider.GetRequiredKeyedService<IPaymentGatewayFactory>(provider);
        });
        return services;
    }
}
```

The provider is switched through configuration and clients from different providers are never mixed.

## Builder

**Problem**: building an object with a lot of optional data, ordered steps or global
validation leads to unreadable constructors (`new Order(a, b, null, null, true, 0, ...)`).

**Use it when**
- Construction happens in steps and validity can only be checked at the end.
- You want a readable fluent API (document generators, queries, test data).

**Avoid it when** a `record` or a class with `required` properties and initializers is enough.

```csharp
public sealed class OrderBuilder
{
    private Guid? _customerId;
    private string _currency = "USD";
    private decimal _shippingRate;
    private readonly List<OrderLine> _lines = [];

    public OrderBuilder ForCustomer(Guid customerId)
    {
        _customerId = customerId;
        return this;
    }

    public OrderBuilder InCurrency(string currency)
    {
        _currency = currency;
        return this;
    }

    public OrderBuilder AddLine(string description, decimal quantity, decimal unitPrice)
    {
        _lines.Add(new OrderLine(description, quantity, unitPrice));
        return this;
    }

    public OrderBuilder WithShippingRate(decimal rate)
    {
        _shippingRate = rate;
        return this;
    }

    public Result<Order> Build()
    {
        if (_customerId is null)
        {
            return Error.Validation("Order.NoCustomer", "The customer is missing.");
        }

        if (_lines.Count == 0)
        {
            return OrderErrors.NoLines;
        }

        var order = new Order(_customerId.Value, _currency, _lines);
        order.ApplyShippingCost(decimal.Round(order.Subtotal * _shippingRate, 2, MidpointRounding.AwayFromZero));
        return order;
    }
}
```

Usage:

```csharp
public static class OrderBuilderUsage
{
    public static Result<Order> Example(Guid customerId) =>
        new OrderBuilder()
            .ForCustomer(customerId)
            .AddLine("Consulting", 10, 850m)
            .AddLine("Annual license", 1, 12_000m)
            .WithShippingRate(0.05m)
            .Build();
}
```

**Test Data Builder**: the same technique, starting from valid defaults (a customer and one
line), lets tests specify only what matters, for example
`new OrderTestBuilder().WithoutLines().Build()` to check the `NoLines` rule.

## Prototype

**Problem**: creating variants of an existing object without repeating its whole construction.

**Use it when** you have templates (recurring drafts, base configurations) that are
copied and adjusted. In C# it is implemented with `record` and `with` expressions.

**Avoid it when** the object has identity or shared mutable state: `with` makes a
**shallow** copy (collections are shared). Use immutable collections.

```csharp
public sealed record RecurringOrderTemplate(
    Guid CustomerId,
    string Currency,
    ImmutableArray<(string Description, decimal Quantity, decimal UnitPrice)> Lines,
    decimal ShippingRate);

public static class RecurringOrders
{
    public static RecurringOrderTemplate ForNewCurrency(RecurringOrderTemplate template, string currency) =>
        // Clones and changes only the currency.
        template with { Currency = currency };

    public static Result<Order> Materialize(RecurringOrderTemplate template)
    {
        OrderBuilder builder = new OrderBuilder()
            .ForCustomer(template.CustomerId)
            .InCurrency(template.Currency)
            .WithShippingRate(template.ShippingRate);
        foreach ((string description, decimal quantity, decimal unitPrice) in template.Lines)
        {
            builder.AddLine(description, quantity, unitPrice);
        }

        return builder.Build();
    }
}
```

## Singleton

**Problem**: sharing a single expensive or stateless instance across the whole application.

**Use it when** the object is **thread-safe** and does not hold data from a request or
user: read-only catalogs, long-lived typed HTTP clients, `TimeProvider`.

**Avoid it when** it holds per-request mutable state, or depends on *scoped* services
(captive dependency, see [dependency-injection.md](dependency-injection.md#captive-dependencies)).

In .NET applications the Singleton is obtained through the **container lifetime**, not through a
static field:

```csharp
public sealed class CurrencyCatalog
{
    private readonly FrozenDictionary<string, int> _decimalsByCode;

    public CurrencyCatalog() =>
        _decimalsByCode = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["USD"] = 2, ["EUR"] = 2, ["GBP"] = 2, ["JPY"] = 0,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public bool IsSupported(string code) => _decimalsByCode.ContainsKey(code);
    public int DecimalsFor(string code) => _decimalsByCode.GetValueOrDefault(code, 2);
}

public static class CatalogServiceCollectionExtensions
{
    public static IServiceCollection AddCatalogs(this IServiceCollection services)
    {
        services.AddSingleton<CurrencyCatalog>();

        // Injectable clock that tests can replace.
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
```

Only in libraries without a DI container, use the classic thread-safe form:

```csharp
public sealed class LegacyConfigurationReader
{
    private static readonly Lazy<LegacyConfigurationReader> s_lazyInstance = new(() => new LegacyConfigurationReader());

    private LegacyConfigurationReader() { }

    public static LegacyConfigurationReader Instance => s_lazyInstance.Value;
}
```
