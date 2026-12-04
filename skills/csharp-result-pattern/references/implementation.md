# Reference implementation (no dependencies)

## Contents
- [Files and how to install them](#files-and-how-to-install-them)
- [Error: the value that describes the failure](#error-the-value-that-describes-the-failure)
- [Error catalogs per aggregate](#error-catalogs-per-aggregate)
- [Result and `Result<T>`: design decisions](#result-and-resultt-design-decisions)
- [Implicit conversions and their limits (verified)](#implicit-conversions-and-their-limits-verified)
- [Reading the result correctly](#reading-the-result-correctly)
- [Errors in entities and value objects](#errors-in-entities-and-value-objects)
- [Design variants and when to choose them](#design-variants-and-when-to-choose-them)
- [Serialization and layer boundaries](#serialization-and-layer-boundaries)

## Files and how to install them

| File | Content | Dependencies |
|---|---|---|
| `assets/code/ErrorType.cs` | `ErrorType` (the category that decides the HTTP status) | None |
| `assets/code/Error.cs` | `Error` | None |
| `assets/code/Result.cs` | `Result`, `Result<T>` | None |
| `assets/code/ResultExtensions.cs` | `Match`, `Map`, `Bind`, `Ensure`, `Tap`, `MapError`, async, LINQ, `Combine`, `ToResult` | None (C# 14) |
| `assets/code/ResultHttpExtensions.cs` | `ToHttpResult`, `ToCreatedHttpResult`, `ToStatusCode` | ASP.NET Core (`Microsoft.NET.Sdk.Web`) |
| `assets/code/ResultActionResultExtensions.cs` | `ToActionResult` for MVC controllers | ASP.NET Core MVC |
| `assets/code/ResultAssertions.cs` and `ResultAssertionException.cs` | `ShouldBeSuccess`, `ShouldFailWith` for tests | None |

Installation with the script (it changes the namespace and does not overwrite existing files):

```bash
bash ${CLAUDE_SKILL_DIR}/scripts/install-result-pattern.sh src/MyApp.Core MyApp.Core.Results
bash ${CLAUDE_SKILL_DIR}/scripts/install-result-pattern.sh src/MyApp.Api MyApp.Core.Results --http --mvc
```

Recommended location: `Error`, `Result` and `ResultExtensions` in the innermost project (domain
or "core"); the HTTP extensions in the web project. That way the domain does not depend on
ASP.NET Core. All the code compiles with `TreatWarningsAsErrors` and
`AnalysisLevel=latest-recommended` on .NET 10 (the CA1716 and CA1000 suppressions are justified
in the code itself).

## Error: the value that describes the failure

```csharp
public sealed record Error
{
    // Stable and machine-readable: "Order.NotFound".
    public string Code { get; }

    // For people; no sensitive data.
    public string Description { get; }

    // Category: decides the HTTP response.
    public ErrorType Type { get; }

    // Optional structured data.
    public IReadOnlyDictionary<string, object?> Metadata { get; }

    // Input field (validation errors).
    public string? Property => ...;

    public static Error Validation(string code, string description, string? property = null);
    public static Error NotFound(string code, string description);
    // Failure, Conflict, Unauthorized, Forbidden, Unexpected
    public Error WithMetadata(string key, object? value);
}
```

Rules:
- **`Code` is the contract**, not `Description`. Clients, tests and logs use the code; the
  description can be translated or change. That is why equality compares `Code` and `Type`.
- Recommended code format: `Entity.Reason` in PascalCase (`Order.InvalidTransition`). Never reuse
  a code with another meaning.
- `Description` never includes `exception.Message`, SQL, paths, connection strings or personal
  data (OWASP A10:2025, CWE-209). For variable data use `Metadata`.
- `Error` is **not** an exception and does not inherit from `Exception`: it has no stack trace
  and is not thrown.
- Private constructor + factories: an `Error` always has a non-empty code and a valid type.

## Error catalogs per aggregate

Group the errors of each aggregate or module in a static class. Static instances do not allocate
per use; the ones that carry data are created only on the failure path.

```csharp
public static class OrderErrors
{
    public static readonly Error NotFound = Error.NotFound("Order.NotFound", "The order does not exist.");
    public static readonly Error NoLines = Error.Failure("Order.NoLines", "The order must have at least one line.");
    public static readonly Error DuplicateNumber = Error.Conflict("Order.DuplicateNumber", "An order with that number already exists.");
    public static readonly Error CustomerRequired = Error.Validation("Order.CustomerRequired", "The customer is required.", "customerId");
    public static readonly Error NumberRequired = Error.Validation("Order.NumberRequired", "The order number is required.", "number");
    public static readonly Error NumberTooLong = Error.Validation("Order.NumberTooLong", "The order number cannot exceed 20 characters.", "number");
    public static readonly Error QuantityInvalid = Error.Validation("Order.QuantityInvalid", "Every line quantity must be greater than zero.", "lines");
    public static readonly Error BelowMinimum = Error.Failure("Order.BelowMinimum", "The order total is below the minimum amount.");
    public static readonly Error AlreadyCanceled = Error.Conflict("Order.AlreadyCanceled", "The order is already canceled.");
    public static readonly Error ConcurrencyConflict = Error.Conflict("Order.ConcurrencyConflict", "The order was modified by another user.");

    public static Error InvalidTransition(OrderStatus from, OrderStatus to) =>
        Error.Conflict("Order.InvalidTransition", $"Cannot change from {from} to {to}.")
             .WithMetadata("from", from.ToString())
             .WithMetadata("to", to.ToString());
}
```

- The catalog is living documentation: a client can list every possible code.
- Do not create "generic" errors (`Error.Failure("Error", "Something went wrong")`): they lose
  the value of the pattern. If you do not know which code to use, it is probably an exception.
- Use `static readonly` (not `const`, not properties that create a new instance on every access).

## Result and `Result<T>`: design decisions

| Decision | Choice | Reason |
|---|---|---|
| `struct` or `class` | `readonly struct` | Zero allocations on the success path (measured: 0 bytes in 100,000 iterations of `Bind`+`Map`) |
| One or several errors | Several (`IReadOnlyList<Error>`) + an `Error` shortcut to the first | Validation needs to accumulate; everything else uses the first |
| `default(Result<T>)` | It is the `Result.Uninitialized` **failure** | An unassigned field or variable never passes as a silent success |
| Reading `Value` on a failure | Throws `InvalidOperationException` | It is a programming error: fail fast |
| Reading `Error` on a success | Throws `InvalidOperationException` | Same |
| Safe access | `TryGetValue(out T, out Error)` with `[MaybeNullWhen]`/`[NotNullWhen]` | The .NET Try pattern with compiler nullability analysis |
| Equality | Structural (`==`, `IEquatable`) | Readable tests: `Assert.Equal(OrderErrors.NotFound, result.Error)` |
| Propagating failures | Shares the error array (internal) | No copies when chaining `Bind`/`Map` |
| `Result<T>` with a nullable `T` | `Result<string?>.Success(null)` is a valid success | "Success without a value" and "failure" are different things |

Size: `Result<T>` takes `T` + a reference + a `bool` (with padding). For large `T` (structs above the
~16-byte guideline) return a class or a record class as `T`, not a large struct.

## Implicit conversions and their limits (verified)

```csharp
public Result<Order> Find(Guid id)
{
    Order? order = ...;
    if (order is null)
    {
        // Error → Result<Order>.
        return OrderErrors.NotFound;
    }

    // Order → Result<Order>.
    return order;
}
```

Checked with the C# 14 compiler (.NET SDK 10.0.404):

| Case | Result | Solution |
|---|---|---|
| `return order;` with a concrete class/struct `T` | Compiles | — |
| `return new List<int>();` to `Result<IReadOnlyList<int>>` | Compiles (the source is a class) | — |
| `return list;` when `list` is `IReadOnlyList<int>` | **Error CS0029**: C# does not apply user-defined conversions from an interface type | `Result<IReadOnlyList<int>>.Success(list)` |
| `Result<Error>` (T is `Error`) | **Error CS0457**: ambiguous conversion | Do not use `Error` as a value; if it is essential, explicit factories |
| `cond ? Error : Result.Success()` | Compiles (natural type `Result`) | — |

Inside the library (`Map`, `MapAsync`, `SelectMany`) an explicit `Result<TOut>.Success(...)` is
always used so that they work with any `TOut`, interfaces included.

## Reading the result correctly

```csharp
// 1. Early return (the most readable option in C# with I/O and several steps).
Result<Order> created = Order.Create(number, customerId, lines);
if (!created.TryGetValue(out Order? order))
{
    return Result<OrderDto>.Failure(created.Errors);
}

// Here the compiler knows 'order' is not null.

// 2. With the error in the same call.
if (!result.TryGetValue(out OrderDto? dto, out Error? error))
{
    // 'error' is not null here. LogRejected is a [LoggerMessage] method (dotnet-opentelemetry, logging).
    LogRejected(logger, error.Code);
}

// 3. Exhaustive: forces both paths to be handled.
string message = result.Match(dto => $"Order {dto.Number}", errors => errors[0].Description);

// 4. Explicit check (valid, but no protection if it is forgotten).
if (result.IsSuccess)
{
    Use(result.Value);
}
```

Never: `result.Value` without a prior check "because it never fails". If it truly never fails,
the method should not return Result.

## Errors in entities and value objects

```csharp
public sealed class Order
{
    // Only the factory creates orders.
    private Order() { }

    // Factory: an invalid Order never comes into existence.
    public static Result<Order> Create(string number, Guid customerId, IReadOnlyCollection<NewOrderLine> lines)
    {
        if (lines.Count == 0)
        {
            return OrderErrors.NoLines;
        }

        // UUIDv7 suits PostgreSQL; on SQL Server let EF Core generate the key (entity-framework-core skill).
        var order = new Order { Id = Guid.CreateVersion7(), Number = number, CustomerId = customerId, Status = OrderStatus.Draft };
        // ... lines
        return order;
    }

    public Result Place() => Status == OrderStatus.Draft
        ? SetStatus(OrderStatus.Placed)
        : OrderErrors.InvalidTransition(Status, OrderStatus.Placed);
}
```

- **Business rules → Result. Programming preconditions → exception.** Example: a negative
  quantity coming from the user is `Validation` (validated earlier); a negative quantity coming
  from another internal method is `ArgumentOutOfRangeException`.
- A value object with validation (`Email.Create(string)`, `Money.Create(decimal, string)`)
  returns `Result<T>`; its constructor is private.
- EF Core materializes entities with the private constructor without going through the factory:
  that is correct, the persisted data was already valid.
- Do not mix: a domain method that returns `Result` must not also throw for business rules.

## Design variants and when to choose them

| Variant | When | Cost |
|---|---|---|
| **This implementation** (struct, `Error` with `ErrorType`, several errors) | Business APIs and services in general | — |
| `Result<T>` as a **class** (inheritance `Result<T> : Result`) | You need to treat `Result<T>` as `Result` polymorphically (generic pipelines) | One allocation per result; `null` possible |
| `Result<T, TError>` with an error typed per operation | Libraries where each operation has a closed set of errors and the caller does an exhaustive `switch` | Longer signatures; more rigid composition |
| Error hierarchy (`record NotFoundError : Error`) | You need strongly typed data per error (not `Metadata`) | More types; `switch` on the type in the HTTP layer |
| A single error (no list) | No accumulated validation (internal processes, workers) | You lose the 400 response with every field |
| Discriminated union (closed `record` hierarchy, `OneOf`, `Dunet`) | Several outcomes with different data per case | See [libraries.md](libraries.md#discriminated-unions-on-net-10) |

Choose **one** variant per solution and use it everywhere. Mixing two `Result` types (your own
and a library's) forces conversions at every boundary.

## Serialization and layer boundaries

- **Do not serialize `Result<T>` to clients.** The HTTP layer translates it into a success body or
  into Problem Details (RFC 9457). The HTTP client never sees `isSuccess`.
- Between internal services with messaging, publish events or responses with their own contract
  (a DTO), not the `Result` type.
- Do not store `Result` in a cache or in the database. Cache the success value; failures are
  usually not cached (or with a short TTL if they are frequent `NotFound`s).
- Do not capture `Result` in fields of long-lived classes: it is a return value.
