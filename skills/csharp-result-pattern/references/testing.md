# Testing Result-based code

## Contents
- [What to test](#what-to-test)
- [Tools with free licenses](#tools-with-free-licenses)
- [Result assertions](#result-assertions)
- [Domain tests](#domain-tests)
- [Handler tests](#handler-tests)
- [HTTP layer tests](#http-layer-tests)
- [Tests of the Result implementation itself](#tests-of-the-result-implementation-itself)

## What to test

| Layer | Checks |
|---|---|
| Domain | Each rule returns the exact `Error` from the catalog; the state does not change after a failure |
| Validators | All expected errors appear together (`ShouldFailWithCodes`) |
| Handlers | Happy path, each expected failure, and that **nothing** is persisted on failure |
| Infrastructure | Expected exceptions (uniqueness, concurrency) are translated; the rest propagate |
| HTTP | Each `ErrorType` produces the right status and `errorCodes`; `Unexpected` leaks no data |

Compare errors by **code** (or by catalog instance, whose equality is by code and type), never by
the text of `Description`.

## Tools with free licenses

| Package | License | Note |
|---|---|---|
| `xunit.v3` | Apache-2.0 | Test framework |
| `MSTest`, `NUnit` | MIT | Equivalent alternatives |
| `Shouldly` | BSD-3-Clause | Fluent assertions |
| `AwesomeAssertions` | Apache-2.0 | Community fork of FluentAssertions 7 with a compatible API |
| `Microsoft.AspNetCore.Mvc.Testing` / `TestHost` 10.0.x | MIT | In-memory HTTP integration tests (not the 11.x line) |
| **`FluentAssertions` 8+** | **Commercial license (Xceed)** | **Do not use** in commercial software without a license; v7 was Apache-2.0 |

Always check the license of the specific version before adding it (skill
`csharp-design-patterns`, script `check-licenses.sh`).

Notes for xunit.v3 on the .NET 10 SDK (checked):
- `dotnet test` with xunit.v3 4.x uses Microsoft.Testing.Platform; VSTest mode is no longer
  supported on SDK 10. Enable the new mode in `global.json`:
  `{ "test": { "runner": "Microsoft.Testing.Platform" } }`.
- The xUnit1051 analyzer requires passing `TestContext.Current.CancellationToken` to methods
  that accept a `CancellationToken` (with `TreatWarningsAsErrors` the build fails).

## Result assertions

`assets/code/ResultAssertions.cs` does not depend on any framework: it throws
`ResultAssertionException` with a clear message, which any runner shows as a failure.

```csharp
// Returns the value to keep asserting.
OrderDto dto = result.ShouldBeSuccess();

// Contains that error (code + type).
result.ShouldFailWith(OrderErrors.NotFound);

// Contains an error of that type.
result.ShouldFailWithType(ErrorType.Conflict);

// Exact set.
validation.ShouldFailWithCodes("Order.CustomerRequired", "Order.NumberRequired");
```

Without helpers, with the framework's assertions:

```csharp
Assert.True(result.IsFailure);

// Equality by code + type.
Assert.Equal(OrderErrors.NotFound, result.Error);
Assert.Equal(["A.B", "C.D"], result.Errors.Select(e => e.Code));
```

## Domain tests

```csharp
public sealed class OrderTests
{
    private static Order NewOrder() =>
        Order.Create("SO-1", Guid.NewGuid(), [new NewOrderLine("SKU-1", 1, 10m)]).ShouldBeSuccess();

    [Fact]
    public void Create_WithoutLines_ReturnsNoLinesError()
    {
        Order.Create("SO-1", Guid.NewGuid(), []).ShouldFailWith(OrderErrors.NoLines);
    }

    [Fact]
    public void Place_AlreadyPlaced_ReturnsInvalidTransitionAndKeepsStatus()
    {
        Order order = NewOrder();
        order.Place().ShouldBeSuccess();

        Result again = order.Place();

        again.ShouldFailWithType(ErrorType.Conflict);
        Assert.Equal("Order.InvalidTransition", again.Error.Code);
        Assert.Equal(OrderStatus.Placed, order.Status);
    }
}
```

## Handler tests

Use the provider's real database in a container (Testcontainers, MIT) to test uniqueness and
concurrency translations with the engine's real codes. Do not replace it with SQLite or the EF
InMemory provider: they do not reproduce the engine's constraints, error codes or transactions.
Handlers without data access are tested with plain unit tests.

```csharp
[Fact]
public async Task HandleAsync_DuplicateNumber_ReturnsConflictAndPersistsNothingNew()
{
    // A context on the containerized database (Testcontainers).
    await using SalesDbContext dbContext = CreateContext();
    var handler = new CreateOrderHandler(dbContext, NullLogger<CreateOrderHandler>.Instance);
    var command = new CreateOrderCommand("SO-1", Guid.NewGuid(), [new NewOrderLine("SKU-1", 1, 10m)]);

    (await handler.HandleAsync(command, TestContext.Current.CancellationToken)).ShouldBeSuccess();
    dbContext.ChangeTracker.Clear();

    Result<OrderDto> second = await handler.HandleAsync(command, TestContext.Current.CancellationToken);

    second.ShouldFailWith(OrderErrors.DuplicateNumber);
    Assert.Equal(1, await dbContext.Orders.CountAsync(TestContext.Current.CancellationToken));
}

[Fact]
public async Task HandleAsync_InvalidCommand_ShortCircuitsAndAccumulatesErrors()
{
    var inner = new SpyHandler();
    var decorator = new ValidationDecorator<CreateOrderCommand, OrderDto>(inner, [new CreateOrderValidator()]);

    Result<OrderDto> result = await decorator.HandleAsync(new CreateOrderCommand("", Guid.Empty, []), TestContext.Current.CancellationToken);

    result.ToResult().ShouldFailWithCodes("Order.CustomerRequired", "Order.NumberRequired");
    Assert.False(inner.Called);
}
```

## HTTP layer tests

```csharp
public sealed class OrdersApiTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task GetOrder_UnknownId_Returns404ProblemDetails()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(
            $"/orders/{Guid.NewGuid()}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(
            TestContext.Current.CancellationToken);
        Assert.Equal("Order.NotFound", body.GetProperty("errorCodes")[0].GetString());
    }
}
```

On .NET 10 a source generator makes the top-level `Program` class public, so
`WebApplicationFactory<Program>` works without adding `public partial class Program;` (see the
`dotnet-testing` skill for the full factory).

You can also test the translation without a server: `ToHttpResult()` returns concrete types.

```csharp
Results<Ok<OrderDto>, ValidationProblem, ProblemHttpResult> httpResult =
    Result<OrderDto>.Failure(OrderErrors.NotFound).ToHttpResult();
ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(httpResult.Result);
Assert.Equal(404, problem.StatusCode);
Assert.Equal(["Order.NotFound"], Assert.IsType<string[]>(problem.ProblemDetails.Extensions["errorCodes"]));
```

## Tests of the Result implementation itself

If you modify `assets/code`, keep these properties (all verified in the skill):

- `default(Result)` and `default(Result<T>)` are the `Result.Uninitialized` failure.
- `Value` on a failure and `Error` on a success throw `InvalidOperationException`.
- `Failure([])` throws `ArgumentException`; `Failure(null)`, `ArgumentNullException`.
- `Bind`/`Map` stop at the first failure; `Combine` accumulates all of them.
- Structural equality; two `Error`s with the same code and type are equal.
- The success path of `Bind`/`Map` with `static` lambdas allocates 0 bytes
  (`GC.GetAllocatedBytesForCurrentThread()` before and after a loop).
