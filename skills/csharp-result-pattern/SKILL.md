---
name: csharp-result-pattern
description: Implements and reviews the Result pattern in C# 14 / .NET 10 - returning expected business failures (validation, not found, conflict, rule violations) as typed values instead of exceptions. Provides a zero-dependency reference implementation (Error with ErrorType, readonly struct Result and generic Result of T, Match/Map/Bind/Ensure/Combine with C# 14 extension members, async chaining), translation to HTTP with TypedResults, typed Results unions and Problem Details (RFC 9457) for Minimal APIs and MVC, integration with handlers, validation decorators, EF Core (unique and concurrency violations), outbound HttpClient, logging and tests, plus an audit script for misuse. Use whenever designing or writing code that can fail in an expected way, error handling for use cases, endpoints or domain methods, or when the user mentions Result, ErrorOr, FluentResults, Either, railway-oriented programming or exceptions as control flow.
when_to_use: Trigger on "Result pattern", "Result of T", "generic Result", "error handling", "business errors", "exceptions vs", "avoid exceptions", "exceptions as control flow", "ErrorOr", "FluentResults", "Ardalis.Result", "OneOf", "railway", "Problem Details", "TypedResults", "ValidationProblem", "return 404/409/422", "accumulated validation", "discriminated union".
argument-hint: "[file, use case or error-handling question]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  csharp-version: "14"
---

# Result pattern in C# 14 / .NET 10

Goal: **expected failures** (validation, not found, conflict, business rule) travel as typed
values that are visible in the signature, and **exceptions** are kept for what is truly
exceptional, with a single translation to HTTP at the boundary.

Arguments received: $ARGUMENTS

## Principles

1. **Result complements exceptions; it does not replace them.** Programming error or broken
   environment → exception. A failure the caller expects and must handle → `Result`. Official
   guidance: *Try* methods and common conditions without exceptions; see [when-to-use.md](references/when-to-use.md).
2. **The failure is in the signature.** `Task<Result<OrderDto>>` says it can fail; the caller
   cannot read the value without deciding what to do with the error.
3. **Errors with a stable code and a category.** `Error` = `Code` (contract) + `Description`
   (people) + `ErrorType` (decides the response). A static catalog per aggregate.
4. **A single translation point to HTTP.** The domain and the application know nothing about status codes.
5. **Only expected exceptions are translated.** EF Core uniqueness and concurrency → `Conflict`;
   everything else goes up to the global handlers (500, or 503 with `Retry-After` for an unavailable dependency;
   logging, no details to the client).
6. **Zero dependencies by default.** The implementation in `assets/code` covers the pattern; if a
   library is preferred, only with an MIT/Apache-2.0/BSD (or another
   permissive allow-listed) license verified for the exact version.

## Workflow

Copy this checklist and tick it as you go:

```
- [ ] 1. Detect whether the project already has a Result type (own or library) and reuse it
- [ ] 2. Classify each failure of the use case: exception, T?, Try or Result (and its ErrorType)
- [ ] 3. Define/extend the aggregate's error catalog (stable codes)
- [ ] 4. Domain: factories and business methods return Result
- [ ] 5. Handler: validates (Combine/decorator), orchestrates, persists with EF translation
- [ ] 6. Endpoint: ToHttpResult/ToCreatedHttpResult/ToActionResult with a typed Results<...>
- [ ] 7. Tests: each expected failure with its code and its HTTP status
- [ ] 8. Run scripts/audit-results.sh and build without warnings
```

### 1. Detect what exists

```bash
grep -rEn "(struct|class|record) (Result|Error)\b|ErrorOr<|FluentResults|Ardalis\.Result|CSharpFunctionalExtensions|OneOf<" --include=*.cs --include=*.csproj .
```

- If a Result type already exists, **use it** even if it differs from this skill; propose
  targeted improvements (for example, `ErrorType` or `default` as a failure) without introducing
  a second type.
- If none exists, install the reference implementation:

