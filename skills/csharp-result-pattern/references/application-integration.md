# Application integration: handlers, EF Core, HTTP and logging

## Contents
- [Use case handlers (CQRS)](#use-case-handlers-cqrs)
- [Validation as a decorator](#validation-as-a-decorator)
- [Entity Framework Core](#entity-framework-core)
- [Transactions and Unit of Work](#transactions-and-unit-of-work)
- [Outbound HTTP clients](#outbound-http-clients)
- [Logging and metrics](#logging-and-metrics)
- [Background processes and messaging](#background-processes-and-messaging)
- [Resource-based authorization](#resource-based-authorization)
- [Migrating existing exception-based code](#migrating-existing-exception-based-code)

## Use case handlers (CQRS)

The expected failure is part of the handler's signature:

```csharp
public interface ICommand<TValue>;

public interface ICommandHandler<in TCommand, TValue> where TCommand : ICommand<TValue>
{
    Task<Result<TValue>> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}

// Commands that return no data.
public interface ICommand;

public interface ICommandHandler<in TCommand> where TCommand : ICommand
{
    Task<Result> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}
```

- Commands that return no data use `ICommandHandler<TCommand>` and `Task<Result>`. Queries:
  `Task<Result<TDto>>`.
- A "list" query does not return `NotFound` when there are no items: it returns an empty list.
  `NotFound` is for a specific resource requested by identifier.
- Read-only queries that project with `Select` and end in `FirstOrDefaultAsync` convert the null
  with `.ToResult(OrderErrors.NotFound)`.
- Handlers do not throw exceptions for business rules and do not return HTTP status codes.
- These are the same contracts as the `csharp-design-patterns` skill (CQRS reference), which adds
  the dispatcher and DI registration.

```csharp
public sealed class GetOrderHandler(SalesDbContext dbContext)
{
    public async Task<Result<OrderDto>> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        OrderDto? dto = await dbContext.Orders.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new OrderDto(o.Id, o.Number, o.Status.ToString(), o.Lines.Sum(l => l.Quantity * l.UnitPrice)))
            .FirstOrDefaultAsync(cancellationToken);
        return dto.ToResult(OrderErrors.NotFound);
    }
}
```

## Validation as a decorator

The decorator runs every validator, accumulates the errors and calls the handler only if the
input is valid. The handler assumes valid input and focuses on the business logic.

```csharp
public interface IValidator<in T>
{
    Result Validate(T instance);
}

public sealed class ValidationDecorator<TCommand, TValue>(
    ICommandHandler<TCommand, TValue> inner,
    IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand, TValue>
    where TCommand : ICommand<TValue>
{
    public Task<Result<TValue>> HandleAsync(TCommand command, CancellationToken cancellationToken = default)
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
            : Task.FromResult(Result<TValue>.Failure(errors));
    }
}

// Registration without external libraries.
builder.Services.AddScoped<CreateOrderHandler>();
builder.Services.AddScoped<IValidator<CreateOrderCommand>, CreateOrderValidator>();
builder.Services.AddScoped<ICommandHandler<CreateOrderCommand, OrderDto>>(serviceProvider =>
    new ValidationDecorator<CreateOrderCommand, OrderDto>(
        serviceProvider.GetRequiredService<CreateOrderHandler>(),
        serviceProvider.GetServices<IValidator<CreateOrderCommand>>()));
```

- Validators with I/O dependencies (checking existence in the database) → `IAsyncValidator<T>`
  with `Task<Result> ValidateAsync(T, CancellationToken)`; register them as `Scoped`. Keep them
  separate from the I/O-free shape validators and never rely on them for uniqueness: the unique
  index decides (the `dotnet-input-validation` skill, validation layers).
- FluentValidation also defines `IValidator<T>`. When the solution uses it, feed this decorator
  from FluentValidation's interface instead of declaring this one (the `dotnet-input-validation`
  skill shows the adapter); never keep both interfaces with the same name.
- If the project already uses a validation library, adapt its output to `Error.Validation` in
  the decorator (the `dotnet-input-validation` skill provides the adapter for FluentValidation).
  Before adding one, check its license (skill `csharp-design-patterns`, licensing reference):
  only MIT/Apache-2.0/BSD or another license in the permissive allow-list of the
  `csharp-design-patterns` skill.

## Entity Framework Core

### What to translate and what not to

| Exception | Expected? | Translation |
|---|---|---|
| `DbUpdateConcurrencyException` | Yes, with concurrency tokens | `Conflict` |
| `DbUpdateException` from a unique index | Yes, if uniqueness is a business rule | `Conflict` (duplicate) |
| `DbUpdateException` from a foreign key | Sometimes (deleting something that is referenced) | `Conflict` |
| Timeout, refused connection, transient failure | No | Let it bubble up (the EF retry strategy already acted) |
| Anything else | No | Let it bubble up to the global handler |

Checking first (`AnyAsync`) **does not replace** the unique index: between the check and the
`INSERT` another process can insert the same value. The prior check improves the message; the
exception translation guarantees correctness.

### Translation at the boundary

```csharp
public static class PersistenceErrors
{
    public static readonly Error Concurrency = Error.Conflict("Persistence.Concurrency", "The record was modified by another operation.");
    public static readonly Error Duplicate = Error.Conflict("Persistence.Duplicate", "A record with the same data already exists.");
}

public static class DbContextResultExtensions
{
    extension(DbContext dbContext)
    {
        public async Task<Result> SaveChangesResultAsync(
            Error? duplicate = null, Error? concurrency = null, CancellationToken cancellationToken = default)
        {
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Success();
            }
            catch (DbUpdateConcurrencyException)
            {
                return concurrency ?? PersistenceErrors.Concurrency;
            }
            catch (DbUpdateException exception) when (DbErrors.IsUniqueViolation(exception))
            {
                return duplicate ?? PersistenceErrors.Duplicate;
            }
        }
    }
}

public static class DbErrors
{
    public static bool IsUniqueViolation(DbUpdateException exception) => exception.InnerException switch
    {
        // SQL Server: unique index or UNIQUE constraint.
        SqlException sqlException => sqlException.Number is 2601 or 2627,

        // PostgreSQL: 23505.
        PostgresException postgresException => postgresException.SqlState == PostgresErrorCodes.UniqueViolation,
        _ => false,
    };

    public static bool IsForeignKeyViolation(DbUpdateException exception) => exception.InnerException switch
    {
        SqlException sqlException => sqlException.Number == 547,

        // PostgreSQL: 23503.
        PostgresException postgresException => postgresException.SqlState == PostgresErrorCodes.ForeignKeyViolation,
        _ => false,
    };
}
```

- Use `catch ... when (...)`: an exception filter does not unwind the stack if it does not
  match, and unexpected exceptions continue untouched to the global handler.
- Include only the provider you use (`Microsoft.Data.SqlClient` or `Npgsql`). Verified at run
  time with SQLite (extended code 2067) for uniqueness and concurrency; the SQL Server codes
  (2601, 2627, 547) and the PostgreSQL ones (`PostgresErrorCodes`) compile against the EF Core 10
  providers and follow each engine's documentation; test them on the real engine with Testcontainers
  (`dotnet-testing`), not on SQLite.
- To tell **which** unique index failed (order number versus email), inspect the constraint
  name: `SqlException.Message` contains the index name; `PostgresException.ConstraintName` gives
  it directly. Never copy that text into the `Error`.
- An alternative without your own code: the `EntityFrameworkCore.Exceptions.SqlServer` /
  `.PostgreSQL` package (Apache-2.0; use the 10.0.x line, aligned with EF Core 10 — the 11.x line
  is not for .NET 10) throws `UniqueConstraintException`, `ReferenceConstraintException`, etc.
  Translate them the same way at the boundary.
- After a `SaveChanges` failure, the `DbContext` keeps the modified entities. In the same scope,
  do not retry or keep using it without clearing it (`ChangeTracker.Clear()`) or without a new scope.

See the `entity-framework-core` skill for unique indexes, concurrency tokens (`rowversion` in
SQL Server, `xmin` in PostgreSQL) and retry strategies.

## Transactions and Unit of Work

A failed `Result` does **not** roll anything back by itself: the transaction is committed only
if everything went well.

```csharp
public async Task<Result<TransferDto>> HandleAsync(TransferCommand command, CancellationToken cancellationToken)
{
    // Compatible with retries: the delegate runs again after a transient failure, so it starts from a clean state
    // (entities tracked by a failed attempt would be saved twice or carry stale values).
    IExecutionStrategy strategy = dbContext.Database.CreateExecutionStrategy();
    return await strategy.ExecuteAsync(async () =>
    {
        dbContext.ChangeTracker.Clear();
        await using IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        Result debited = await DebitAsync(command, cancellationToken);
        if (debited.IsFailure)
        {
            // Dispose rolls back.
            return Result<TransferDto>.Failure(debited.Errors);
        }

        Result saved = await dbContext.SaveChangesResultAsync(cancellationToken: cancellationToken);
        if (saved.IsFailure)
        {
            return Result<TransferDto>.Failure(saved.Errors);
        }

        await transaction.CommitAsync(cancellationToken);
        return Result<TransferDto>.Success(...);
    });
}
```

- Without an explicit transaction, a single `SaveChangesAsync` is already atomic: if the handler
  returns a failure **before** calling it, nothing is persisted.
- A generic transactional decorator must commit only if `result.IsSuccess`.
- Events/Outbox are written in the same transaction and only on success.

## Outbound HTTP clients

```csharp
public sealed class ShippingClient(HttpClient httpClient)
{
    public static readonly Error QuoteNotFound = Error.NotFound("Shipping.QuoteNotFound", "There is no quote for the destination.");

    // Only for callers that degrade on it (a default price, a deferred retry). When the caller cannot degrade, let the
    // failure propagate instead: the global handler answers 503 with Retry-After (dotnet-resilience), not a 500.
    public static readonly Error Unavailable = Error.Unexpected("Shipping.Unavailable", "The shipping service is unavailable.");

    public async Task<Result<ShippingQuote>> GetQuoteAsync(string postalCode, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await httpClient.GetAsync(
                new Uri($"quotes/{Uri.EscapeDataString(postalCode)}", UriKind.Relative), cancellationToken).ConfigureAwait(false);

            return response.StatusCode switch
            {
                HttpStatusCode.OK => (await response.Content.ReadFromJsonAsync<ShippingQuote>(cancellationToken).ConfigureAwait(false))
                                         .ToResult(Unavailable),
                HttpStatusCode.NotFound => QuoteNotFound,
                _ => Unavailable,
            };
        }
        catch (HttpRequestException)
        {
            return Unavailable;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Timeout; the caller's cancellation does propagate.
            return Unavailable;
        }
    }
}
```

- Translate the remote service's codes into **your own errors**; do not forward its error body
  to the end client (it can contain the third party's internal data).
- Turning unavailability into a `Result` only makes sense if the caller can degrade (a default
  price, a deferred retry). Otherwise, let the exception bubble up: it is answered 503 with
  `Retry-After`, while an `Unexpected` error becomes a 500 that reads as a bug (`dotnet-resilience`).
- Retries and the circuit breaker belong in the `HttpClient` (`AddResilientHttpClient` of
  `dotnet-resilience`, over `Microsoft.Extensions.Http.Resilience` 10.x, MIT: idempotent requests only); the Result
  only sees the final outcome.

## Logging and metrics

- Expected failures → `Information` or `Warning` level with the **code**, never `Error`: they are
  not defects and would flood the alerts.
- Unexpected exceptions → `Error` in the global handler (only once, not in every layer).
- Use `[LoggerMessage]` (source generator, no allocations when the level is disabled):

```csharp
[LoggerMessage(Level = LogLevel.Warning, Message = "Order rejected with {ErrorCode} (number {OrderNumber}).")]
private static partial void LogRejected(ILogger logger, string errorCode, string orderNumber);
```

- A useful metric: a counter per `ErrorType` and `Code` (`System.Diagnostics.Metrics.Counter<long>`)
  with low-cardinality tags. Never use `Description` or user data as a tag.

## Background processes and messaging

- A message consumer that receives an **expected** failed `Result` (order already processed,
  entity that does not exist) must acknowledge the message (ack) and log: retrying it will not
  change anything.
- An exception (infrastructure) must let the retry / dead-letter queue mechanism act.
- Distinguish a concurrency `Conflict` (retryable after reloading) from a business-rule
  `Conflict` (not retryable): use different codes and decide by code.

## Resource-based authorization

```csharp
Order? order = await dbContext.Orders.FirstOrDefaultAsync(o => o.Id == id && o.TenantId == currentTenant, cancellationToken);
if (order is null)
{
    // Does not reveal whether it exists in another tenant.
    return OrderErrors.NotFound;
}

if (order.OwnerId != currentUser)
{
    // Or Forbidden if the policy allows it.
    return OrderErrors.NotFound;
}
```

Authentication and general policies stay in the ASP.NET Core pipeline (`RequireAuthorization`);
Result covers the authorization that depends on the resource's data. See the
`dotnet-owasp-security` skill, and `dotnet-auth0` for permission-based policies with Auth0 tokens.

## Migrating existing exception-based code

1. Identify custom business exceptions (`NotFoundException`, `BusinessRuleException`) and the
   `catch` blocks that turn them into HTTP status codes (middleware or filters).
2. Create the equivalent error catalog (`OrderErrors`) with stable codes.
3. Migrate **one complete use case** at a time, from the inside out: domain → handler → endpoint.
4. Keep the old middleware until no business exception is left; then remove it.
5. Do not mix `throw new NotFoundException` and `return Error.NotFound` in the same method.
6. Add tests that check the error code and the HTTP status of each migrated case.
