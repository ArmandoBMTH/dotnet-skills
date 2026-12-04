# Behavioral patterns

They solve **how objects collaborate and share responsibilities**: interchangeable
algorithms, reactions to events, stateful workflows. Domain types:
[sample-domain.md](sample-domain.md).

## Contents
- [Strategy](#strategy)
- [Observer](#observer)
- [Command](#command)
- [Chain of Responsibility](#chain-of-responsibility)
- [Mediator](#mediator)
- [State](#state)
- [Template Method](#template-method)
- [Null Object](#null-object)
- [Other behavioral patterns in .NET](#other-behavioral-patterns-in-net)

## Strategy

**Problem**: the same calculation has variants (shipping method, destination, customer type) and a
`switch` that grows with each one.

**Use it when** there are two or more interchangeable algorithms or more are expected.
**Avoid it when** there is only one variant: a method is enough.

```csharp
public interface IShippingCostStrategy
{
    string Method { get; }
    decimal CalculateShippingCost(Order order);
}

public sealed class StandardShippingStrategy : IShippingCostStrategy
{
    public string Method => "standard";
    public decimal CalculateShippingCost(Order order) => Round(order.Subtotal * 0.05m);
    internal static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}

public sealed class ExpressShippingStrategy : IShippingCostStrategy
{
    public string Method => "express";
    public decimal CalculateShippingCost(Order order) => StandardShippingStrategy.Round(order.Subtotal * 0.10m);
}

public sealed class PickupShippingStrategy : IShippingCostStrategy
{
    public string Method => "pickup";
    public decimal CalculateShippingCost(Order order) => 0m;
}

// Context: selects the strategy without knowing the concrete classes.
public sealed class ShippingCostCalculator
{
    private readonly FrozenDictionary<string, IShippingCostStrategy> _strategies;

    public ShippingCostCalculator(IEnumerable<IShippingCostStrategy> strategies) =>
        _strategies = strategies.ToFrozenDictionary(s => s.Method, StringComparer.OrdinalIgnoreCase);

    public Result<decimal> Calculate(Order order, string method) =>
        _strategies.TryGetValue(method, out IShippingCostStrategy? strategy)
            ? strategy.CalculateShippingCost(order)
            : Error.Validation("Shipping.UnknownMethod", $"Unsupported shipping method: {method}");
}

public static class ShippingServiceCollectionExtensions
{
    public static IServiceCollection AddShippingCosts(this IServiceCollection services)
    {
        services.AddSingleton<IShippingCostStrategy, StandardShippingStrategy>();
        services.AddSingleton<IShippingCostStrategy, ExpressShippingStrategy>();
        services.AddSingleton<IShippingCostStrategy, PickupShippingStrategy>();

        // Singleton: the dictionary is built once.
        services.AddSingleton<ShippingCostCalculator>();
        return services;
    }
}
```

Alternative: keyed services (`AddKeyedSingleton<IShippingCostStrategy, ...>("express")`), as in
[creational.md](creational.md#variant-2-factory-over-di-with-keyed-services-net-8).
Simple strategies without dependencies can also be `Func<Order, decimal>` delegates.

## Observer

**Problem**: when something happens (order placed), other parts must react (email,
accounting, audit). If the sender calls them directly, it becomes coupled to all of them.

**Use it when** the reactions are independent of the sender and may grow.
**Avoid it when** the reaction is part of the same rule and must fail together with it.

Implementation with **domain events** (the entity records the event; the unit of work dispatches them before saving,
in the same transaction):

```csharp
public interface IDomainEventSubscriber<in TEvent> where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken = default);
}

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken cancellationToken = default);
}

public sealed class DomainEventDispatcher(IServiceProvider services) : IDomainEventDispatcher
{
    private static readonly ConcurrentDictionary<Type, Func<IServiceProvider, IDomainEvent, CancellationToken, Task>> s_invokers = new();

    public async Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
    {
        foreach (IDomainEvent domainEvent in domainEvents)
        {
            Func<IServiceProvider, IDomainEvent, CancellationToken, Task> invoke = s_invokers.GetOrAdd(domainEvent.GetType(), CreateInvoker);
            await invoke(services, domainEvent, cancellationToken);
        }
    }

    // Reflection only once per event type; after that, a direct call to the cached delegate.
    private static Func<IServiceProvider, IDomainEvent, CancellationToken, Task> CreateInvoker(Type eventType) =>
        typeof(DomainEventDispatcher)
            .GetMethod(nameof(InvokeHandlersAsync), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(eventType)
            .CreateDelegate<Func<IServiceProvider, IDomainEvent, CancellationToken, Task>>();

    private static async Task InvokeHandlersAsync<TEvent>(IServiceProvider services, IDomainEvent domainEvent, CancellationToken cancellationToken)
        where TEvent : IDomainEvent
    {
        // Sequential on purpose: the handlers share the scoped DbContext, which is not thread-safe.
        foreach (IDomainEventSubscriber<TEvent> handler in services.GetServices<IDomainEventSubscriber<TEvent>>())
        {
            await handler.HandleAsync((TEvent)domainEvent, cancellationToken);
        }
    }
}

public sealed partial class LogOrderPlacedSubscriber(ILogger<LogOrderPlacedSubscriber> logger) : IDomainEventSubscriber<OrderPlaced>
{
    public Task HandleAsync(OrderPlaced domainEvent, CancellationToken cancellationToken = default)
    {
        LogPlaced(logger, domainEvent.Number, domainEvent.Total);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {Number} placed for {Total}")]
    private static partial void LogPlaced(ILogger logger, string number, decimal total);
}
```

- Dispatching happens **before** the commit, in the same transaction
  ([data-access.md](data-access.md#unit-of-work)): the reactions' database changes commit together with the change.
  Reactions that leave the database (email, other services) and must be reliable even if the process crashes use
  [Outbox](application-patterns.md#outbox), which delivers after the commit.
- Other forms of Observer in .NET: `event`/`EventHandler<T>` (in memory, same object),
  `IObservable<T>`/`IObserver<T>` (data streams), `Channel<T>` (producer/consumer), and server-sent events to push
  notifications to browsers and other services (the `dotnet-server-sent-events` skill).

## Command

**Problem**: representing an operation as an object in order to queue it, log it, retry it
or undo it.

**Use it when** you need history, undo, queues or auditing of operations. In
backend applications, the most common form is the **CQRS command** (a `record` with the
data + a handler), see [cqrs.md](cqrs.md).

Classic form with undo (useful in editors or batch adjustments):

```csharp
public interface IUndoableCommand
{
    Result Execute();
    void Undo();
}

public sealed class ApplyShippingCostCommand(Order order, decimal newShippingCost) : IUndoableCommand
{
    private decimal _previousShippingCost;

    public Result Execute()
    {
        if (order.Status != OrderStatus.Draft)
        {
            return OrderErrors.NotDraft;
        }

        _previousShippingCost = order.ShippingCost;
        order.ApplyShippingCost(newShippingCost);
        return Result.Success();
    }

    public void Undo() => order.ApplyShippingCost(_previousShippingCost);
}

public sealed class CommandHistory
{
    private readonly Stack<IUndoableCommand> _executed = new();

    public Result Run(IUndoableCommand command)
    {
        Result result = command.Execute();
        if (result.IsSuccess)
        {
            _executed.Push(command);
        }

        return result;
    }

    public bool UndoLast()
    {
        if (!_executed.TryPop(out IUndoableCommand? command))
        {
            return false;
        }

        command.Undo();
        return true;
    }
}
```

## Chain of Responsibility

**Problem**: a request must pass through a series of handlers; each one decides whether to
handle it or pass it to the next.

**Use it when** the evaluation order matters and any link can short-circuit the flow
(approvals by amount, authorizations, validations). **Avoid it when** all the steps
always run in a fixed order: that is a simple pipeline.

```csharp
public abstract class ApprovalHandler
{
    private ApprovalHandler? _next;

    public ApprovalHandler SetNext(ApprovalHandler next)
    {
        _next = next;
        return next;
    }

    public Result<string> Approve(Order order)
    {
        if (CanApprove(order))
        {
            return Result.Success(ApproverRole);
        }

        if (_next is null)
        {
            return Error.Failure("Approval.NoApprover", "No level can approve this amount.");
        }

        return _next.Approve(order);
    }

    protected abstract string ApproverRole { get; }
    protected abstract bool CanApprove(Order order);
}

public sealed class SupervisorApproval : ApprovalHandler
{
    protected override string ApproverRole => "Supervisor";
    protected override bool CanApprove(Order order) => order.Total <= 50_000m;
}

public sealed class ManagerApproval : ApprovalHandler
{
    protected override string ApproverRole => "Manager";
    protected override bool CanApprove(Order order) => order.Total <= 500_000m;
}

public sealed class DirectorApproval : ApprovalHandler
{
    protected override string ApproverRole => "Director";
    protected override bool CanApprove(Order order) => true;
}

public static class ApprovalChain
{
    public static ApprovalHandler Create()
    {
        var first = new SupervisorApproval();
        first.SetNext(new ManagerApproval()).SetNext(new DirectorApproval());
        return first;
    }
}
```

Chains .NET already provides: ASP.NET Core **middleware** (`app.Use(...)`) and
`HttpClient` `DelegatingHandler`s. Use them for HTTP concerns instead of building your own.

## Mediator

**Problem**: many components call each other and each one knows all the others.

**Use it when** you want senders (endpoints, jobs) to send requests without knowing the
handler, and to apply cross-cutting behaviors in a single place.
**Avoid it when** injecting the handler directly is just as clear (it often is).

The implementation recommended in this skill is the dispatcher in [cqrs.md](cqrs.md#dispatcher-mediator),
with no commercial dependencies.

## State

**Problem**: an object's behavior changes with its state and the transition
rules are scattered in `if (Status == ...)` throughout the code.

**Use it when** there are several states with different behavior and transitions with rules.
**Avoid it when** the rules fit in a transition table.

Lightweight version (enough for most entities):

```csharp
public static class OrderTransitions
{
    public static bool IsAllowed(OrderStatus from, OrderStatus to) => (from, to) switch
    {
        (OrderStatus.Draft, OrderStatus.Placed) => true,
        (OrderStatus.Draft, OrderStatus.Canceled) => true,
        (OrderStatus.Placed, OrderStatus.Paid) => true,
        (OrderStatus.Placed, OrderStatus.Canceled) => true,
        _ => false,
    };
}
```

Version with state objects (when each state has its own behavior):

```csharp
public abstract class OrderLifecycleState
{
    public abstract OrderStatus Status { get; }
    public virtual bool CanEditLines => false;

    public virtual Result<OrderLifecycleState> Place() => OrderErrors.NotDraft;
    public virtual Result<OrderLifecycleState> Pay() => OrderErrors.NotPlaced;
    public virtual Result<OrderLifecycleState> Cancel() => OrderErrors.AlreadyCanceled;

    public static OrderLifecycleState From(OrderStatus status) => status switch
    {
        OrderStatus.Draft => DraftState.Instance,
        OrderStatus.Placed => PlacedState.Instance,
        OrderStatus.Paid => PaidState.Instance,
        OrderStatus.Canceled => CanceledState.Instance,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}

public sealed class DraftState : OrderLifecycleState
{
    public static readonly DraftState Instance = new();
    public override OrderStatus Status => OrderStatus.Draft;
    public override bool CanEditLines => true;
    public override Result<OrderLifecycleState> Place() => PlacedState.Instance;
    public override Result<OrderLifecycleState> Cancel() => CanceledState.Instance;
}

public sealed class PlacedState : OrderLifecycleState
{
    public static readonly PlacedState Instance = new();
    public override OrderStatus Status => OrderStatus.Placed;
    public override Result<OrderLifecycleState> Pay() => PaidState.Instance;
    public override Result<OrderLifecycleState> Cancel() => CanceledState.Instance;
}

public sealed class PaidState : OrderLifecycleState
{
    public static readonly PaidState Instance = new();
    public override OrderStatus Status => OrderStatus.Paid;
    public override Result<OrderLifecycleState> Cancel() => OrderErrors.PaidCannotBeCanceled;
}

public sealed class CanceledState : OrderLifecycleState
{
    public static readonly CanceledState Instance = new();
    public override OrderStatus Status => OrderStatus.Canceled;
}
```

The states are singletons with no data; the entity persists only `OrderStatus` and obtains the
object with `OrderLifecycleState.From(Status)`.

## Template Method

**Problem**: several processes share the sequence of steps and differ only in some of them.

**Use it when** the skeleton of the algorithm is fixed and the variants are few and stable.
**Avoid it when** the variants differ in almost everything or combine with each other: use Strategy
(composition) instead of inheritance.

```csharp
public abstract class OrderTextExporter
{
    // Template method: the order of the steps cannot be changed.
    public string Export(Order order)
    {
        var builder = new StringBuilder();
        WriteHeader(builder, order);
        foreach (OrderLine line in order.Lines)
        {
            WriteLineItem(builder, line);
        }

        WriteTotals(builder, order);
        return builder.ToString();
    }

    protected abstract void WriteHeader(StringBuilder builder, Order order);
    protected abstract void WriteLineItem(StringBuilder builder, OrderLine line);

    protected virtual void WriteTotals(StringBuilder builder, Order order) =>
        builder.AppendLine(CultureInfo.InvariantCulture, $"Total: {order.Total:F2}");
}

public sealed class CsvOrderExporter : OrderTextExporter
{
    protected override void WriteHeader(StringBuilder builder, Order order) =>
        builder.AppendLine("Description,Quantity,UnitPrice,Amount");

    protected override void WriteLineItem(StringBuilder builder, OrderLine line) =>
        builder.AppendLine(CultureInfo.InvariantCulture, $"{line.Description},{line.Quantity},{line.UnitPrice:F2},{line.Amount:F2}");
}

public sealed class MarkdownOrderExporter : OrderTextExporter
{
    protected override void WriteHeader(StringBuilder builder, Order order) =>
        builder.AppendLine(CultureInfo.InvariantCulture, $"# Order {order.Number}")
               .AppendLine("| Description | Amount |")
               .AppendLine("|---|---|");

    protected override void WriteLineItem(StringBuilder builder, OrderLine line) =>
        builder.AppendLine(CultureInfo.InvariantCulture, $"| {line.Description} | {line.Amount:F2} |");
}
```

## Null Object

**Problem**: a dependency is optional (feature disabled through configuration) and the
code fills up with `if (sender is not null)`.

**Use it when** "doing nothing" is a valid behavior. **Avoid it when** absence
is an error that must be detected.

```csharp
public sealed class NullEmailSender : IEmailSender
{
    public static readonly NullEmailSender Instance = new();

    private NullEmailSender() { }

    public Task<Result> SendAsync(string recipient, string subject, string htmlBody, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Success());
}

public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";
    public bool EmailEnabled { get; set; }
}

public static class NotificationServiceCollectionExtensions
{
    public static IServiceCollection AddNotifications(this IServiceCollection services, IConfiguration configuration)
    {
        NotificationOptions options = configuration.GetSection(NotificationOptions.SectionName).Get<NotificationOptions>() ?? new();
        if (options.EmailEnabled)
        {
            services.AddSingleton<ThirdPartyMailClient>();
            services.AddScoped<IEmailSender, ThirdPartyEmailSenderAdapter>();
        }
        else
        {
            services.AddSingleton<IEmailSender>(NullEmailSender.Instance);
        }

        return services;
    }
}
```

.NET already uses this pattern: `NullLogger<T>.Instance`, `Stream.Null`, `TextWriter.Null`.

## Other behavioral patterns in .NET

| Pattern | Idiomatic C# equivalent |
|---|---|
| Iterator | `IEnumerable<T>` with `yield return`; `IAsyncEnumerable<T>` with `await foreach` for streaming |
| Visitor | *Pattern matching* with `switch` over types (`shape switch { Circle c => ..., ... }`) in closed hierarchies |
| Memento | Immutable `record`s as snapshots of the state |
| Interpreter | Expression trees (`Expression<T>`) or a dedicated parser; rarely needed |