```bash
bash ${CLAUDE_SKILL_DIR}/scripts/install-result-pattern.sh <core-project-folder> <Root.Namespace.Results>
bash ${CLAUDE_SKILL_DIR}/scripts/install-result-pattern.sh <web-project-folder> <Root.Namespace.Results> --http --mvc
bash ${CLAUDE_SKILL_DIR}/scripts/install-result-pattern.sh <test-project-folder> <Root.Namespace.Results> --tests
```

### 2. Classify the failures

| Situation | Tool |
|---|---|
| Invalid user input | `Error.Validation(code, description, property)` → 400 with every field |
| Requested resource that does not exist or is not visible | `Error.NotFound` → 404 |
| Duplicate, concurrency, state transition not allowed | `Error.Conflict` → 409 |
| Business rule violated with well-formed data | `Error.Failure` → 422 |
| Not authenticated / no permission on the resource | `Error.Unauthorized` / `Error.Forbidden` (or `NotFound` so as not to reveal existence) |
| Null argument, impossible range, corrupt internal state | Exception (`ArgumentException`, `InvalidOperationException`) |
| Database down, network, timeout with no alternative, missing configuration | Exception → global handler |
| Cancellation | `OperationCanceledException`, never Result |
| "Nothing found" in an internal lookup with no error meaning | `T?` |

### 3–6. Implementation

```csharp
public static class OrderErrors
{
    public static readonly Error NotFound = Error.NotFound("Order.NotFound", "The order does not exist.");
    public static readonly Error NoLines = Error.Failure("Order.NoLines", "The order must have at least one line.");
    public static readonly Error ConcurrencyConflict = Error.Conflict("Order.ConcurrencyConflict", "The order was modified by another user.");
    public static Error InvalidTransition(OrderStatus from, OrderStatus to) =>
        Error.Conflict("Order.InvalidTransition", $"Cannot change from {from} to {to}.");
}

// Domain.
public Result Place() => Status == OrderStatus.Draft
    ? SetStatus(OrderStatus.Placed)
    : OrderErrors.InvalidTransition(Status, OrderStatus.Placed);

// Application: early returns (readable with I/O) or a Bind/Map chain (short pipelines).
public async Task<Result<OrderDto>> HandleAsync(Guid id, CancellationToken cancellationToken)
{
    Order? order = await dbContext.Orders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
    if (order is null)
    {
        return OrderErrors.NotFound;
    }

    Result placed = order.Place();
    if (placed.IsFailure)
    {
        return Result<OrderDto>.Failure(placed.Errors);
    }

    Result saved = await dbContext.SaveChangesResultAsync(concurrency: OrderErrors.ConcurrencyConflict, cancellationToken: cancellationToken);
    return saved.IsSuccess ? order.ToDto() : Result<OrderDto>.Failure(saved.Errors);
}

// HTTP: the only translation; return types visible to OpenAPI.
orders.MapPost("/{id}/place", async Task<Results<Ok<OrderDto>, ValidationProblem, ProblemHttpResult>> (
        Guid id, PlaceOrderHandler handler, CancellationToken cancellationToken) =>
    (await handler.HandleAsync(id, cancellationToken)).ToHttpResult())
    .ProducesProblem(StatusCodes.Status404NotFound)
    .ProducesProblem(StatusCodes.Status409Conflict);
```

Reading a result: `TryGetValue(out value, out error)` (correct nullability), `Match(...)`
(exhaustive) or `IsSuccess` + `Value`. **Never** `Value` without checking.

## Mandatory rules

- `default(Result)`/`default(Result<T>)` is a failure (`Result.Uninitialized`), never a success.
- `Value` on a failure and `Error` on a success throw `InvalidOperationException` (a caller defect).
- No result is ignored: assign it, return it or handle it (configurable CA1806 + RES001).
- No `catch (Exception)` → `Error`; only expected exceptions with a `when` filter.
- `Description` without `exception.Message`, SQL, paths or other users' data; `Unexpected`
  responds with a generic 500 (OWASP A10:2025).
