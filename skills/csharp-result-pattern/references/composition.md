# Composition: Match, Map, Bind and friends

## Contents
- [The mental model: two rails](#the-mental-model-two-rails)
- [Available operators](#available-operators)
- [Map versus Bind](#map-versus-bind)
- [Imperative versus chained style](#imperative-versus-chained-style)
- [Asynchronous: `Task<Result<T>>`](#asynchronous-taskresultt)
- [Accumulating validation errors: Combine](#accumulating-validation-errors-combine)
- [LINQ query syntax](#linq-query-syntax)
- [Composition performance](#composition-performance)
- [Common composition mistakes](#common-composition-mistakes)

## The mental model: two rails

Each operation receives a `Result`. On success it runs its function; on failure it **does
nothing** and passes the failure as is to the next step ("railway-oriented programming", Scott
Wlaschin). The first error "switches rails" and the rest of the chain is skipped.

```
success ──Bind──▶ success ──Ensure──▶ success ──Map──▶ success
              ╲                   ╲
failure ───────▶ failure ──────────▶ failure ─────────▶ failure   (the steps do not run)
```

## Available operators

Implemented with C# 14 extension members (`extension<T>(Result<T> result) { ... }`) in
`assets/code/ResultExtensions.cs`:

| Operator | Signature (simplified) | Use it to |
|---|---|---|
| `Match` | `Result<T> → (T → R, errors → R) → R` | Leave the Result: HTTP response, message, final value |
| `Map` | `Result<T> → (T → U) → Result<U>` | Transform the value with something that **cannot fail** (projection to a DTO) |
| `Bind` | `Result<T> → (T → Result<U>) → Result<U>` | Chain another operation that **can fail** |
| `Ensure` | `Result<T> → (T → bool, Error) → Result<T>` | Add a rule on the value |
| `Tap` | `Result<T> → (T → void) → Result<T>` | Side effects on success: logging, metrics (without changing the result) |
| `TapError` | `Result<T> → (errors → void) → Result<T>` | Side effects on failure (without changing the result) |
| `MapError` | `Result<T> → (Error → Error) → Result<T>` | Translate errors between layers or contexts |
| `ValueOr` | `Result<T> → T → T` | A default value when the failure does not matter |
| `BindAsync` / `MapAsync` | with `Func<T, Task<...>>` | Asynchronous steps |
| `Combine` | `params ReadOnlySpan<Result> → Result` | Accumulate errors of **independent** rules |
| `ToResult` | `T? → Error → Result<T>` | Turn a null (for example, from `FirstOrDefaultAsync`) into `NotFound` |
| `Select` / `SelectMany` | | `from ... in ... select` syntax |

`Result` (without a value) has `Match`, `Bind`, `Map(Func<TOut>)` and `BindAsync`;
`Task<Result<T>>` has `Map`, `Bind`, `BindAsync`, `Ensure`, `Tap` and `Match`.

## Map versus Bind

```csharp
Result<Order> order = ...;

// ToDto cannot fail: Map.
Result<OrderDto> dto = order.Map(o => o.ToDto());

// Place can fail: Bind.
Result<Order> placed = order.Bind(o => o.Place().Map(() => o));
Result<Order> big = order.Ensure(o => o.Total >= 100m, OrderErrors.BelowMinimum);
```

Rule: if the function returns `Result`, it is `Bind`; if it returns a plain value, it is `Map`.
Using `Map` with a function that returns `Result` produces `Result<Result<T>>`, an unmistakable
sign of a mistake.

## Imperative versus chained style

Both are correct and produce the same behavior. Choose by readability.

```csharp
// Imperative with early returns: recommended with I/O, several steps, logging or
// variables used in later steps. It is idiomatic C# and easy to debug.
public async Task<Result<OrderDto>> HandleAsync(CreateOrderCommand command, CancellationToken cancellationToken)
{
    Result<Order> created = Order.Create(command.Number, command.CustomerId, [.. command.Lines]);
    if (!created.TryGetValue(out Order? order))
    {
        return Result<OrderDto>.Failure(created.Errors);
    }

    dbContext.Orders.Add(order);
    Result saved = await dbContext.SaveChangesResultAsync(duplicate: OrderErrors.DuplicateNumber, cancellationToken: cancellationToken);
    if (saved.IsFailure)
    {
        LogRejected(logger, saved.Error.Code, order.Number);
        return Result<OrderDto>.Failure(saved.Errors);
    }

    return order.ToDto();
}

// Chained: recommended for short, linear pipelines without intermediate state.
public Task<Result<OrderDto>> HandleAsync(Guid id, CancellationToken cancellationToken) =>
    FindAsync(id, cancellationToken)
        .Bind(order => order.Place().Map(() => order))
        .BindAsync(async order => (await dbContext.SaveChangesResultAsync(cancellationToken: cancellationToken)).Map(order.ToDto));
```

Signs that a chain should move to the imperative style: more than 4–5 steps, multi-line
lambdas, needing a value from an earlier step in a later one, or a `try/catch` inside.

## Asynchronous: `Task<Result<T>>`

- The extensions on `Task<Result<T>>` allow chaining without an intermediate `await`:
  `await FindAsync(id).Ensure(...).Map(...)`.
- All of them use `ConfigureAwait(false)` (library code, no synchronization context).
- **Cancellation is not a Result.** Pass the `CancellationToken` to every step and let
  `OperationCanceledException` propagate; never turn it into an `Error`.
- Do not use `.Result` or `.Wait()` on the `Task` to "get" the result (blocking; VSTHRD002).
- If a step returns `ValueTask<Result<T>>`, `await` it explicitly; do not add `ValueTask`
  overloads unless you measure a benefit (a `ValueTask` can only be consumed once).

## Accumulating validation errors: Combine

`Bind` stops at the first failure: correct for dependent steps. For **independent** rules
(validating the fields of a form) use `Combine`, which runs all of them and collects every error:

```csharp
public sealed class CreateOrderValidator : IValidator<CreateOrderCommand>
{
    public Result Validate(CreateOrderCommand command) => ResultExtensions.Combine(
        Result.SuccessIf(command.CustomerId != Guid.Empty, OrderErrors.CustomerRequired),
        Result.SuccessIf(!string.IsNullOrWhiteSpace(command.Number), OrderErrors.NumberRequired),
        Result.SuccessIf(command.Number is null || command.Number.Length <= 20, OrderErrors.NumberTooLong),
        Result.SuccessIf(command.Lines is not null && command.Lines.All(l => l.Quantity > 0), OrderErrors.QuantityInvalid));
}
```

The HTTP layer turns a failure that has only `Validation` errors into a `ValidationProblem`
(400) with the messages grouped by property. `Combine` receives `params ReadOnlySpan<Result>`
(C# 13+): the argument list does not allocate an array.

To validate HTTP input you can also use the built-in .NET 10 Minimal API validation
(`builder.Services.AddValidation()` with DataAnnotations), which responds 400 before reaching
the handler. Use it for format and required fields; leave the rules that need data (uniqueness,
customer limits) to the handler with Result.

## LINQ query syntax

`Select` and `SelectMany` enable `from ... in ...` to combine several dependent results without
nested lambdas:

```csharp
Result<Shipment> shipment =
    from order in FindOrder(id)
    from address in FindAddress(order.CustomerId)
    from quote in Quote(address)
    select new Shipment(order.Id, address, quote);
```

Useful in synchronous code with 3+ steps that use earlier values. It does not work with
asynchronous steps; use the imperative style there.

## Composition performance

Measured on .NET 10 (see [sources.md](sources.md#practical-verification-sdk-100404)):

- `Result<int>.Success(i).Bind(static ...).Map(static ...)` in a loop: **0 bytes** allocated.
- Failure path with a `static readonly` error: 32 bytes per failure (the one-element array).
- Lambdas that **capture** variables allocate a closure per call. On hot paths use `static`
  lambdas (the compiler prevents captures) or the imperative style.
- `async` chains allocate the state machine of each intermediate `async` when it does not
  complete synchronously; on hot paths, the imperative style with a single `async` is cheaper.

## Common composition mistakes

| Mistake | Symptom | Fix |
|---|---|---|
| `Map` with a function that returns `Result` | `Result<Result<T>>` | Use `Bind` |
| Lambdas with side effects inside `Map` | Hidden effects, hard to test | `Tap` for effects; keep `Map` pure |
| `try/catch` inside a `Bind` lambda | Unreadable chain | Extract it into a method that returns `Result` |
| A chain whose final value is ignored | The failure is lost | Assign, return or use `Match` (see [anti-patterns.md](anti-patterns.md)) |
| `Combine` for dependent steps | Runs steps that should have been skipped | `Bind` |
| `.Value` inside the chain | Exception on the failure path | Use the lambda parameter |
