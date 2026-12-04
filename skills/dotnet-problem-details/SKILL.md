---
name: dotnet-problem-details
description: Designs, implements and reviews HTTP error responses as Problem Details (RFC 9457, which obsoletes RFC 7807) in ASP.NET Core 10 - the members type, title, status, detail and instance and their exact semantics, extension members (traceId, errorCodes, errors), problem type catalogs with documented type URIs, the IProblemDetailsService pipeline (AddProblemDetails, CustomizeProblemDetails, UseExceptionHandler with IExceptionHandler, UseStatusCodePages), Minimal APIs and MVC, 401/403/404/405/413/415/429/500 responses, content negotiation, the .NET 10 change that stops logging handled exceptions, OpenAPI documentation, consuming problem details from other APIs with HttpClient, security of error responses and tests. Ships verified reusable code, tests and an audit script. Use whenever an API returns or consumes an error response, or when reviewing error handling, status codes or the shape of error bodies.
when_to_use: Trigger on "Problem Details", "ProblemDetails", "RFC 9457", "RFC 7807", "application/problem+json", "error response", "error format", "AddProblemDetails", "IProblemDetailsService", "CustomizeProblemDetails", "UseExceptionHandler", "IExceptionHandler", "UseStatusCodePages", "TypedResults.Problem", "ValidationProblem", "traceId", "error codes", "problem type", "status code", "429 Retry-After", "global error handler", "read error from API".
argument-hint: "[endpoint, Program.cs, error handler, client or error-format question]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  standards: RFC 9457, RFC 9110
---

# Problem Details (RFC 9457) in ASP.NET Core 10

Goal: every error an API returns, whatever produced it (a `Result` failure, a validation rule,
an exception, the router, authentication, the rate limiter), has the **same** standard shape,
`application/problem+json`, with members that mean exactly what RFC 9457 says, no internal
data, and a trace identifier that links it to the logs.

Arguments received: $ARGUMENTS

## Principles

1. **One format for every error.** Register `AddProblemDetails()` once and let every source write
   through `IProblemDetailsService`; never hand-write error JSON.
2. **Members mean what the RFC says** ([references/rfc9457.md](references/rfc9457.md)):
   - `type`: a stable URI that identifies the problem type (default `about:blank`).
   - `title`: a human-readable summary of the type, the same for every occurrence, never a code.
   - `status`: the same code as the HTTP response.
   - `detail`: helps the client fix this occurrence; never debugging information; clients do not parse it.
   - `instance`: a URI reference to this occurrence.
3. **Machine-readable data goes in extensions.** `errorCodes` for stable codes, `errors` for field
   errors, `traceId` for correlation ([references/extensions.md](references/extensions.md)).
4. **The status code decides first.** Pick the right code and its headers (`Allow`, `Retry-After`,
   `WWW-Authenticate`); the body refines it ([references/status-codes.md](references/status-codes.md)).
5. **Never leak.** No exception messages, stack traces, SQL, paths, server names or other tenants'
   data; the details stay in the logs under the same `traceId`.
6. **Expected failures are not exceptions.** They come from `Result` (the `csharp-result-pattern`
   skill); the exception handler covers only the unexpected and malformed requests.
7. **Consume other APIs' problems defensively.** Check the media type, bound the size, ignore
   unknown members, map them to your own errors and never forward their text to your users.

## Workflow

- [ ] 1. **Pipeline**: `AddStandardProblemDetails(catalog)`, then `UseExceptionHandler()` and
      `UseStatusCodePages()` first in the pipeline ([references/aspnetcore-pipeline.md](references/aspnetcore-pipeline.md)).
- [ ] 2. **Expected failures**: return `Result` and translate once with `ToHttpResult()` /
      `ToActionResult(this)`; they add `errorCodes`.
- [ ] 3. **Problem types**: register in a `ProblemTypeCatalog` the codes that deserve their own
      documented type; the rest keep the default type of their status
      ([references/problem-types.md](references/problem-types.md)).
- [ ] 4. **Special statuses**: 401/403 from authentication, 405 with `Allow`, 429 with `Retry-After`
      (`RateLimiterProblemDetails`), 413/415 from the server.
- [ ] 5. **OpenAPI**: declare every problem response per endpoint ([references/openapi.md](references/openapi.md)).
- [ ] 6. **Clients**: read other APIs' problems with `ReadProblemAsync` ([references/clients.md](references/clients.md)).
- [ ] 7. **Tests**: content type, members, no leakage, one test per status
      ([references/testing.md](references/testing.md)).
- [ ] 8. **Audit**: `bash ${CLAUDE_SKILL_DIR}/scripts/audit-problem-details.sh <path>`.

## Setup

```csharp
ProblemTypeCatalog problemTypes = new ProblemTypeCatalog(new Uri("https://api.example.com/problems/"))
    .Add("Order.DuplicateNumber", "Duplicate order number", StatusCodes.Status409Conflict)
    .Add("Order.NoLines", "Order without lines", StatusCodes.Status422UnprocessableEntity);

builder.Services.AddStandardProblemDetails(problemTypes);
builder.Services.AddRateLimiter(options => options.OnRejected = RateLimiterProblemDetails.OnRejectedAsync);

WebApplication app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
```

What that gives, verified with SDK 10.0.404 (Production environment):

```json
// 409 from Result: Error.Conflict("Order.DuplicateNumber", ...) translated with ToHttpResult().
{
  "type": "https://api.example.com/problems/Order.DuplicateNumber",
  "title": "Duplicate order number",
  "status": 409,
  "detail": "An order with that number already exists.",
  "instance": "/api/orders",
  "errorCodes": ["Order.DuplicateNumber"],
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}

// 500 from an unhandled exception: no message, no stack trace; the exception is logged with the same trace id.
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.6.1",
  "title": "An error occurred while processing your request.",
  "status": 500,
  "instance": "/api/orders",
  "traceId": "00-..."
}
```

