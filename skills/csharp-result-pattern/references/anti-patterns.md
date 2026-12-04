# Result pattern anti-patterns

## Contents
- [Summary](#summary)
- [Ignoring the result](#ignoring-the-result)
- [Catching everything and turning it into a Result](#catching-everything-and-turning-it-into-a-result)
- [Result for programming errors](#result-for-programming-errors)
- [Reading Value without checking](#reading-value-without-checking)
- [Generic or text-based errors](#generic-or-text-based-errors)
- [HTTP status codes in the domain](#http-status-codes-in-the-domain)
- [`Result<bool>` and `Result<Result<T>>`](#resultbool-and-resultresultt)
- [Leaking internal details](#leaking-internal-details)
- [Throwing and returning in the same method](#throwing-and-returning-in-the-same-method)
- [Automatic detection](#automatic-detection)

## Summary

| Anti-pattern | Consequence | Fix |
|---|---|---|
| Ignoring a returned `Result` | The failure disappears silently | Assign, return, `Match`, or a configured CA1806 |
| `catch (Exception)` → `Error` | Hides defects and broken infrastructure | Catch only expected exceptions with a `when` filter |
| Result for `null`/range/impossible state | Noise; programming errors treated as business errors | `ArgumentException` / `InvalidOperationException` |
| `result.Value` without checking | `InvalidOperationException` in production | `TryGetValue`, `Match` or an early return |
| `Error.Failure("Error", exception.Message)` | No contract; leaks information | A catalog with stable codes |
| `StatusCode` inside the `Error` | Domain coupled to HTTP | `ErrorType` + translation in the endpoint |
| `Result<bool>` | Three confusing states | `Result` (without a value) or a named type |
| `Result<Result<T>>` | `Map` used instead of `Bind` | `Bind` |
| Turning `OperationCanceledException` into a Result | Cancellation treated as a business failure | Let it propagate |
| Result on every private method | Ceremony without benefit | Result at use case boundaries and domain operations |
| Two Result types in the same solution | Conversions at every boundary | A single representation |

## Ignoring the result

```csharp
// ✗ The failure is lost: the order was never marked and nobody notices.
order.Place();
await dbContext.SaveChangesAsync(cancellationToken);

// ✓
Result placed = order.Place();
if (placed.IsFailure)
{
    return Result<OrderDto>.Failure(placed.Errors);
}
```

The compiler does not warn by default. Options verified on .NET 10:
- **CA1806** with the list of methods in `.editorconfig` (it accepts simple names or
  documentation IDs). Verified: it emits the warning when `Save()` is ignored.

  ```ini
  [*.cs]
  dotnet_diagnostic.CA1806.severity = warning
  dotnet_code_quality.CA1806.additional_use_results_methods = Place|Cancel|Pay
  ```
  Limitation: it works by **method name**, not by return type; it does not cover an `await` of a
  `Task<Result>` whose value is discarded.
- **`[MustUseReturnValue]`** from `JetBrains.Annotations` (MIT): a warning in Rider/ReSharper,
  not in the compiler.
- **This skill's audit script** (`scripts/audit-results.sh`, rule RES001): finds calls to methods
  that return `Result` used as statements, including `await` ones.
- **Tests**: each use case has one test per expected failure (see [testing.md](testing.md)).

## Catching everything and turning it into a Result

```csharp
// ✗ A database outage, a NullReferenceException or a bug becomes a "Failure".
try
{
    ...
}
catch (Exception exception)
{
    return Error.Failure("Order.SaveFailed", exception.Message);
}

// ✓ Only the expected case, with a filter; the rest goes up to the global handler (500 + log).
catch (DbUpdateException exception) when (DbErrors.IsUniqueViolation(exception))
{
    return OrderErrors.DuplicateNumber;
}
```

Consequences of the ✗: the stack trace is not logged, alerts do not fire, the retry strategy
does not act and the client receives 422 instead of 500 (OWASP A10:2025 *Mishandling of
Exceptional Conditions*: "fail open"). In addition, `exception.Message` leaks internal details.

A reasonable exception: the boundary of a background process can catch `Exception` to log and
continue with the next message, but it does **not** turn it into a business Result.

## Result for programming errors

```csharp
// ✗
public Result<decimal> ApplyDiscount(Order? order, decimal percentage)
{
    if (order is null)
    {
        return Error.Validation("Order.Null", "The order is null.");
    }
    ...
}

// ✓ The internal caller has a defect: fail fast.
public decimal ApplyDiscount(Order order, decimal percentage)
{
    ArgumentNullException.ThrowIfNull(order);
    ArgumentOutOfRangeException.ThrowIfNegative(percentage);
    ...
}
```

If the value comes from the user, it is validated earlier (Validation) and the internal method
can assume it is correct.

## Reading Value without checking

```csharp
// ✗
OrderDto dto = (await handler.HandleAsync(id, cancellationToken)).Value;

// ✓
Result<OrderDto> result = await handler.HandleAsync(id, cancellationToken);
if (!result.TryGetValue(out OrderDto? dto, out Error? error))
{
    return ...;
}
```

`Value` throws `InvalidOperationException` on a failure on purpose: it is a defect of the caller.
In tests, `ShouldBeSuccess()` gives a better message than `.Value`.

## Generic or text-based errors

```csharp
// ✗ Impossible to handle in code; the text changes and breaks clients.
return Error.Failure("Error", "The operation could not be completed.");
if (result.Error.Description.Contains("duplicate"))
{
    // ...
}

// ✓
return OrderErrors.DuplicateNumber;
if (result.Error == OrderErrors.DuplicateNumber)
{
    // ...
}
```

## HTTP status codes in the domain

```csharp
// ✗
public sealed record Error(string Code, string Message, int HttpStatus);

// ✓ The domain describes the category; the endpoint decides the status.
// ToStatusCode() maps to 409 only in the web layer.
Error.Conflict("Order.InvalidTransition", "...");
```

The same use case can run from a worker, gRPC or a CLI, where HTTP does not exist.

## `Result<bool>` and `Result<Result<T>>`

- `Result<bool>` mixes three states (success-true, success-false, failure). If `false` is a
  failure, use `Result` with an error; if it is data, use a named type (`Result<Eligibility>`).
- `Result<Result<T>>` appears when `Map` is used with a function that returns `Result`: use `Bind`.

## Leaking internal details

```csharp
// ✗ Table names, SQL, paths or other users' data reach the client.
return Error.Conflict("Db.Error", sqlException.Message);

// Account enumeration.
return Error.NotFound("User.NotFound", $"The user {email} does not exist.");

// ✓
return PersistenceErrors.Duplicate;

// Same message for an unknown user and a wrong password.
return AuthErrors.InvalidCredentials;
```

See the `dotnet-owasp-security` skill (logging and error handling).

## Throwing and returning in the same method

```csharp
// ✗ The caller does not know what to expect: try/catch or check the Result?
public Result Cancel()
{
    if (Status == OrderStatus.Paid)
    {
        throw new BusinessException("The order cannot be canceled.");
    }

    if (Status == OrderStatus.Canceled)
    {
        return OrderErrors.AlreadyCanceled;
    }
    ...
}
```

Rule: in a method that returns `Result`, **every** business rule returns an error; only
programming defects throw.

## Automatic detection

`scripts/audit-results.sh` reviews `.cs` files with heuristics (it does not replace review):

| Rule | Detects |
|---|---|
| RES001 | A call to a method that returns `Result` used as a statement (ignored result) |
| RES002 | `catch (Exception)` without a filter that returns an `Error`/`Result` |
| RES003 | `.Value` read directly on the call that produces the `Result` |
| RES004 | `Result<bool>` |
| RES005 | `exception.Message` / `.ToString()` of an exception inside an `Error` |
| RES006 | `throw` of a custom business exception in a method that returns `Result` |
| RES007 | `OperationCanceledException`/`TaskCanceledException` turned into an `Error` without a filter |
| RES008 | ASP.NET Core `StatusCodes.Status*` constants in projects that are neither web nor test projects |