- Expected errors are logged with their **code** at `Information`/`Warning` level, not `Error`.
- `Map` for functions that cannot fail; `Bind` for those that return `Result`; `Combine` for
  independent validations.
- If `T` is an interface, use `Result<T>.Success(x)`: C# does not apply user-defined implicit
  conversions from interface-typed expressions (CS0029).
- A single Result representation across the whole solution.
- **.NET 10 / C# 14 only**: `net10.0`, `Microsoft.*` packages on their 10.x line; no feature from
  later C# or .NET versions even if it appears in the documentation.

## Performance (measured on .NET 10)

A failure with Result ≈ 4.6 ns / 32 B versus ≈ 3.4 µs / 320 B for an exception thrown and
caught; the success path with `Bind`/`Map` and `static` lambdas allocates 0 bytes. Performance is
a secondary benefit: the main one is the explicit contract. Details and a reproducible benchmark
in [sources.md](references/sources.md#measurement-exceptions-versus-result).

## Reviewing existing code

```bash
bash ${CLAUDE_SKILL_DIR}/scripts/audit-results.sh src/            # Report.
bash ${CLAUDE_SKILL_DIR}/scripts/audit-results.sh src/ --strict   # Exit code 1 when there are findings (CI).
```

Rules RES001–RES008 (ignored result, catch-all to Result, direct `.Value`, `Result<bool>`,
exception details in errors, business exception in a Result method, cancellation turned into an
error, HTTP status outside the web layer). They are heuristics: confirm each finding. Details in
[anti-patterns.md](references/anti-patterns.md).

## Response format when proposing or reviewing

1. **Failure classification**: a table failure → tool → `ErrorType` → HTTP status.
2. **Error catalog**, new or modified.
3. **Code** per layer (domain, handler, infrastructure, endpoint).
4. **Tests** for each expected failure.
5. **Risks**: ignored results, exceptions that are still business errors, sensitive data.

## References

- [references/when-to-use.md](references/when-to-use.md) — Result versus exceptions, Try and `T?`; official guidance; `ErrorType` taxonomy; cost.
- [references/implementation.md](references/implementation.md) — `Error`/`Result` design, catalogs, verified implicit conversions, variants.
- [references/composition.md](references/composition.md) — `Match`, `Map`, `Bind`, `Ensure`, async, `Combine`, LINQ, performance.
- [references/aspnetcore-integration.md](references/aspnetcore-integration.md) — `TypedResults`, `Results<...>`, Problem Details, MVC, `IExceptionHandler`, OpenAPI.
- [references/application-integration.md](references/application-integration.md) — CQRS handlers, validation decorator, EF Core, transactions, `HttpClient`, logging, messaging.
- [references/testing.md](references/testing.md) — assertions, tests per layer, tools with free licenses.
- [references/libraries.md](references/libraries.md) — ErrorOr, FluentResults, Ardalis.Result and others (licenses and net10.0 compatibility); discriminated unions on .NET 10; pinned 10.x versions.
- [references/anti-patterns.md](references/anti-patterns.md) — common mistakes and audit rules.
- [references/sources.md](references/sources.md) — sources, verification and measurements.

Related skills: `csharp-design-patterns` (CQRS, decorators, licensing policy),
`entity-framework-core` (unique indexes, concurrency), `dotnet-owasp-security` (secure error
handling), `csharp-algorithm-complexity` (performance measurement), `csharp-coding-standards`
(naming, XML docs and English comments), `dotnet-problem-details` (the HTTP error pipeline and
error catalog), `dotnet-input-validation` (validation at every boundary as `Error.Validation`),
`dotnet-testing` (what to test and at which level), `dotnet-opentelemetry` (logging
failures with trace correlation), `dotnet-resilience` (dependency outages stay exceptions mapped to 503), `dotnet-clean-architecture` (this kit in the
SharedKernel of a modular monolith, `ToHttpResult` in its endpoints).