## Where each error response comes from

| Source | Status | Who writes the problem |
|---|---|---|
| `Result` failure | 400, 401, 403, 404, 409, 422, 500 | `ToHttpResult()` / `ToActionResult(this)` of `csharp-result-pattern` |
| Validation (FluentValidation filter, `Result` validation errors) | 400 | `ValidationEndpointFilter<T>` (`dotnet-input-validation`), `ToHttpResult()`: JSON-path keys and `errorCodes` |
| Built-in validation (`AddValidation()`, `[ApiController]` model state) | 400 | ASP.NET Core: CLR-name keys (`Child.Email`) and no `errorCodes`; see `dotnet-input-validation` |
| Unhandled exception | 500 | `ProblemExceptionHandler` |
| Dependency unavailable (open circuit, timeouts, retries exhausted) | 503 + `Retry-After` | A specific `IExceptionHandler` registered before `AddStandardProblemDetails` (`dotnet-resilience`) |
| Malformed request (`BadHttpRequestException`) | 400, 413, 415... | Minimal APIs, or `ProblemExceptionHandler` when it is thrown |
| Unknown route, wrong method, missing body handling | 404, 405, 415 | `UseStatusCodePages()` |
| Authentication and authorization | 401, 403 | `UseStatusCodePages()` (the handler sets only the status and headers) |
| Rate limiter | 429 | `RateLimiterProblemDetails.OnRejectedAsync` |

## What not to do

- `title` with an error code, or with occurrence data ("Order 42 not found"): the title describes the
  type; the code goes in `errorCodes`, the occurrence in `detail`.
- `detail = exception.Message`, an `exception` or `stackTrace` extension, or the developer exception page
  outside Development.
- `instance = $"{Request.Method} {Request.Path}"`: `"POST /orders"` is not a URI reference.
- Error bodies that are not problem details: `Results.BadRequest("text")`, `new { error = "..." }`,
  writing text to the response in a middleware.
- An `IExceptionHandler` that returns `true` without logging: since .NET 10 the middleware no longer
  logs handled exceptions (verified).
- Turning business exceptions into 4xx in the global handler: expected failures are `Result` values.
- Showing another API's `detail` or `title` to your users, or parsing `detail`.
- `Hellang.Middleware.ProblemDetails`: replaced by the built-in services since .NET 7; its last
  version (2022) targets up to `net6.0`.

## Related skills

- `csharp-result-pattern`: `Error`, `ErrorType` → status, `ToHttpResult`, `ToActionResult`, `errorCodes`.
- `dotnet-input-validation`: validation responses, field paths in `errors`, strict JSON.
- `dotnet-owasp-security`: A10 exceptional conditions, logging, security headers, rate limiting.
- `csharp-coding-standards`: conventions of every file in `assets/code`.
- `dotnet-opentelemetry`: the trace id inside `traceId`, correlated with every log and span of the request.
- `dotnet-server-sent-events`: errors before a stream starts; browser stream clients do not accept problem+json.
- `dotnet-auth0`: 401 and 403 from access token validation and permissions (with `WWW-Authenticate`); with DPoP
  enabled, a missing token or a proof for another request answers 400.
- `dotnet-resilience`: 503 with `Retry-After` when a dependency is unavailable (open circuit, timeouts, retries
  exhausted); `Retry-After` of dependencies honored by the outbound pipeline.
- `dotnet-redis-patterns`: 409 and 422 for resource claims and idempotency conflicts.
- `entity-framework-core`: unique and concurrency violations that become 409.
- `csharp-design-patterns`: the decorators and handlers whose failures reach this pipeline.
- `dotnet-testing`: asserting status, `type` and `errorCodes` of error responses.
- `dotnet-clean-architecture`: the presentation building block that holds this kit and the endpoints that answer with it.

## References

- [references/rfc9457.md](references/rfc9457.md) — the standard: members, type URIs, extensions, multiple problems, media types, security.
- [references/aspnetcore-pipeline.md](references/aspnetcore-pipeline.md) — services, middleware order, exception handler, status code pages, MVC, negotiation, verified behavior.
- [references/problem-types.md](references/problem-types.md) — designing type URIs, the catalog, titles, localization, documentation pages.
- [references/extensions.md](references/extensions.md) — `traceId`, `errorCodes`, `errors`, naming rules, what never to include.
- [references/status-codes.md](references/status-codes.md) — choosing the status code and its required headers.
- [references/clients.md](references/clients.md) — reading problems from other APIs and mapping them to your errors.
- [references/openapi.md](references/openapi.md) — documenting problem responses.
- [references/testing.md](references/testing.md) — asserting problem responses.
- [references/libraries.md](references/libraries.md) — built-in APIs and packages (verified licenses).
- [references/sources.md](references/sources.md) — standards and documentation consulted, facts verified by running code.

## Scripts and assets

- `bash ${CLAUDE_SKILL_DIR}/scripts/audit-problem-details.sh [path ...] [--strict]` — heuristic audit (PD001-PD010).
- `bash ${CLAUDE_SKILL_DIR}/scripts/install-problem-details.sh <destination> <namespace> [--server] [--client] [--tests] [--force]` —
  copies the reusable code.
- [assets/code](assets/code) — `ProblemType`, `ProblemTypeCatalog`, `ProblemDetailsConventions`, `AddStandardProblemDetails`,
  `ProblemExceptionHandler`, `RateLimiterProblemDetails`, and the client reader in `Client/`.
- [assets/tests](assets/tests) — xUnit v3 tests of the pipeline, the catalog and the client reader.
