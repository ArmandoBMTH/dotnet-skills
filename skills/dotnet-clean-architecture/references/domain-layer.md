# Domain layer

## Contents

- [Aggregates](#aggregates)
- [Entities and value objects](#entities-and-value-objects)
- [Identifiers](#identifiers)
- [Enumerations](#enumerations)
- [Rules and errors](#rules-and-errors)
- [Domain events](#domain-events)
- [Domain services, specifications and repositories](#domain-services-specifications-and-repositories)
- [EF Core without polluting the model](#ef-core-without-polluting-the-model)

## Aggregates

An aggregate is a consistency boundary loaded and saved as a whole: one folder per aggregate (`Orders/`, `Returns/`),
its root class at the folder's top. Rules:

- Change state only through methods that keep the rules (`order.Cancel(now)`); setters are private, collections exposed
  as `IReadOnlyList<T>` over a private list.
- Creation through a static factory returning `Result<T>` with every broken rule (`Order.Create(...)`).
- Reference other aggregates, of this module or another, **by identifier only**.
- Keep aggregates small: a change that needs two aggregates of the same module uses a domain event or a domain service;
  across modules, an integration event.
- Pass the time (`DateTimeOffset now`) and external data (prices) in; the domain calls nothing.

## Entities and value objects

| Type | Base | Equality | Example |
|---|---|---|---|
| Entity inside an aggregate | `Entity<TId>` | Identity | `OrderItem` |
| Value object (all fields) | `sealed record` with a private constructor and a `Create` factory returning `Result<T>` | Fields | `ShippingAddress`, `Sku` |
| Value object (chosen or normalized components, collections) | `ValueObject` | `GetEqualityComponents()` | A case-insensitive code |

Value objects validate and normalize once, at creation; code that holds one never checks it again. Map them with EF Core
10 complex types (`ComplexProperty`) or value converters.

## Identifiers

```csharp
public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.CreateVersion7());
}
```

Strongly typed identifiers prevent passing a `ProductId` where an `OrderId` is expected. Version 7 GUIDs are time
ordered (index friendly on PostgreSQL). Generated in the domain, never by the database, so events can carry them before
saving; `ApplyDomainConventions` tells EF Core so (otherwise a new child of a loaded aggregate is treated as existing).

## Enumerations

A plain C# `enum` for a closed set without behavior. `Enumeration<T>` when values carry behavior (`OrderStatus.IsPending`)
or must never be renumbered; stored by `Id` with `EnumerationConverter<T>`; looked up with `Enumeration.TryFromId<T>`.

## Rules and errors

- `<Aggregate>Errors.cs` is the catalog of expected failures with stable codes (`Order.NotPending`), the codes clients
  see in `errorCodes` (`dotnet-problem-details`).
- `Rules/` holds `IBusinessRule` classes when a rule is reused or has a name worth testing on its own; `Check(rule)`
  returns the rule's `Violation`.
- Validation errors carry the property they refer to (`Error.Validation(code, description, "lines")`).
- Exceptions only for programming errors (null arguments, impossible states).

## Domain events

```csharp
public sealed record OrderCreatedDomainEvent(DateTimeOffset OccurredAt, OrderId OrderId, IReadOnlyList<(Guid ProductId, int Quantity)> Lines)
    : DomainEvent(OccurredAt);
```

- Named in the past tense with the `DomainEvent` suffix, raised by the aggregate (`Raise`), dispatched before the commit
  by the module's unit of work.
- Carry what their handlers need; they never leave the module (the integration event is the public version).

## Domain services, specifications and repositories

- `Services/`: logic that needs several aggregates of the module or a policy object (pricing rules), with no I/O.
- `Specifications/`: reusable query criteria expressed in domain terms, evaluated by the repository
  (`csharp-design-patterns`).
- `Repositories/I<Aggregate>Repository.cs`: one per aggregate, methods named after use cases (`FindAsync(id, customerId)`),
  returning aggregates; no `IQueryable`, no `SaveChanges` (the unit of work saves). The interface belongs to the domain
  because it speaks the aggregate's language; the implementation is infrastructure.

## EF Core without polluting the model

- Private parameterless constructors for materialization (`// For EF Core.`), private setters, backing fields for
  collections (`UsePropertyAccessMode(PropertyAccessMode.Field)`).
- No data annotations in the domain; every mapping is an `IEntityTypeConfiguration<T>` in the module's infrastructure.
- Computed members (`Total`) are ignored in the mapping.
- Optimistic concurrency is infrastructure: the token is a shadow property added by `ApplyDomainConventions`, not a
  member of the aggregate.
