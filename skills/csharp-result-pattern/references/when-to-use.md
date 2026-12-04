# When to use Result (and when not to)

## Contents
- [The rule in one sentence](#the-rule-in-one-sentence)
- [What the official .NET guidance says](#what-the-official-net-guidance-says)
- [Decision tree](#decision-tree)
- [Table of common situations](#table-of-common-situations)
- [The four .NET tools for "can fail"](#the-four-net-tools-for-can-fail)
- [Error taxonomy (ErrorType)](#error-taxonomy-errortype)
- [Real cost: exceptions versus Result](#real-cost-exceptions-versus-result)
- [Where Result lives in the application](#where-result-lives-in-the-application)

## The rule in one sentence

**Result is for failures the caller expects and must decide how to handle; exceptions are for
failures the caller can neither foresee nor fix at that point.**

A failure is *expected* when it is part of the operation's contract: "the order does not
exist", "the balance is insufficient", "the number is already registered", "the state
transition is not allowed". A failure is *exceptional* when it signals a programming error or a
broken environment: a null argument, an index out of range, a database that is down, a full disk.

## What the official .NET guidance says

The Microsoft guidance neither forbids exceptions nor imposes Result; it sets a criterion:

- [Best practices for exceptions](https://learn.microsoft.com/en-us/dotnet/standard/exceptions/best-practices-for-exceptions):
  "Handle common conditions to avoid exceptions" and "Call Try* methods to avoid exceptions".
  For conditions that happen often, check first or return a value that signals the failure
  instead of throwing.
- [Framework Design Guidelines — Exceptions and performance](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/exceptions-and-performance):
  the **Tester-Doer** and **Try-Parse** patterns ("DO use the prefix 'Try' and Boolean return
  type") exist precisely for members that fail in common scenarios. The same guide warns:
  "DO NOT use error codes because of concerns that exceptions might affect performance
  negatively". Result is **not** a numeric error code: it is a type that forces the failure to be
  handled and carries structured information.
- [Handle errors in ASP.NET Core APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api):
  "Using `TypedResults` with `Results<TResult1,TResult2>` avoids throwing exceptions for
  expected business errors". Unhandled exceptions are left to `IExceptionHandler` /
  `UseExceptionHandler`.

Practical conclusion: **Result complements exceptions; it does not replace them.** Both coexist
in every well-designed application.

## Decision tree

```
Does the failure signal a programming error (null, range, impossible state)?
├─ Yes → throw ArgumentException / ArgumentNullException / InvalidOperationException.
└─ No → Can and should the caller react differently depending on the failure?
        ├─ No (it can only abort: network down, database unreachable, missing configuration)
        │     → let the exception bubble up to the global handler (500 / retry).
        └─ Yes → Is there only one failure reason (or does the reason not matter)?
                ├─ Yes, and it is a low-level or performance API → Try pattern (bool + out).
                ├─ Yes, and "no value" is not an error → T? (null) or Option.
                └─ No, there are several reasons or the reason is shown to the user → Result<T>.
```

## Table of common situations

| Situation | Tool | Why |
|---|---|---|
| Invalid user input (format, length, range) | `Result` with `Validation` errors | All of them are reported together to the client (400) |
| Business rule violated (balance, limit, state) | `Result` with `Failure`/`Conflict` | It is part of the use case contract |
| Resource that does not exist in a use case | `Result` with `NotFound` | The client decides what to do (404) |
| Internal lookup where "nothing found" is normal | `T?` | It is not an error; it does not deserve an `Error` |
| Duplicate detected by a unique index | EF exception translated **at the boundary** into `Result` | The database is the source of truth; see [application-integration.md](application-integration.md#entity-framework-core) |
| Optimistic concurrency conflict | `DbUpdateConcurrencyException` translated into `Conflict` | Expected in concurrent systems (409) |
| External service responds 404/422 | `Result` | A foreseen response of the remote contract |
| External service unreachable or timed out | `Result` if there is an alternative (degrade); exception otherwise | Depends on whether the caller can react |
| `null` parameter in a public method | `ArgumentNullException.ThrowIfNull` | Programming error |
| Reading `Value` from a failed result | `InvalidOperationException` | Programming error (it did not check) |
| Mandatory configuration missing at startup | Exception (fail fast) | Nobody can fix it at run time |
| Cancellation (`OperationCanceledException`) | Exception, **never** Result | The caller asked for it; it must propagate |
| Parsing in a hot loop | `TryParse` / `TryGetValue` | Zero allocations, standard .NET idiom |

## The four .NET tools for "can fail"

| Tool | Carries | Advantage | Limit |
|---|---|---|---|
| Exception | Type + message + stack | Impossible to ignore; crosses layers without code | Expensive when thrown; invisible in the signature; hidden control flow |
| `bool TryX(out T)` | Only "yes/no" | Zero allocations; BCL idiom | Does not say why it failed; does not compose with `async` (no `out` in async) |
| `T?` | "Present / absent" | Simple; the compiler warns with NRT | A single reason; ambiguous if `null` is a valid value |
| `Result<T>` | A value **or** typed errors | Failure visible in the signature; several errors; composes; works with `async` | Can be ignored if not reviewed; more code if overused |

## Error taxonomy (ErrorType)

The category decides how each layer responds; the detail goes in `Code`. Keep the list short.

| ErrorType | Meaning | HTTP | Example code |
|---|---|---|---|
| `Validation` | Malformed input data | 400 | `Order.NumberRequired` |
| `Unauthorized` | Authentication is missing | 401 | `Auth.TokenExpired` |
| `Forbidden` | Authenticated without permission on the resource | 403 | `Order.NotOwner` |
| `NotFound` | Does not exist **or is not visible** to the user | 404 | `Order.NotFound` |
| `Conflict` | Incompatible state: duplicate, concurrency, transition | 409 | `Order.InvalidTransition` |
| `Failure` | Business rule violated with well-formed data | 422 | `Order.CreditLimitExceeded` |
| `Unexpected` | A failure already logged that must not be exposed | 500 | `Payment.GatewayUnexpected` |

Decisions to document in each project:
- **422 versus 400 for business rules.** RFC 9110 defines 422 *Unprocessable Content* for
  well-formed content that cannot be processed; many teams prefer 400 for everything. Pick one
  and be consistent: the change lives in a single `switch`.
- **403 versus 404** when the resource exists but belongs to another user/tenant: responding 404
  avoids revealing that it exists (OWASP API1:2023 BOLA).

## Real cost: exceptions versus Result

- Throwing and catching an exception costs on the order of **microseconds** and allocates memory
  (the object, the stack trace); the cost grows with the depth of the stack that is unwound.
- .NET 9 rewrote managed exception handling and made it ~2× faster (Microsoft benchmark:
  123.03 ms → 54.68 ms, ratio 0.44, in
  [Performance Improvements in .NET 9](https://devblogs.microsoft.com/dotnet/performance-improvements-in-net-9/)).
  .NET 10 keeps that implementation. It is still orders of magnitude more expensive than
  returning a value.
- A `Result<T>` as a `readonly struct` **does not allocate on the success path** and on the
  failure path allocates only the error array (32 bytes with a static error, measured).
- This skill's own measurement (BenchmarkDotNet, .NET 10): see
  [sources.md](sources.md#measurement-exceptions-versus-result). The exact numbers depend on the
  hardware; the relative difference is what matters.

**Performance is not the main argument.** If a path throws few exceptions per second, the cost
is irrelevant. The strong arguments are: the failure is **in the signature**, the caller has to check
it before reading the value (CA1806 can flag ignored results), several errors can be **accumulated** and the flow is explicit. If performance
is the reason, measure first (skill `csharp-algorithm-complexity`).

## Where Result lives in the application

```
HTTP (endpoint/controller)   →  translates Result into TypedResults / ProblemDetails (the only place with HTTP status codes)
Application (handlers)       →  orchestrates: validates, calls the domain, persists; returns Result<T>
Domain (entities, VOs)       →  factories and business methods return Result; programming invariants throw
Infrastructure (EF, HTTP)    →  translates EXPECTED exceptions into Result; lets unexpected ones bubble up
```

- The domain knows nothing about HTTP: it uses `ErrorType`, not status codes.
- A private method called only from code that already validated does not need Result.
- Do not turn every method into Result: use it at use case boundaries and in domain operations
  that have business failures.
