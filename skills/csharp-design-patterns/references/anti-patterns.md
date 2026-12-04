# Anti-patterns and how to fix them

Common mistakes when applying patterns in C# / .NET and what to do instead.

## Contents
- [Over-engineering](#over-engineering)
- [Generic repository over EF Core](#generic-repository-over-ef-core)
- [Service Locator](#service-locator)
- [Static singleton with state](#static-singleton-with-state)
- [God class](#god-class)
- [Anemic model with scattered rules](#anemic-model-with-scattered-rules)
- [Exceptions as control flow](#exceptions-as-control-flow)
- [Others](#others)

## Over-engineering

**Symptom**: interface + factory + strategy + decorator for a calculation that has a single
variant and ten lines.

**Fix**: implement the straightforward version. Introduce the pattern when a real second
variant appears. For duplicated code, follow the rule of three: abstract on the third repetition.

## Generic repository over EF Core

```csharp
// ❌ Mirrors DbSet<T> and leaks IQueryable: the abstraction hides nothing.
public interface IRepository<T> where T : class
{
    IQueryable<T> Query();
    Task<T?> FindAsync(object id);
    void Add(T entity);
    void Remove(T entity);
}
```

**Problems**: queries are still written with EF LINQ outside the repository,
`Include` and `AsNoTracking` get scattered, and testing with a test double does not reproduce the translation to SQL.

**Fix**: repositories **per aggregate** with business methods
([data-access.md](data-access.md#repository)), or `DbContext` directly for reads.

## Service Locator

```csharp
// ❌ Hidden dependencies: the constructor does not say what the class needs.
public sealed class LocatorBasedOrderService(IServiceProvider services)
{
    public decimal ShippingCost(Order order) =>
        services.GetRequiredService<ShippingCostCalculator>().Calculate(order, "standard").Value;
}

// ✅ Explicit dependencies that can be verified at startup.
public sealed class ExplicitOrderService(ShippingCostCalculator shipping)
{
    public Result<decimal> ShippingCost(Order order) => shipping.Calculate(order, "standard");
}
```

Valid exception: infrastructure factories and dispatchers (see
[creational.md](creational.md#factory) and [cqrs.md](cqrs.md#dispatcher-mediator)).

## Static singleton with state

```csharp
// ❌ Mutable global state: not thread-safe and it pollutes tests.
public static class GlobalOrderCounter
{
    public static int Count;
}
```

**Fix**: a service registered as a singleton in DI, immutable or with synchronization
(`Interlocked`, `Lock`), or move the state to the database.

## God class

**Symptom**: `OrderService` with 40 methods that creates, places, cancels, exports, sends emails
and computes reports; 15 dependencies in the constructor.

**Fix**: one handler per use case ([cqrs.md](cqrs.md)), Facade only to orchestrate
specific processes, Strategy for the variants.

## Anemic model with scattered rules

**Symptom**: entities with public setters and services that do
`order.Status = OrderStatus.Paid` without validating the previous state.

**Fix**: private setters and methods that protect the rules (`order.MarkPaid()`
returns `Result`), as in [sample-domain.md](sample-domain.md#entities).

## Exceptions as control flow

**Symptom**: `throw new ValidationException(...)` for expected errors and a middleware that
turns them into 400.

**Fix**: Result pattern ([application-patterns.md](application-patterns.md#result)).
Reserve exceptions for the exceptional.

## Others

| Anti-pattern | Fix |
|---|---|
| CQRS with two databases without a measured need | Level 1: separate handlers over the same database |
| Mediator for everything, even simple internal calls | Inject the service directly |
| `async void` in handlers or events | `async Task`; `async void` only in UI event handlers |
| `new HttpClient()` per request | `IHttpClientFactory` / typed clients |
| `DbContext` injected into a singleton | `IServiceScopeFactory` + a scope per operation |
| Decorators that change the business logic | Move the rule to the handler or the entity |
| Deep inheritance to reuse code | Composition: Strategy, Decorator |
| Paid libraries or libraries that became commercial (MediatR 13+, AutoMapper 15+, MassTransit 9+, FluentAssertions 8+…) | Permissive alternatives from [licensing.md](licensing.md); verify with `scripts/check-licenses.sh` |
