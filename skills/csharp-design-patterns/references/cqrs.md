# CQRS (Command Query Responsibility Segregation)

Separating the operations that **modify** state (commands) from the ones that **read** (queries),
each with its own model and handler. Domain types: [sample-domain.md](sample-domain.md).

## Contents
- [When to use it](#when-to-use-it)
- [CQRS levels](#cqrs-levels)
- [Contracts](#contracts)
- [Commands](#commands)
- [Queries](#queries)
- [Dispatcher (Mediator)](#dispatcher-mediator)
- [Cross-cutting behaviors with decorators](#cross-cutting-behaviors-with-decorators)
- [Endpoints](#endpoints)
- [DI registration](#di-registration)
- [File organization](#file-organization)

## When to use it

| Use it when | Avoid it when |
|---|---|
| Writes have business rules and reads are different projections | The app is a CRUD where reads and writes use the same model |
| Reads far outnumber writes and need to be optimized separately | There are few use cases and a simple service is clearer |
| You want to apply validation, logging or transactions uniformly per use case | The team would add ceremony without a concrete benefit |

CQRS does **not** imply two databases, *event sourcing* or messaging. Start with level 1.

## CQRS levels

| Level | What it separates | Cost |
|---|---|---|
| 1. Separate handlers, same database | Commands use the domain model; queries project DTOs with `AsNoTracking` | Low, **recommended by default** |
| 2. Dedicated read models | Denormalized views or tables for heavy queries | Medium |
| 3. Separate stores | Read database updated by events (eventual consistency) | High; only with a proven need |

## Contracts

```csharp
public interface ICommand<TResponse>;

public interface IQuery<TResponse>;

public interface ICommandHandler<in TCommand, TResponse> where TCommand : ICommand<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}

public interface IQueryHandler<in TQuery, TResponse> where TQuery : IQuery<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TQuery query, CancellationToken cancellationToken = default);
}
```

Commands and queries are immutable `record`s with data only. Handlers return
[Result](application-patterns.md#result) for expected business errors.

## Commands

```csharp
public sealed record CreateOrderLine(string Description, decimal Quantity, decimal UnitPrice);

public sealed record CreateOrderCommand(
    Guid CustomerId,
    string Currency,
    string ShippingMethod,
    IReadOnlyList<CreateOrderLine> Lines) : ICommand<Guid>;

public sealed class CreateOrderHandler(
    SalesDbContext dbContext,
    IOrderRepository orders,
    ShippingCostCalculator shipping,
    IUnitOfWork unitOfWork) : ICommandHandler<CreateOrderCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(CreateOrderCommand command, CancellationToken cancellationToken = default)
    {
        bool customerExists = await dbContext.Customers.AnyAsync(c => c.Id == command.CustomerId, cancellationToken);
        if (!customerExists)
        {
            return Error.NotFound("Customer.NotFound", "The customer does not exist.");
        }

        OrderBuilder builder = new OrderBuilder().ForCustomer(command.CustomerId).InCurrency(command.Currency);
        foreach (CreateOrderLine line in command.Lines)
        {
            builder.AddLine(line.Description, line.Quantity, line.UnitPrice);
        }

        Result<Order> built = builder.Build();
        if (built.IsFailure)
        {
            return built.Error;
        }

        Order order = built.Value;

        Result<decimal> shippingCost = shipping.Calculate(order, command.ShippingMethod);
        if (shippingCost.IsFailure)
        {
            return shippingCost.Error;
        }

        order.ApplyShippingCost(shippingCost.Value);

        orders.Add(order);
        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsFailure ? saved.Error : order.Id;
    }
}

public sealed record PlaceOrderCommand(Guid OrderId) : ICommand<string>;

public sealed class PlaceOrderHandler(IOrderRepository orders, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<PlaceOrderCommand, string>
{
    public async Task<Result<string>> HandleAsync(PlaceOrderCommand command, CancellationToken cancellationToken = default)
    {
        Order? order = await orders.FindAsync(command.OrderId, cancellationToken);
        if (order is null)
        {
            return OrderErrors.NotFound;
        }

        DateTimeOffset now = clock.GetUtcNow();

        // In production: a number from a database sequence.
        string number = $"SO-{now:yyyyMMddHHmmssfff}";
        Result placed = order.Place(number, now);
        if (placed.IsFailure)
        {
            return placed.Error;
        }

        // Dispatches OrderPlaced before committing, in the same transaction; a concurrent change is a 409.
        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsFailure ? saved.Error : number;
    }
}
```

Responsibilities of the command handler: load the aggregate, invoke its methods (the rules
live in the entity), persist with Unit of Work and return a minimal result (id, number).

## Queries

```csharp
public sealed record OrderLineDto(string Description, decimal Quantity, decimal UnitPrice)
{
    public decimal Amount => Quantity * UnitPrice;
}

public sealed record OrderDetails(
    Guid Id, string? Number, OrderStatus Status, string Currency, decimal ShippingCost, IReadOnlyList<OrderLineDto> Lines)
{
    public decimal Subtotal => Lines.Sum(l => l.Amount);
    public decimal Total => Subtotal + ShippingCost;
}

public sealed record GetOrderQuery(Guid OrderId) : IQuery<OrderDetails>;

public sealed class GetOrderHandler(SalesDbContext dbContext) : IQueryHandler<GetOrderQuery, OrderDetails>
{
    public async Task<Result<OrderDetails>> HandleAsync(GetOrderQuery query, CancellationToken cancellationToken = default)
    {
        OrderDetails? details = await dbContext.Orders.AsNoTracking()
            .Where(o => o.Id == query.OrderId)
            .Select(o => new OrderDetails(
                o.Id, o.Number, o.Status, o.Currency, o.ShippingCost,
                o.Lines.Select(l => new OrderLineDto(l.Description, l.Quantity, l.UnitPrice)).ToList()))
            .FirstOrDefaultAsync(cancellationToken);

        return details is null ? OrderErrors.NotFound : details;
    }
}
```

Queries do **not** use repositories or domain entities: they project directly to the DTO
the client needs, without change tracking.

## Dispatcher (Mediator)

Option A (the simplest, preferred with few use cases): inject the concrete handler into
the endpoint, `ICommandHandler<CreateOrderCommand, Guid> handler`.

Option B: a custom dispatcher, with no dependencies. **Do not use MediatR**: since v13 it is
licensed under RPL-1.5 or a commercial license (see [licensing.md](licensing.md)). If you prefer a library,
`Mediator` by martinothamar (MIT, with a source generator) is the allowed alternative.

```csharp
public interface IDispatcher
{
    Task<Result<TResponse>> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default);
    Task<Result<TResponse>> QueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default);
}

public sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    private static readonly ConcurrentDictionary<Type, object> s_wrappers = new();

    public Task<Result<TResponse>> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default)
    {
        var wrapper = (RequestWrapper<TResponse>)s_wrappers.GetOrAdd(command.GetType(),
            type => Activator.CreateInstance(typeof(CommandWrapper<,>).MakeGenericType(type, typeof(TResponse)))!);
        return wrapper.HandleAsync(command, services, cancellationToken);
    }

    public Task<Result<TResponse>> QueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default)
    {
        var wrapper = (RequestWrapper<TResponse>)s_wrappers.GetOrAdd(query.GetType(),
            type => Activator.CreateInstance(typeof(QueryWrapper<,>).MakeGenericType(type, typeof(TResponse)))!);
        return wrapper.HandleAsync(query, services, cancellationToken);
    }

    private abstract class RequestWrapper<TResponse>
    {
        public abstract Task<Result<TResponse>> HandleAsync(object request, IServiceProvider services, CancellationToken cancellationToken);
    }

    private sealed class CommandWrapper<TCommand, TResponse> : RequestWrapper<TResponse> where TCommand : ICommand<TResponse>
    {
        public override Task<Result<TResponse>> HandleAsync(object request, IServiceProvider services, CancellationToken cancellationToken) =>
            services.GetRequiredService<ICommandHandler<TCommand, TResponse>>().HandleAsync((TCommand)request, cancellationToken);
    }

    private sealed class QueryWrapper<TQuery, TResponse> : RequestWrapper<TResponse> where TQuery : IQuery<TResponse>
    {
        public override Task<Result<TResponse>> HandleAsync(object request, IServiceProvider services, CancellationToken cancellationToken) =>
            services.GetRequiredService<IQueryHandler<TQuery, TResponse>>().HandleAsync((TQuery)request, cancellationToken);
    }
}
```

Reflection happens once per request type; after that the cached *wrapper* is reused.

## Cross-cutting behaviors with decorators

Validation, logging and metrics are applied to **all** handlers without touching them
([Decorator](structural.md#decorator)):

```csharp
public interface IValidator<in T>
{
    Result Validate(T instance);
}

public sealed class CreateOrderValidator : IValidator<CreateOrderCommand>
{
    // Combine (csharp-result-pattern) runs every rule and accumulates all the errors.
    public Result Validate(CreateOrderCommand command) => ResultExtensions.Combine(
        Result.SuccessIf(
            command.Currency.Length == 3,
            Error.Validation("Order.Currency", "The currency must be a 3-letter ISO code.", "currency")),
        Result.SuccessIf(
            command.Lines.Count > 0,
            Error.Validation("Order.LinesRequired", "The order must have at least one line.", "lines")),
        Result.SuccessIf(
            command.Lines.All(l => l.Quantity > 0 && l.UnitPrice >= 0),
            Error.Validation("Order.Lines", "Quantities must be positive and prices must not be negative.", "lines")));
}

public sealed class ValidationCommandDecorator<TCommand, TResponse>(
    ICommandHandler<TCommand, TResponse> inner,
    IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    public Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken = default)
    {
        List<Error>? errors = null;
        foreach (IValidator<TCommand> validator in validators)
        {
            Result result = validator.Validate(command);
            if (result.IsFailure)
            {
                (errors ??= []).AddRange(result.Errors);
            }
        }

        return errors is null
            ? inner.HandleAsync(command, cancellationToken)
            : Task.FromResult(Result<TResponse>.Failure(errors));
    }
}

public sealed class LoggingCommandDecorator<TCommand, TResponse>(
    ICommandHandler<TCommand, TResponse> inner,
    ILogger<LoggingCommandDecorator<TCommand, TResponse>> logger) : ICommandHandler<TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken = default)
    {
        long start = Stopwatch.GetTimestamp();
        Result<TResponse> result = await inner.HandleAsync(command, cancellationToken);
        double elapsedMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        CommandLog.Completed(logger, typeof(TCommand).Name, elapsedMilliseconds, result.IsSuccess);
        return result;
    }
}

// [LoggerMessage] methods cannot live in generic types, so they are grouped in a static class. For dashboards and alerts,
// record durations as a histogram in seconds (dotnet-opentelemetry, metrics); keep this log at Debug in high-traffic services.
internal static partial class CommandLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "{Command} finished in {ElapsedMilliseconds} ms (success: {Success})")]
    public static partial void Completed(ILogger logger, string command, double elapsedMilliseconds, bool success);
}
```

For extensive validation, **FluentValidation** (Apache 2.0) is the most widely used option; the
decorator swaps `IValidator<T>` for that library's.

## Endpoints

```csharp
public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/orders").WithTags("Orders");

        group.MapPost("/", async (CreateOrderCommand command, IDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            Result<Guid> result = await dispatcher.SendAsync(command, cancellationToken);
            return result.ToCreatedHttpResult(id => $"/api/orders/{id}");
        });

        group.MapPost("/{id}/place", async (Guid id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            Result<string> result = await dispatcher.SendAsync(new PlaceOrderCommand(id), cancellationToken);
            return result.ToHttpResult();
        });

        group.MapGet("/{id}", async (Guid id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            Result<OrderDetails> result = await dispatcher.QueryAsync(new GetOrderQuery(id), cancellationToken);
            return result.ToHttpResult();
        });

        return app;
    }
}
```

Endpoints only translate HTTP ↔ command/query; no business rule lives here.
`ToHttpResult()` and `ToCreatedHttpResult()` come from the `csharp-result-pattern` skill
([application-patterns.md](application-patterns.md#result)).

## DI registration

```csharp
public static class CqrsServiceCollectionExtensions
{
    public static IServiceCollection AddSalesUseCases(this IServiceCollection services)
    {
        services.AddScoped<IDispatcher, Dispatcher>();

        // Registers every handler in the assembly (Scrutor, MIT).
        services.Scan(scan => scan
            .FromAssemblyOf<CreateOrderHandler>()
            .AddClasses(classes => classes.AssignableToAny(typeof(ICommandHandler<,>), typeof(IQueryHandler<,>))
                .Where(type => !type.IsGenericTypeDefinition))
            .AsImplementedInterfaces()
            .WithScopedLifetime());

        services.AddScoped<IValidator<CreateOrderCommand>, CreateOrderValidator>();

        // Decorators: the last one registered wraps the previous ones (logging → validation → handler).
        // With authorization (AuthorizationCommandDecorator of dotnet-owasp-security), decorate with it between these
        // two lines, so it runs before validation: logging → authorization → validation → handler.
        services.Decorate(typeof(ICommandHandler<,>), typeof(ValidationCommandDecorator<,>));
        services.Decorate(typeof(ICommandHandler<,>), typeof(LoggingCommandDecorator<,>));
        return services;
    }
}
```

In a modular monolith, `dotnet-clean-architecture` runs these steps as pipeline behaviors of the dispatcher instead
(one class serves commands and queries; the same relative order, with timing and idempotency added: logging,
performance, authorization, validation, idempotency, transaction, handler).

Without Scrutor: register each handler by hand
(`services.AddScoped<ICommandHandler<CreateOrderCommand, Guid>, CreateOrderHandler>()`) and
apply the decorators with a factory as in [structural.md](structural.md#decorator).

## File organization

Group by feature (everything for a use case together), not by technical type:

```
Sales/
├── CreateOrder/
│   ├── CreateOrderCommand.cs
│   ├── CreateOrderHandler.cs
│   └── CreateOrderValidator.cs
├── PlaceOrder/
│   ├── PlaceOrderCommand.cs
│   └── PlaceOrderHandler.cs
├── GetOrder/
│   ├── GetOrderQuery.cs
│   ├── GetOrderHandler.cs
│   └── OrderDetails.cs
└── OrderEndpoints.cs
```
