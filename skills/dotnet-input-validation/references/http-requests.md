# Validating HTTP requests

## Contents
- [Binding sources](#binding-sources)
- [Strict JSON](#strict-json)
- [Built-in validation in Minimal APIs (.NET 10)](#built-in-validation-in-minimal-apis-net-10)
- [FluentValidation in Minimal APIs](#fluentvalidation-in-minimal-apis)
- [MVC controllers](#mvc-controllers)
- [Commands sent by several channels](#commands-sent-by-several-channels)
- [Query strings: paging, sorting and filtering](#query-strings-paging-sorting-and-filtering)
- [Headers](#headers)
- [Limits](#limits)
- [JSON Patch and partial updates](#json-patch-and-partial-updates)
- [Polymorphic JSON](#polymorphic-json)
- [Verified behavior](#verified-behavior)

## Binding sources

| Source | Validate | Notes |
|---|---|---|
| Route (`/orders/{id}`) | Type through binding (`Guid`, `int`); range in the validator or handler | Route constraints such as `{id:int:min(1)}` return **404**, not 400; Microsoft documents them for disambiguation only |
| Query string | Type, range, closed sets, page size | Bind to a record with `[AsParameters]` and validate it like a body |
| Headers | Format and length of the headers you read (`Idempotency-Key`, `If-Match`, `Last-Event-ID`); `traceparent` is parsed by ASP.NET Core, and `baggage` is untrusted (`dotnet-opentelemetry`) | Never trust `X-Forwarded-*` unless the proxy is known (`dotnet-owasp-security`) |
| Body (JSON) | Strict deserialization, then rules | Input DTOs only, never EF entities (over-posting, OWASP API3) |
| Form | Same as the body; antiforgery for cookie-authenticated forms | `FormOptions` limits |
| Files | Size, count, real content type, name | `SafeFileStorage` of the `dotnet-owasp-security` skill |

## Strict JSON

Lenient JSON lets invalid input reach the rules in a shape the rules do not expect. Configure
the HTTP JSON options once (the `SecurityBaseline` of the `dotnet-owasp-security` skill applies
these settings to Minimal APIs):

```csharp
builder.Services.ConfigureHttpJsonOptions(json =>
{
    // Rejects members the contract does not declare (over-posting, typos that would be ignored).
    json.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    json.SerializerOptions.AllowDuplicateProperties = false;
    json.SerializerOptions.RespectNullableAnnotations = true;
    json.SerializerOptions.RespectRequiredConstructorParameters = true;
    json.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    json.SerializerOptions.MaxDepth = 32;

    // Enums by name only: an undefined number such as 7 would otherwise bind and pass DataAnnotations.
    json.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
});
```

- `RespectNullableAnnotations` and `RespectRequiredConstructorParameters` turn a missing or `null`
  value of a non-nullable member into a deserialization error instead of a `null` that the rules
  must remember to check.
- `NumberHandling.Strict` rejects `"5"` for an `int`; the web defaults accept it.
- Deserialization failures produce a **400 without field details** (verified below) when
  `UseStatusCodePages()` or `UseExceptionHandler()` is in the pipeline (both are in the
  `dotnet-owasp-security` baseline); with `AddProblemDetails()` alone the 400 has an empty body.
  Clients get field-level messages from the rules; a malformed document is a client bug, not a
  user error.
- Enums: with `JsonStringEnumConverter(allowIntegerValues: false)` only defined names bind (and
  responses also write enums as names). If the contract uses numbers, keep the default converter
  and validate with `IsInEnum()` or `[EnumDataType(typeof(T))]`: by default an undefined number
  such as `7` binds and passes DataAnnotations (verified on .NET 10).
- `ConfigureHttpJsonOptions` only applies to Minimal APIs. MVC controllers read JSON with their
  own options; repeat the settings there:

```csharp
builder.Services.AddControllers().AddJsonOptions(json =>
{
    json.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    json.JsonSerializerOptions.AllowDuplicateProperties = false;
    json.JsonSerializerOptions.RespectNullableAnnotations = true;
    json.JsonSerializerOptions.RespectRequiredConstructorParameters = true;
    json.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    json.JsonSerializerOptions.MaxDepth = 32;
    json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));

    // The default messages name .NET types and annotations ("...contained in type 'Contact'").
    json.AllowInputFormatterExceptionMessages = false;
});
```

## Built-in validation in Minimal APIs (.NET 10)

```csharp
builder.Services.AddValidation();
builder.Services.AddProblemDetails();

app.MapPost("/customers", (CreateCustomerRequest request) => TypedResults.Created($"/customers/{Guid.CreateVersion7()}"));

public sealed record CreateCustomerRequest(
    [property: Required, StringLength(DbFieldLengths.FullName)] string Name,
    [property: Required, StringLength(DbFieldLengths.Email)] string Email,
    [property: Range(0, 150)] int? Age);
```

- A source generator discovers the types used as parameters of Minimal API handlers (body,
  `[AsParameters]`, query values with attributes) and validates DataAnnotations, `IValidatableObject`
  and nested objects and collections. The response is a 400 `ValidationProblemDetails`.
- Declare validated types in `.cs` files. `[ValidatableType]` and `[SkipValidation]` are
  **experimental in .NET 10** (build error ASP0029 unless suppressed); types used directly as
  handler parameters do not need them (Blazor forms do: see the UI reference).
- Call `AddValidation()` **once per project**. A second call site makes the generator fail with
  warning CS8785 (duplicate `ValidatableInfoResolver.g.cs`) and built-in validation silently stops:
  an invalid body then reaches the handler (verified on .NET 10). Keep warnings as errors so the
  build catches it.
- `.DisableValidation()` opts an endpoint out; the audit script flags it for review.
- `WithValidation<T>()` on a handler without a `T` parameter throws when the endpoint is built, so
  a wrong registration fails visibly instead of rejecting every request.
- Error keys are **CLR names** (`Name`, `Child.Email`), not the JSON names of the body. Keep this
  in mind when a client maps errors to fields, and do not mix this mechanism with the
  FluentValidation filter in the same API.
- DataAnnotations limits: `[EmailAddress]` only checks for one `@` that is not first or last
  (`x y@z` passes), `[Range]` on `decimal` needs `Range(typeof(decimal), "0", "999.99")` with
  `ParseLimitsInInvariantCulture = true`, and `[StringLength]` counts UTF-16 code units. Use custom
  attributes or FluentValidation for anything beyond simple rules.

## FluentValidation in Minimal APIs

The `ValidationEndpointFilter<T>` asset resolves `IValidator<T>`, validates and returns the same
`ValidationProblemDetails` as the rest of the Result pattern, with JSON paths and codes:

```csharp
builder.Services.AddValidatorsFromAssemblyContaining<CreateOrderRequestValidator>();

RouteGroupBuilder orders = app.MapGroup("/api/orders").WithTags("Orders");
orders.MapPost("/", CreateOrderAsync).WithValidation<CreateOrderRequest>();

static async Task<Results<Created<OrderDto>, ValidationProblem, ProblemHttpResult>> CreateOrderAsync(
    CreateOrderRequest request,
    CreateOrderHandler handler,
    CancellationToken cancellationToken)
{
    Result<OrderDto> result = await handler.HandleAsync(request.ToCommand(), cancellationToken);
    return result.ToCreatedHttpResult(order => $"/api/orders/{order.Id}");
}
```

Response for an invalid line:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "lines[1].quantity": ["'Quantity' must be between 1 and 10000. You entered 0."] },
  "errorCodes": ["CreateOrderRequest.Lines.Quantity.InclusiveBetween"]
}
```

- The property paths use the naming policy of `ConfigureHttpJsonOptions` (camel case by default),
  so the `errors` keys match the members the client sent.
- FluentValidation's default `InclusiveBetween` message includes the entered value. For fields that
  may hold personal data, set `WithMessage` without `{PropertyValue}`; the adapter never copies the
  attempted value into the error, but the default message text can.

## MVC controllers

- `[ApiController]` returns 400 automatically when `ModelState` is invalid (DataAnnotations and
  binding errors). Keep it on, and keep `SuppressModelStateInvalidFilter = false`.
- Deserialization errors appear under JSON-path keys such as `$.isAdmin`. By default their message
  names .NET types and nullability annotations; `AllowInputFormatterExceptionMessages = false`
  (above) replaces it with "The input was not valid." (verified on .NET 10).
- That automatic response has no `errorCodes`. To keep one format per API, give it a code with
  `InvalidModelStateResponseFactory`:

```csharp
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        ProblemDetailsFactory factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        ValidationProblemDetails problem = factory.CreateValidationProblemDetails(context.HttpContext, context.ModelState);
        problem.Extensions["errorCodes"] = new[] { "Request.Invalid" };
        return new BadRequestObjectResult(problem);
    };
});
```

- For FluentValidation, inject the validator and validate explicitly, or use a decorator on the
  command; do not use `FluentValidation.AspNetCore` automatic validation, which its authors no
  longer recommend and no longer maintain.

```csharp
[ApiController]
[Route("api/orders")]
public sealed class OrdersController(IValidator<CreateOrderRequest> validator, CreateOrderHandler handler) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<OrderDto>> CreateAsync(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        Result<CreateOrderRequest> validated = await validator.ValidateToResultAsync(request, cancellationToken: cancellationToken);
        if (validated.IsFailure)
        {
            return validated.ToResult().ToActionResult(this);
        }

        Result<OrderDto> result = await handler.HandleAsync(request.ToCommand(), cancellationToken);
        return result.ToActionResult(this);
    }
}
```

`ToActionResult` is the MVC translation of the `csharp-result-pattern` skill; it adds the same
`errorCodes` extension as the Minimal API translation.

## Commands sent by several channels

When the same command arrives from HTTP, a message consumer and a scheduled job, validate it in
the **validation decorator** of the command pipeline instead of in each entry point (the
`csharp-result-pattern` and `csharp-design-patterns` skills). Feed the decorator with
FluentValidation:

```csharp
public sealed class FluentValidationCommandDecorator<TCommand, TValue>(
    ICommandHandler<TCommand, TValue> inner,
    IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand, TValue>
    where TCommand : ICommand<TValue>
{
    public async Task<Result<TValue>> HandleAsync(TCommand command, CancellationToken cancellationToken = default)
    {
        List<Error> errors = [];
        foreach (IValidator<TCommand> validator in validators)
        {
            ValidationResult validationResult = await validator.ValidateAsync(command, cancellationToken);
            errors.AddRange(validationResult.ToResult(typeof(TCommand).Name).Errors);
        }

        return errors.Count == 0
            ? await inner.HandleAsync(command, cancellationToken)
            : Result<TValue>.Failure(errors);
    }
}
```

The HTTP request DTO is then validated by the decorator, not twice. Keep the endpoint filter for
endpoints that do not dispatch commands.

## Query strings: paging, sorting and filtering

```csharp
public sealed record ListOrdersQuery(int Page = 1, int PageSize = 20, string? SortBy = null, string? Search = null);

orders.MapGet("/", ListOrdersAsync).WithValidation<ListOrdersQuery>();

static async Task<Ok<PagedList<OrderListItem>>> ListOrdersAsync([AsParameters] ListOrdersQuery query, OrderQueries queries, CancellationToken cancellationToken) =>
    TypedResults.Ok(await queries.ListAsync(query, cancellationToken));
```

- Page and page size: a range with a hard maximum; a huge `pageSize` is a denial of service.
- Sorting and filter fields: an allow-list (see [principles.md](principles.md#allow-lists-and-closed-sets)),
  mapped to expressions in code, never to column names from the request.
- Search text: `SingleLineText` with a short maximum (for example 100); bind it as a parameter in
  the query, never concatenated.

## Headers

```csharp
public static class IdempotencyKey
{
    public const string HeaderName = "Idempotency-Key";

    private static readonly SearchValues<char> s_allowed =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_");

    // A UUID or an opaque token of 16 to 64 safe characters.
    public static bool IsValid(string? value) =>
        value is { Length: >= 16 and <= 64 }
        && !value.AsSpan().ContainsAnyExcept(s_allowed);
}
```

- Read only the headers the endpoint needs and validate each one (length and characters).
- Values that end up in other headers or in logs must not contain CR, LF or NUL.
- `If-Match` / `ETag`: compare with the stored concurrency token; a mismatch is a `Conflict` or
  412, not a validation error.

## Limits

| Limit | Default | Setting |
|---|---|---|
| Request body | 30,000,000 bytes (Kestrel) | `KestrelServerOptions.Limits.MaxRequestBodySize`; per endpoint `[RequestSizeLimit]` or `IHttpMaxRequestBodySizeFeature` |
| Request headers | 32 KB in total | `Limits.MaxRequestHeadersTotalSize` |
| Form values | 1,024 values by default | `FormOptions.ValueCountLimit`, `MultipartBodyLengthLimit` |
| JSON depth | 64 | `JsonSerializerOptions.MaxDepth` |
| Collections | None | Validator rule (`Must(items => items.Count <= n)`) |

Lower the body limit globally (the `dotnet-owasp-security` baseline uses 1 MB) and raise it only
on the endpoints that upload files.

## JSON Patch and partial updates

- Apply the patch to an **input DTO** that contains only editable properties, never to the entity.
- Validate the operations and paths against an allow-list before applying, then validate the
  patched DTO with the same validator as a full update.
- For simple partial updates prefer a DTO with optional members and explicit rules per member.

## Polymorphic JSON

Input with a type discriminator (`[JsonPolymorphic]` and `[JsonDerivedType]`) is an allow-list of
types, which is safe, but its failures behave differently from other JSON errors:

| Input for an abstract base type | System.Text.Json | Minimal API response |
|---|---|---|
| Known discriminator first (`{"$type":"card",...}`) | Derived type | Handler runs |
| Unknown discriminator (`"$type":"other"`, or wrong case `"Card"`) | `JsonException` | 400 |
| Discriminator missing | `NotSupportedException` | **500** |
| Discriminator not the first property | `NotSupportedException` | **500** |

- Prefer request contracts **without** polymorphism: an explicit `kind` member (an enum) plus one
  optional member per variant, checked by the validator (exactly one variant present and matching
  the kind).
- If you need polymorphism, set `AllowOutOfOrderMetadataProperties = true` (removes the ordering
  failure) and read the body yourself (`JsonSerializer.DeserializeAsync` inside the endpoint,
  catching `JsonException` and `NotSupportedException` and returning 400), so that a client error
  is never reported as a server error.
- Never accept type names from the payload (`TypeNameHandling` in Newtonsoft.Json,
  `$type` mapped to arbitrary CLR types): see the deserialization rules of `dotnet-owasp-security`.
- `InboundMessageValidator` already treats both exceptions as a malformed message.

## Verified behavior

Checked with SDK 10.0.404 and runtime 10.0.x, `AddValidation()`, `AddProblemDetails()`,
`UseExceptionHandler()`, `UseStatusCodePages()` and the strict JSON options above:

| Request | Response |
|---|---|
| DataAnnotations failures (length, range, nested `[EmailAddress]`) | 400 `ValidationProblemDetails`, keys `Name`, `Qty`, `Child.Email` |
| Unknown JSON member | 400 Problem Details without `errors` |
| Missing or `null` non-nullable member | 400 Problem Details without `errors` |
| `"abc"` for an `int` | 400 Problem Details without `errors` |
| `{id:int:min(1)}` with `0` | 404 |
| Endpoint with `.DisableValidation()` | Handler runs with invalid data |
| `[ValidatableType]` in code | Build error ASP0029 (experimental API) |
| `AddValidation()` called from two places in the project | Warning CS8785; invalid body reaches the handler |
| Undefined numeric enum value (`{"color":7}`) with default enum handling | Binds and passes DataAnnotations |
| Abstract `[JsonPolymorphic]` body without `$type`, or with `$type` after other members | 500 |
| MVC controller, unknown JSON member with `AddJsonOptions` strict settings | 400 `ValidationProblemDetails` with key `$.x`; the message names the .NET type unless `AllowInputFormatterExceptionMessages = false` |
