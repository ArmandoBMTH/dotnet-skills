# Sample domain: sales

Every example in the skill uses this model. For brevity, the code blocks omit
`namespace` and `using`; in the real project use file-scoped namespaces
(`namespace MyApp.Sales;`) and one public type per file.

## Contents
- [Project and usings](#project-and-usings)
- [Building blocks: Error, Result and events](#building-blocks-error-result-and-events)
- [Entities](#entities)
- [Rules the model protects](#rules-the-model-protects)

## Project and usings

The examples were verified in a `Microsoft.NET.Sdk.Web` project (`net10.0`,
`ImplicitUsings` and `Nullable` enabled), generating the model schema for **SQL Server** and **PostgreSQL** (the
primary engines; see the **entity-framework-core** skill) and running them with SQLite only to exercise the code paths
of the skill itself. SQLite is a verification aid of this skill, not a choice for an application or its tests
(`dotnet-testing` keeps it out of data-behavior tests). Packages used for the verification:

```xml
<PackageReference Include="Microsoft.EntityFrameworkCore.Sqlite" Version="10.0.15" />
<PackageReference Include="Microsoft.Extensions.Http.Resilience" Version="10.11.1" />
<PackageReference Include="Microsoft.Extensions.Caching.Hybrid" Version="10.11.1" />
<PackageReference Include="Scrutor" Version="7.0.0" />
```

In addition to the web SDK's implicit usings, the examples use:

```text
System.Collections.Concurrent           System.Collections.Frozen
System.Collections.Immutable            System.ComponentModel.DataAnnotations
System.Diagnostics                      System.Globalization
System.Linq.Expressions                 System.Reflection
System.Text                             System.Text.Json
System.Threading.Channels               Microsoft.EntityFrameworkCore
Microsoft.EntityFrameworkCore.Diagnostics
Microsoft.EntityFrameworkCore.Metadata.Builders
Microsoft.Extensions.Caching.Hybrid     Microsoft.Extensions.Http.Resilience
Microsoft.Extensions.Options
```

Analyzer CA1716 warns that `Error` matches a Visual Basic reserved word; it is
the usual C# name for this pattern and the warning can be suppressed in `.editorconfig` if the
project is not consumed from VB.

## Building blocks: Error, Result and events

The samples use the `Error`, `ErrorType`, `Result` and `Result<T>` types of the
**csharp-result-pattern** skill (`assets/code`): a single Result representation for the whole
solution. The members these samples rely on:

| Member | Meaning |
|---|---|
| `Error.Validation/NotFound/Conflict/Failure(code, description)` | Creates an error; `ErrorType` decides the HTTP status |
| `error.Code`, `error.Description`, `error.Type` | Stable code, human-readable text, category |
| `Result.Success()`, `Result.Success(value)`, `Result.Failure<T>(error)` | Factories |
| `result.IsSuccess`, `result.IsFailure`, `result.Value`, `result.Error`, `result.Errors` | State, value and errors (`Error` is the first one) |
| Implicit conversions from `T` and from `Error` | `return order;` / `return OrderErrors.NotFound;` |
| `result.ToHttpResult()`, `result.ToCreatedHttpResult(location)` | Translation to Problem Details (RFC 9457) |

```csharp
public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}

public sealed record OrderPlaced(Guid OrderId, string Number, decimal Total, DateTimeOffset OccurredAt) : IDomainEvent;
```

## Entities

```csharp
public enum OrderStatus { Draft, Placed, Paid, Canceled }

public sealed class Customer
{
    // EF generates it when the entity is added (see the rules section below).
    public Guid Id { get; init; }

    public required string Name { get; init; }
    public required string AccountNumber { get; init; }
    public required string Email { get; init; }

    // ISO 3166-1 alpha-2.
    public required string Country { get; init; }
}

public sealed class OrderLine
{
    // Used by EF Core to materialize the entity.
    private OrderLine() { }

    public OrderLine(string description, decimal quantity, decimal unitPrice)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        ArgumentOutOfRangeException.ThrowIfNegative(unitPrice);
        Description = description;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal Amount => Quantity * UnitPrice;
}

public static class OrderErrors
{
    public static readonly Error NotDraft = Error.Conflict("Order.NotDraft", "Only a draft order can be placed.");
    public static readonly Error NotPlaced = Error.Conflict("Order.NotPlaced", "The order is not placed.");
    public static readonly Error AlreadyCanceled = Error.Conflict("Order.AlreadyCanceled", "The order is already canceled.");
    public static readonly Error PaidCannotBeCanceled = Error.Conflict("Order.PaidCannotBeCanceled", "A paid order requires a refund, not a cancellation.");
    public static readonly Error NoLines = Error.Failure("Order.NoLines", "The order must have at least one line.");

    public static readonly Error NotFound = Error.NotFound("Order.NotFound", "The order does not exist.");
}

public sealed class Order
{
    private readonly List<OrderLine> _lines = [];
    private readonly List<IDomainEvent> _domainEvents = [];

    // Used by EF Core to materialize the entity.
    private Order() { }

    public Order(Guid customerId, string currency, IEnumerable<OrderLine> lines)
    {
        CustomerId = customerId;
        Currency = currency;
        _lines.AddRange(lines);
        if (_lines.Count == 0)
        {
            throw new ArgumentException(OrderErrors.NoLines.Description, nameof(lines));
        }
    }

    // EF generates it when the entity is added.
    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }
    public string Currency { get; private set; } = "USD";
    public string? Number { get; private set; }
    public OrderStatus Status { get; private set; } = OrderStatus.Draft;
    public DateTimeOffset? PlacedAt { get; private set; }
    public decimal ShippingCost { get; private set; }
    public string? CancellationReason { get; private set; }

    public IReadOnlyList<OrderLine> Lines => _lines;
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;
    public decimal Subtotal => _lines.Sum(l => l.Amount);
    public decimal Total => Subtotal + ShippingCost;

    public void ApplyShippingCost(decimal shippingCost)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(shippingCost);
        ShippingCost = shippingCost;
    }

    public Result Place(string number, DateTimeOffset placedAt)
    {
        if (Status != OrderStatus.Draft)
        {
            return OrderErrors.NotDraft;
        }

        Number = number;
        PlacedAt = placedAt;
        Status = OrderStatus.Placed;
        _domainEvents.Add(new OrderPlaced(Id, number, Total, placedAt));
        return Result.Success();
    }

    public Result MarkPaid()
    {
        if (Status != OrderStatus.Placed)
        {
            return OrderErrors.NotPlaced;
        }

        Status = OrderStatus.Paid;
        return Result.Success();
    }

    public Result Cancel(string reason)
    {
        if (Status == OrderStatus.Canceled)
        {
            return OrderErrors.AlreadyCanceled;
        }

        if (Status == OrderStatus.Paid)
        {
            return OrderErrors.PaidCannotBeCanceled;
        }

        Status = OrderStatus.Canceled;
        CancellationReason = reason;
        return Result.Success();
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
```

## Rules the model protects

- Setters are private: the state only changes through methods with rules (`Place`, `Cancel`).
- Business rule violations return `Result`; invalid arguments throw
  exceptions (they are programmer errors, not user errors).
- Domain events accumulate in the entity and are published after saving
  (see [behavioral.md](behavioral.md#observer) and [application-patterns.md](application-patterns.md#outbox)).
- `Guid` keys are **not** assigned in the constructor: EF generates them when the entity is added
  (`Add`) with the optimal algorithm for each engine. On **SQL Server** it uses a sequential GUID;
  `Guid.CreateVersion7()` is not sequential there (SQL Server sorts `uniqueidentifier` by the
  last bytes, which are random in UUIDv7) and fragments the index. On **PostgreSQL** EF
  generates UUIDv7, which is ordered. Details and verification in the **entity-framework-core** skill
  (`references/sqlserver.md` and `references/postgresql.md`).
