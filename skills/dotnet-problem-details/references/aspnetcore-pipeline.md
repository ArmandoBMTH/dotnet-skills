# The Problem Details pipeline in ASP.NET Core 10

## Contents
- [Services and middleware](#services-and-middleware)
- [IProblemDetailsService and CustomizeProblemDetails](#iproblemdetailsservice-and-customizeproblemdetails)
- [Exceptions: UseExceptionHandler and IExceptionHandler](#exceptions-useexceptionhandler-and-iexceptionhandler)
- [Responses without a body: UseStatusCodePages](#responses-without-a-body-usestatuscodepages)
- [Minimal APIs](#minimal-apis)
- [MVC controllers](#mvc-controllers)
- [Authentication, authorization and rate limiting](#authentication-authorization-and-rate-limiting)
- [Content negotiation](#content-negotiation)
- [Development and production](#development-and-production)
- [Verified behavior](#verified-behavior)

## Services and middleware

```csharp
builder.Services.AddStandardProblemDetails(problemTypes);

WebApplication app = builder.Build();

// First: they must wrap everything that can fail or answer without a body.
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
```

`AddStandardProblemDetails` (in `assets/code`) calls `AddProblemDetails` with the conventions of
[problem-types.md](problem-types.md) and registers `ProblemExceptionHandler`. Without the asset:

```csharp
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    // The full request path: a relative URI reference, which RFC 9457 permits (it recommends absolute URIs).
    context.ProblemDetails.Instance ??= (context.HttpContext.Request.PathBase + context.HttpContext.Request.Path).ToUriComponent();
});
builder.Services.AddExceptionHandler<ProblemExceptionHandler>();
```

- `UseExceptionHandler()` without arguments requires `AddProblemDetails()` (or an
  `ExceptionHandlingPath` / `ExceptionHandler` option); otherwise the application fails at startup
  with `InvalidOperationException`, even when an `IExceptionHandler` is registered (verified).
- `CustomizeProblemDetails` is one delegate: a second assignment replaces the first. Configure it
  in one place.
- The `dotnet-owasp-security` baseline already calls `AddProblemDetails()`,
  `UseExceptionHandler()` (in every environment) and `UseStatusCodePages()`; add the conventions,
  do not register the middleware twice.

## IProblemDetailsService and CustomizeProblemDetails

Every built-in source (`TypedResults.Problem`, `ValidationProblem`, the exception handler, status
code pages, `[ApiController]`) writes through `IProblemDetailsService`, which:

1. fills the defaults of the status code (`type`, `title`) and the `traceId` extension;
2. runs `CustomizeProblemDetails`;
3. writes `application/problem+json` **if the client accepts JSON** (see
   [Content negotiation](#content-negotiation)).

Write your own problems the same way, never with `WriteAsJsonAsync`:

```csharp
httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
httpContext.Response.Headers.RetryAfter = "30";
await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
{
    HttpContext = httpContext,
    ProblemDetails = { Status = StatusCodes.Status503ServiceUnavailable, Detail = "The service is under maintenance." },
});
```

Use `CustomizeProblemDetails` for conventions that apply to every problem (`instance`, catalog
types, localized titles), not for per-endpoint data.

## Exceptions: UseExceptionHandler and IExceptionHandler

`ProblemExceptionHandler` (in `assets/code`) is the catch-all global handler: it handles every exception, and
`IExceptionHandler`s run in registration order, so a handler for specific exceptions (the `dotnet-resilience`
`DependencyUnavailableExceptionHandler`, 503 with `Retry-After`) is registered **before** `AddStandardProblemDetails`:

| Exception | Response | Log |
|---|---|---|
| `BadHttpRequestException` (Minimal APIs with `ThrowOnBadRequest`, typically in Development; MVC bodies over `MaxRequestBodySize`, also in Production) | Its `StatusCode` (400, 413, 415...), default title | Information |
| An exception mapped by `ExceptionHandlerOptions.StatusCodeSelector` | The selected status (the middleware sets it before calling the handler) | Error, with the exception |
| Anything else | 500, default title, no detail | Error, with the exception |

A request the client aborted never reaches the handler: the middleware answers 499 itself and logs
it at debug level (verified).

- **.NET 10 change (verified):** when an `IExceptionHandler` returns `true`, the middleware no
  longer logs the exception or records its diagnostics. The handler must log it, as
  `ProblemExceptionHandler` does, with the same trace identifier the response carries.
  `ExceptionHandlerOptions.SuppressDiagnosticsCallback = _ => false` restores the old logging; use
  one of the two, not both, or every exception is logged twice.
- The handler does not pass the exception to `ProblemDetailsContext`: no customization can copy its
  message into the response.
- Do not map business exceptions to 4xx here. If a failure is expected, it is a `Result`
  (`csharp-result-pattern`). `ExceptionHandlerOptions.StatusCodeSelector` exists for exceptions of
  libraries you cannot change (a gateway timeout as 504); `ProblemExceptionHandler` keeps the status
  it selects. Keep the list short and document it.
- A cancellation that is **not** from the client (an internal timeout of this service's own code) is a 500: it is a
  failure of the server, not of the request. Two timeouts have their own status: a dependency that timed out after
  its resilience pipeline is a 503 with `Retry-After` (registered before this handler, `dotnet-resilience`), and the
  request timeout middleware answers 504.

## Responses without a body: UseStatusCodePages

`UseStatusCodePages()` gives a problem body to any 400-599 response that has none: unknown routes
(404), wrong methods (405, with the `Allow` header kept), unsupported media types (415), bodies over
the limit (413), authentication challenges (401) and forbidden requests (403). Endpoints that
return `Results.NotFound()` or `NotFound()` without a body also get one.

## Minimal APIs

- Return typed unions so that OpenAPI and the compiler know the outcomes:
  `Task<Results<Ok<OrderDto>, ValidationProblem, ProblemHttpResult>>` built with `ToHttpResult()`.
- `TypedResults.Problem(detail:, statusCode:, extensions:)` without a title takes the default title
  of the status. Never pass the error code as the title.
- `TypedResults.ValidationProblem(errors)` produces a 400 with the `errors` object.
- Malformed JSON, a wrong content type or a body over the limit are answered by the framework
  (400, 415, 413); in Production they arrive at status code pages, not at the exception handler.

## MVC controllers

- `[ApiController]` turns `NotFound()`, `Conflict()`, `BadRequest()` without a body and an invalid
  `ModelState` into problem details through `ProblemDetailsFactory`.
- `ApiBehaviorOptions.ClientErrorMapping[status]` sets the `type` (`Link`) and `title` of those
  automatic responses; leave the defaults unless your catalog defines types for bare status codes.
- Translate `Result` with `ToActionResult(this)`. It builds the problem with `ProblemDetailsFactory`,
  adds `errorCodes` and runs `CustomizeProblemDetails` once more, because the factory customizes
  before the extension exists; the catalog then applies exactly as in Minimal APIs (verified). Keep
  customizations idempotent.
- Do not return Minimal API `IResult` problems (`TypedResults.ValidationProblem`) from an
  `[ApiController]`: for those endpoints `IProblemDetailsService` uses MVC's writer, which rebuilds
  the problem with `ProblemDetailsFactory`, runs the customization **before** copying the
  extensions and drops the validation `errors` (verified).
- With XML formatters (`AddXmlSerializerFormatters`), MVC can answer `application/problem+xml`;
  Minimal APIs and `IProblemDetailsService` write JSON only.

## Authentication, authorization and rate limiting

- Authentication handlers set 401 (with `WWW-Authenticate`) or 403 and write no body; status code
  pages adds the problem. In .NET 10, cookie authentication answers 401/403 instead of redirecting
  for endpoints recognized as API endpoints.
- Use the same generic problem for "not authenticated" whatever the reason (expired, invalid,
  missing token): details help attackers.
- A resource of another tenant or user is a 404, not a 403 (`dotnet-owasp-security`).
- The rate limiter answers `RejectionStatusCode`, which is **503** by default, with no body and no
  `Retry-After`; set it to 429 (the `dotnet-owasp-security` baseline does). With status code pages
  and 429, the body is a problem **without `type`**, because ASP.NET Core has no default type for
  429. Assign `RateLimiterProblemDetails.OnRejectedAsync` to `RateLimiterOptions.OnRejected`: it
  answers 429 with the RFC 6585 type and adds `Retry-After` when the limiter can estimate it (the
  concurrency limiter cannot).

## Content negotiation

- The default writer only writes when the request accepts JSON: no `Accept` header, `*/*`,
  `application/json` or `application/problem+json`.
- With `Accept: text/html` only, `TryWriteAsync` returns `false`; status code pages then writes a
  `text/plain` line ("Status Code: 404; Not Found"), and the exception handler leaves the body empty.
- Server-sent event streams: a browser `EventSource` sends `Accept: text/event-stream`, so errors before the stream
  (400, 401, 429) carry no negotiated problem body and the client acts on the status code (`dotnet-server-sent-events`).
- `TypedResults.Problem` (and therefore `ToHttpResult()`) falls back to writing JSON itself in that
  case, **without** the customization and without `traceId` (verified): the catalog `type`,
  `title` and `instance` disappear, so the same failure has a different `type` depending on the
  `Accept` header. RFC 9457 allows sending `application/problem+json` even when the client did not
  list it; if your API has such clients, register an `IProblemDetailsWriter` that always writes
  JSON. Otherwise document that problem details are served to clients that accept JSON.

## Development and production

- Production: the 500 problem has the default title and `traceId`, nothing else (verified).
- Development: when the pipeline calls `UseExceptionHandler()`, the response is the same generic
  problem. The developer exception page (added automatically in Development when the application
  does not call `UseExceptionHandler`) shows the exception: never enable it in other environments.
- Do not add the exception to the problem "only in Development" through an extension: the
  environment is a configuration value, and a misconfiguration leaks everything.

## Verified behavior

Checked with SDK 10.0.404 and runtime 10.0.x, `AddProblemDetails()`, `UseExceptionHandler()`,
`UseStatusCodePages()`, Production environment:

| Request | Status | Body |
|---|---|---|
| Unhandled exception | 500 | Default type and title, `traceId`; no message |
| `TypedResults.Problem(statusCode: 409, detail: ...)` | 409 | `type` RFC 9110 §15.5.10, `title` "Conflict", `detail` |
| Unknown route | 404 | Problem; `Accept: text/html` → `text/plain` line |
| Wrong method | 405 | Problem, `Allow` header kept |
| Endpoint with `RequireAuthorization()`, no credentials | 401 | Problem |
| Malformed JSON / `text/plain` body / body over `MaxRequestBodySize` | 400 / 415 / 413 | Problem without field details |
| Rate limiter rejection with default options | 503 | Problem through status code pages; default `RejectionStatusCode` |
| Rate limiter rejection with `RejectionStatusCode = 429` | 429 | Problem without `type` and without `Retry-After`; with `RateLimiterProblemDetails`, both present |
| Client aborts the request while the endpoint runs | 499 | No body; the middleware handles it before any `IExceptionHandler` |
| `ToActionResult(this)` failure with a registered code | 409 | Same `type`, `title`, `errorCodes` and `errors` as `ToHttpResult()` |
| `[ApiController]` `NotFound()` | 404 | Problem through `ProblemDetailsFactory` |
| `OperationCanceledException` thrown by the endpoint (client still connected) | 500 | Generic problem |
| `IExceptionHandler` returning `true` | — | Exception not logged by the middleware |
| `CustomizeProblemDetails` | — | Applied to validation, `TypedResults.Problem`, status code pages and exception handler problems |
| Default types | — | RFC 9110 links for 400, 401, 403-417, 421, 426 and 500-505; RFC 4918 for 422; none for the other codes (402, 418, 423-425, 428, 429, 431, 451, 506 and above) |
