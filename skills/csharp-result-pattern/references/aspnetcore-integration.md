# ASP.NET Core 10 integration

## Contents
- [Principle: a single translation point](#principle-a-single-translation-point)
- [Base configuration: Problem Details and exceptions](#base-configuration-problem-details-and-exceptions)
- [Minimal APIs with TypedResults and Results<...>](#minimal-apis-with-typedresults-and-results)
- [Error response format](#error-response-format)
- [MVC controllers](#mvc-controllers)
- [Global handler for the unexpected](#global-handler-for-the-unexpected)
- [Input validation on .NET 10](#input-validation-on-net-10)
- [OpenAPI](#openapi)
- [Security of error responses](#security-of-error-responses)

## Principle: a single translation point

The handler returns `Result<T>`; the endpoint translates it to HTTP **only once** with
`ToHttpResult()` / `ToCreatedHttpResult()` / `ToActionResult()`. No other layer knows about
status codes. The `ErrorType → status` mapping lives in `ToStatusCode()`
(`assets/code/ResultHttpExtensions.cs`):

| ErrorType | Status | Response |
|---|---|---|
| Only `Validation` errors | 400 | `ValidationProblem` with `errors` grouped by property |
| `Unauthorized` | 401 | `ProblemHttpResult` |
| `Forbidden` | 403 | `ProblemHttpResult` |
| `NotFound` | 404 | `ProblemHttpResult` |
| `Conflict` | 409 | `ProblemHttpResult` |
| `Failure` | 422 | `ProblemHttpResult` |
| `Unexpected` | 500 | Generic `ProblemHttpResult`, **without** code or description |

With mixed errors (validation + another type), the first non-validation error wins.

## Base configuration: Problem Details and exceptions

```csharp
// Problem Details conventions, problem type catalog and the global exception handler:
// the dotnet-problem-details skill (assets/code). ASP.NET Core already adds traceId.
ProblemTypeCatalog problemTypes = new ProblemTypeCatalog(new Uri("https://api.example.com/problems/"))
    .Add("Order.DuplicateNumber", "Duplicate order number", StatusCodes.Status409Conflict);
builder.Services.AddStandardProblemDetails(problemTypes);

WebApplication app = builder.Build();

// Unhandled exceptions become Problem Details 500.
app.UseExceptionHandler();

// Routing 404/405 without a body become Problem Details.
app.UseStatusCodePages();
```

- `AddProblemDetails` registers `IProblemDetailsService`; `TypedResults.Problem` and
  `ValidationProblem` produce `application/problem+json` (RFC 9457) and go through
  `CustomizeProblemDetails` (verified: the `traceId` appears in Result responses).
- On .NET 10, `UseExceptionHandler` no longer logs the exceptions that an `IExceptionHandler`
  marked as handled; `ProblemExceptionHandler` logs them itself, so do not also restore the log
  with `SuppressDiagnosticsCallback` (every exception would be logged twice).

## Minimal APIs with TypedResults and Results<...>

```csharp
RouteGroupBuilder orders = app.MapGroup("/orders");

orders.MapPost("/", async Task<Results<Created<OrderDto>, ValidationProblem, ProblemHttpResult>> (
        CreateOrderCommand command, ICommandHandler<CreateOrderCommand, OrderDto> handler, CancellationToken cancellationToken) =>
    (await handler.HandleAsync(command, cancellationToken)).ToCreatedHttpResult(o => $"/orders/{o.Id}"));

orders.MapGet("/{id}", async Task<Results<Ok<OrderDto>, ValidationProblem, ProblemHttpResult>> (
        Guid id, GetOrderHandler handler, CancellationToken cancellationToken) =>
    (await handler.HandleAsync(id, cancellationToken)).ToHttpResult());

orders.MapPost("/{id}/place", async Task<Results<Ok<OrderDto>, ValidationProblem, ProblemHttpResult>> (
        Guid id, PlaceOrderHandler handler, CancellationToken cancellationToken) =>
    (await handler.HandleAsync(id, cancellationToken)).ToHttpResult());
```

- `Results<T1, ..., Tn>` is an ASP.NET Core union of results (from 2 to 6 types, checked in
  `Microsoft.AspNetCore.Http.Results.dll` 10.0.15). Returning an undeclared type is a
  **compile-time error**, and each type contributes its metadata to OpenAPI.
- Declare the lambda's return type (`async Task<Results<...>> (...) =>`) so OpenAPI can see it;
  with `IResult` that information is lost.
- The extension implements the translation with separate `return` statements: a ternary
  operator between `Ok<T>` and `Results<ValidationProblem, ProblemHttpResult>` does not compile
  because there is no conversion between unions of different arity.
- For commands without a value: `Result.ToHttpResult()` → `Results<NoContent, ValidationProblem, ProblemHttpResult>`.
- For other responses (for example `Accepted`), write one more extension with the same pattern;
  do not return a generic `IResult`.

## Error response format

Verified with `TestServer` (the skill's integration tests):

```json
// 409: Result with Error.Conflict; the code is registered in the problem type catalog above.
{
  "type": "https://api.example.com/problems/Order.DuplicateNumber",
  "title": "Duplicate order number",
  "status": 409,
  "detail": "An order with that number already exists.",
  "instance": "/orders",
  "errorCodes": ["Order.DuplicateNumber"],
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}

// 400: several Validation errors accumulated with Combine.
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "customerId": ["The customer is required."], "number": ["The order number is required."], "lines": ["Every line quantity must be greater than zero."] },
  "errorCodes": ["Order.CustomerRequired", "Order.NumberRequired", "Order.QuantityInvalid"],
  "traceId": "00-..."
}
```

- RFC 9457: `title` summarizes the problem **type**, `detail` explains this occurrence, and the
  stable code goes in `errorCodes`. A code registered in the problem type catalog of the
  `dotnet-problem-details` skill gets its own `type` URI and title; any other code keeps the
  default type and the status phrase as title ("Conflict").
- `errorCodes` lets the client react by code without parsing text.
- The property names in `errors` must match the contract's JSON (camelCase).

## MVC controllers

```csharp
[ApiController]
[Route("api/orders")]
public sealed class OrdersController(GetOrderHandler handler) : ControllerBase
{
    [HttpGet("{id}")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderDto>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(id, cancellationToken)).ToActionResult(this);
}
```

`ToActionResult` (`assets/code/ResultActionResultExtensions.cs`) builds the problem with
`ProblemDetailsFactory`, adds the `errorCodes` extension and runs `CustomizeProblemDetails` once
more (the factory customizes before the codes exist), so the body is the same as with Minimal APIs,
problem type catalog included. Do not return Minimal API `IResult` problems from an
`[ApiController]`: MVC's problem writer rebuilds them and drops the validation `errors`. The `ProducesResponseType` attributes
document OpenAPI.

## Global handler for the unexpected

Use `ProblemExceptionHandler` of the `dotnet-problem-details` skill (registered by
`AddStandardProblemDetails`): 500 without the exception text, malformed requests with their own
status (the middleware itself answers 499 when the client disconnects), and the exception logged with the response's
`traceId` (since .NET 10 the middleware no longer logs exceptions that a handler reports as handled). An unavailable
dependency is answered 503 with `Retry-After` by a handler registered before it (`dotnet-resilience`).

- This handler is the **complement** of Result: everything that is not an expected failure ends up here.
- Do not use it to turn business exceptions into 4xx (centralized "exceptions as control
  flow"). If a failure is expected, return it as a Result from where it originates.
- Verified: an exception with an internal message responds 500 without including that message.

## Input validation on .NET 10

- **Minimal APIs**: `builder.Services.AddValidation()` validates DataAnnotations on parameters
  and bodies and responds 400 automatically (new in .NET 10). It covers format and required fields.
- **Controllers**: `[ApiController]` responds 400 with `ValidationProblemDetails` if the
  `ModelState` is invalid.
- **Rules that need data or context** (uniqueness, per-customer limits, current state): in the
  handler, returning `NotFound`, `Conflict` (a duplicate) or `Failure` (a business rule) errors;
  only format and shape checks belong in a validation decorator. See [application-integration.md](application-integration.md#validation-as-a-decorator).

Do not duplicate the same rule in DataAnnotations and in the validator: each rule in one place.

## OpenAPI

- With `Results<Ok<T>, ValidationProblem, ProblemHttpResult>` the .NET 10 OpenAPI document
  (`Microsoft.AspNetCore.OpenApi`, `AddOpenApi()` / `MapOpenApi()`) includes 200 with the schema
  of `T` and 400 `application/problem+json` with `HttpValidationProblemDetails`.
- `ProblemHttpResult` does not declare a fixed status and contributes no responses to the
  document: add `.ProducesProblem(404)` / `.ProducesProblem(409)` to the endpoint to document the
  specific failures it can return.
- Verified by generating `/openapi/v1.json`: `POST /orders` → 201, 400; `POST /orders/{id}/place`
  with `ProducesProblem` → 200, 400, 404, 409.

```csharp
orders.MapPost("/{id}/place", ...)
      .ProducesProblem(StatusCodes.Status404NotFound)
      .ProducesProblem(StatusCodes.Status409Conflict);
```

## Security of error responses

See also the `dotnet-owasp-security` skill (A10:2025 *Mishandling of Exceptional Conditions*).

- `Unexpected` never exposes `Code` or `Description` to the client; they are logged on the server.
- `Description` does not contain other users' data, SQL, paths, server names or exception text.
- A resource of another tenant/user: return `NotFound` (404), not `Forbidden`, so as not to reveal that it exists.
- Generic authentication errors: "Invalid credentials", without distinguishing an unknown user
  from a wrong password (account enumeration).
- Keep roughly the same response time for successful and failed authentication.
