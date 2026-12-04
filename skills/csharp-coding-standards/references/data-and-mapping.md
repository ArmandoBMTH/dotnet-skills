# Data access, mapping and external libraries

How the code of data classes and of the boundaries with other systems is written. EF Core model
configuration, column types and migrations are in the `entity-framework-core` skill; pattern
choice (Repository, Adapter, Anti-Corruption Layer) is in `csharp-design-patterns`.

## Contents
- [Principle: C# always follows .NET conventions](#principle-c-always-follows-net-conventions)
- [EF Core entities](#ef-core-entities)
- [Repositories and data access classes](#repositories-and-data-access-classes)
- [Query rows with Dapper or ADO.NET](#query-rows-with-dapper-or-adonet)
- [DTOs, requests and responses](#dtos-requests-and-responses)
- [Mapping between layers](#mapping-between-layers)
- [External JSON contracts](#external-json-contracts)
- [Third-party SDKs and libraries](#third-party-sdks-and-libraries)
- [Aliases, global usings and name clashes](#aliases-global-usings-and-name-clashes)
- [Configuration options](#configuration-options)
- [Native interop (P/Invoke)](#native-interop-pinvoke)

## Principle: C# always follows .NET conventions

The names of the database, the JSON or a native API do **not** dictate the names in C#. In C#
everything is PascalCase in English, and the translation to the external name is declared in a
single place: EF Core convention, SQL column alias, `[JsonPropertyName]`, serializer naming
policy. The only exception is P/Invoke, which keeps the native names.

| External source | In C# | Where it is translated |
|---|---|---|
| Column `customer_id` | `CustomerId` | EF Core snake_case convention or Dapper `MatchNamesWithUnderscores` |
| JSON `eta_days` | `EstimatedTransitDays` | `[JsonPropertyName("eta_days")]` |
| JSON entirely in `snake_case` | `ServiceCode` | `JsonNamingPolicy.SnakeCaseLower` or a source generator context |
| Configuration key `Smtp:Host` | `SmtpOptions.Host` | Options binding (case-insensitive) |
| Native function `GetTickCount64` | `GetTickCount64` | No translation (P/Invoke) |

## EF Core entities

Two valid styles; one per project, not mixed within the same aggregate.

**Anemic entity** (CRUD, Database First, simple models): `{ get; set; }` properties with
`required` for mandatory ones.

```csharp
public sealed class Customer
{
    public Guid Id { get; set; }

    public required string FullName { get; set; }

    public required string Email { get; set; }

    public string? Phone { get; set; }

    public List<Address> Addresses { get; } = [];
}
```

**Domain entity** (business rules): protected state, a factory and named methods.

```csharp
public sealed class Order
{
    private readonly List<OrderLine> _lines = [];

    // Required by the persistence framework to materialize existing rows.
    private Order()
    {
    }

    public Guid Id { get; private init; }

    public string Number { get; private init; } = string.Empty;

    public OrderStatus Status { get; private set; } = OrderStatus.Draft;

    public IReadOnlyList<OrderLine> Lines => _lines;

    public static Order Create(string number, Guid customerId)
    {
        // Implementation omitted.
    }

    public void AddLine(string sku, int quantity, decimal unitPrice)
    {
        // Implementation omitted.
    }
}
```

Rules for both:

- Key: `Id`; foreign keys: `<Navigation>Id` (`CustomerId`); reference navigation in singular
  (`Customer`), collection navigation in plural (`Lines`).
- Collection navigations initialized (`= []`) and without a public `set`. With a backing field,
  name it `_<property in camelCase>` (`_lines`): EF Core discovers it by convention (verified
  with EF Core 10.0.15 and SQLite, also for properties that use `field`).
- `private set` / `private init` for what only the type itself changes; EF Core assigns through
  the backing field.
- No `virtual` on navigations (do not use lazy-loading proxies).
- No data annotations mixed with fluent configuration: configuration goes in
  `IEntityTypeConfiguration<T>` (`OrderConfiguration`).
- Never `record` for entities. Never return entities outside the application: map to DTOs.
- Computed properties (`Total`) with `=>`; ignore them in the configuration if they are not persisted.
- `DateTimeOffset`, or `DateTime` in UTC with a `Utc` suffix in the name when it is not obvious
  (`CreatedAtUtc`).

## Repositories and data access classes

```csharp
// Commands: the repository loads and adds aggregates; the unit of work saves.
public sealed class OrderRepository(SalesDbContext dbContext) : IOrderRepository
{
    public Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public void Add(Order order) => dbContext.Orders.Add(order);
}

// Queries: a reader projects straight to DTOs, without tracking or loading aggregates.
public sealed class OrderSummaryReader(SalesDbContext dbContext) : IOrderSummaryReader
{
    public async Task<IReadOnlyList<OrderSummaryDto>> ListByCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        await dbContext.Orders
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.Number)
            .Select(o => new OrderSummaryDto(o.Id, o.Number, o.Status))
            .ToListAsync(cancellationToken);
}
```

- A `<Aggregate>Repository` class that implements `I<Aggregate>Repository`; the `DbContext` is
  injected through the primary constructor (`dbContext`) or stored in
  `private readonly SalesDbContext _dbContext`.
- Method names: repositories `FindAsync` (may not exist, returns `T?`), `GetAsync` (must exist), `ExistsAsync`,
  `Add`/`Remove` (synchronous in EF Core); readers `ListBy<Criterion>Async`, `CountAsync`; the unit of work
  `SaveChangesAsync` (a repository never saves: `csharp-design-patterns`).
- Return a materialized `IReadOnlyList<T>`, not `IQueryable<T>` or a modifiable `List<T>`.
- Projection to DTOs inside the query (`Select(o => new ...)`): only the needed columns travel.
- `CancellationToken` on every asynchronous method.
- SQL constants in a named `const string` (`SelectActiveCustomersSql`) and raw string literals
  (`"""`) for multiline SQL.

## Query rows with Dapper or ADO.NET

```csharp
internal sealed class CustomerRow
{
    public required long CustomerId { get; init; }

    public required string FullName { get; init; }

    public required DateTime CreatedAtUtc { get; init; }
}

// Once at startup: maps customer_id → CustomerId.
DefaultTypeMap.MatchNamesWithUnderscores = true;

CustomerRow row = await connection.QuerySingleAsync<CustomerRow>(
    "SELECT customer_id, full_name, created_at_utc FROM customer WHERE customer_id = @CustomerId",
    new { CustomerId = customerId });
```

- Row type `<Concept>Row`, `internal sealed`, with PascalCase `required ... { get; init; }`
  properties. Dapper (Apache-2.0) assigns `init` properties (verified with 2.1.100).
- `snake_case` columns: `MatchNamesWithUnderscores` or aliases in the query
  (`customer_id AS CustomerId`); never `customer_id` properties.
- PascalCase named parameters in the query (`@CustomerId`) and an anonymous object with the same
  name. Always parameters, never concatenation (see `dotnet-owasp-security`).
- The row does not leave the infrastructure layer: map it to a DTO or to the domain.

## DTOs, requests and responses

```csharp
public sealed record OrderDto(Guid Id, string Number, string Status, decimal Total, IReadOnlyList<OrderLineDto> Lines);

public sealed record CreateOrderRequest
{
    public required Guid CustomerId { get; init; }

    public required IReadOnlyList<CreateOrderLineRequest> Lines { get; init; }
}
```

- Immutable `sealed record` types. Positional when there are few fields without validation or
  per-property documentation; with a body (`required`/`init`) when there are many fields, default
  values or attributes.
- A suffix that matches the role, used consistently: `...Request`/`...Response` in the HTTP API,
  `...Dto` or `...Model` in the application, `...Command`/`...Query` in CQRS,
  `...Message`/`...Event` in messaging.
- Collections as `IReadOnlyList<T>`; never `null`; return an empty list instead.
- Domain enumerations exposed as text (`Status` as a `string` or `JsonStringEnumConverter<T>`),
  not as numbers.

## Mapping between layers

By default, **explicit manual mapping**: it is visible, debuggable, and the compiler warns when
you rename something.

| Direction | Name | Where |
|---|---|---|
| Domain → read model | `ToDto()`, `ToResponse()` | The layer that defines the DTO |
| Request → command/domain | `ToCommand()`, `Order.Create(...)` | Web or application layer |
| Row/external contract → application | `ToShippingQuote()`, `ToDomain()` | Infrastructure |
| Domain → persistence (when they are separate models) | `ToEntity()` / `ToDomain()` | Infrastructure |

```csharp
public static class OrderMappings
{
    extension(Order order)
    {
        public OrderDto ToDto() => new(order.Id, order.Number, order.Status.ToString(), order.Total,
            [.. order.Lines.Select(ToLineDto)]);
    }

    private static OrderLineDto ToLineDto(OrderLine line) => new(line.Sku, line.Quantity, line.UnitPrice);
}
```

- A static `<Concept>Mappings` class, one file per aggregate, in the layer that knows both types.
- A mapping does no I/O, does not validate business rules and does not throw for expected data.
- With many repetitive types, a compile-time code generator without reflection:
  **Riok.Mapperly** (Apache-2.0, 4.3.1 verified on `net10.0`):

```csharp
[Mapper]
internal static partial class CustomerMapper
{
    public static partial CustomerDto ToDto(this CustomerRow row);
}
```

- **Do not use AutoMapper 15+** (commercial license). Mapster (MIT) is another option. Before
  adding any package, apply the licensing policy of `csharp-design-patterns`.
- In `IQueryable` queries, project with `Select` (or with generator projections that produce
  expressions), not with methods that run in memory.

## External JSON contracts

```csharp
internal sealed class CarrierRateResponse
{
    [JsonPropertyName("service_code")]
    public required string ServiceCode { get; init; }

    [JsonPropertyName("amount_minor")]
    public required long AmountMinor { get; init; }

    [JsonPropertyName("eta_days")]
    public int? EstimatedTransitDays { get; init; }
}
```

- One type per external contract, `internal sealed`, in infrastructure; it is translated to your
  own type before leaving that layer (`ToShippingQuote()`).
- Meaningful C# names even when the external name is abbreviated (`eta_days` →
  `EstimatedTransitDays`).
- For a whole contract in `snake_case` or `kebab-case`, instead of one attribute per property:
  - `JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower`, or
  - a System.Text.Json source generator context (verified on .NET 10):

```csharp
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(CarrierRateResponse[]))]
internal sealed partial class CarrierJsonContext : JsonSerializerContext;
```

- `[JsonNamingPolicy(...)]` on types or properties **is from .NET 11**: do not use it.
- External enum values with `[JsonStringEnumMemberName("in_transit")]` on the PascalCase member
  (`InTransit`).

## Third-party SDKs and libraries

- Wrap the SDK behind your own interface named after the capability, not the vendor:
  `IPaymentGateway`, `IEmailSender`, `IObjectStorage`. The implementation does carry the vendor
  name: `<Vendor>PaymentGateway`.
- SDK types do not appear in the public signatures of the domain or the application; the adapter
  translates the SDK inputs, outputs and exceptions into your own types.
- DI registration in an `Add<Capability>` extension method (`AddPaymentGateway`) with
  `<Vendor>Options` options.
- One file and one class per adapter; SDK mappings in `<Vendor>Mappings`.
- Do not inherit from SDK types unless its documentation says so; compose.

## Aliases, global usings and name clashes

```csharp
// Name clash with MyApp.Sales.Domain.Order.
using VendorOrder = Vendor.Sdk.Models.Order;

// Alias any type (C# 12+).
using Coordinates = (double Latitude, double Longitude);
```

- Aliases with a descriptive name when two types share a name; never one-letter aliases.
- `global using` only for namespaces that almost the whole project uses, in a single
  `GlobalUsings.cs` file or with `<Using Include="..." />` in the `.csproj`; not scattered.
- `using` outside the `namespace`, `System.*` first and the rest in alphabetical order.
- `extern alias` only when two assemblies expose the same fully qualified name.

## Configuration options

```csharp
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    [Required]
    public required string Host { get; init; }

    [Range(1, 65535)]
    public int Port { get; init; } = 587;
}
```

- An `<Area>Options` class with a constant `SectionName`; PascalCase properties equal to the
  configuration keys.
- `init` so they are not modified after binding; validate with `ValidateDataAnnotations()` and
  `ValidateOnStart()`.
- Consumed through `IOptions<T>`/`IOptionsMonitor<T>`; store `options.Value` in an `_options`
  field if it is used in several methods.

## Native interop (P/Invoke)

```csharp
internal static partial class Kernel32
{
    [LibraryImport(nameof(Kernel32), SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool QueryPerformanceCounter(out long lpPerformanceCount);
}
```

- `[LibraryImport]` (generated at compile time) instead of `[DllImport]`.
- A `static partial` class with the exact name of the native library (allows `nameof`).
- Methods, parameters and constants with **the same names and casing as the native API**
  (documented exception to the naming rules): suppress IDE1006/CA1707 for that folder in
  `.editorconfig` (`[**/Interop/**.cs]`).
- `SafeHandle` for native resources; .NET types that match the native ones (`uint` for
  `unsigned int`).
- The rest of the code does not call P/Invoke directly: a wrapper class with .NET names.
