# Sources

Standards and documentation consulted (December 2026), plus the behavior verified by building and
running code with the .NET 10 SDK (10.0.404).

## Standards

- [RFC 9457: Problem Details for HTTP APIs](https://www.rfc-editor.org/rfc/rfc9457.html) — members, type URIs, extensions, multiple problems, registry, security; obsoletes RFC 7807.
- [IANA HTTP Problem Types registry](https://www.iana.org/assignments/http-problem-types/http-problem-types.xhtml) — registered types and registration policy.
- [RFC 9110: HTTP Semantics](https://www.rfc-editor.org/rfc/rfc9110.html) — status codes, `Allow`, `Retry-After`, `WWW-Authenticate`.
- [RFC 6585: Additional HTTP Status Codes](https://www.rfc-editor.org/rfc/rfc6585.html) — 428, 429, 431, 511.
- [RFC 6901: JSON Pointer](https://www.rfc-editor.org/rfc/rfc6901.html), [RFC 4151: the tag URI scheme](https://www.rfc-editor.org/rfc/rfc4151.html), [W3C Trace Context](https://www.w3.org/TR/trace-context/).

## Microsoft

- [Handle errors in ASP.NET Core APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-10.0) — `AddProblemDetails`, `IProblemDetailsService`, `CustomizeProblemDetails`.
- [Handle errors in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling?view=aspnetcore-10.0) — `UseExceptionHandler`, `IExceptionHandler`, status code pages.
- [What's new in ASP.NET Core in .NET 10](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0) — diagnostics of handled exceptions, 401/403 for API endpoints with cookie authentication.
- [Rate limiting middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0) — `OnRejected`, `RejectionStatusCode`, `MetadataName.RetryAfter`.
- [Generate OpenAPI documents](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0) — `ProducesProblem`, document transformers.

## OWASP

- [OWASP Top 10:2025 A10 Mishandling of Exceptional Conditions](https://owasp.org/Top10/2025/) and [Error Handling Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Error_Handling_Cheat_Sheet.html).
- [OWASP API Security Top 10 2023, API10 Unsafe Consumption of APIs](https://owasp.org/API-Security/editions/2023/en/0x11-t10/).

## Verified by building and running

| Fact | Where it is used |
|---|---|
| Default 500 problem: default title, `traceId`, no exception text, in Production and in Development with `UseExceptionHandler()` | [aspnetcore-pipeline.md](aspnetcore-pipeline.md#verified-behavior) |
| Status code pages writes problems for 401, 404, 405 (keeps `Allow`), 413, 415, 429 | [aspnetcore-pipeline.md](aspnetcore-pipeline.md#verified-behavior) |
| The rate limiter answers 503 by default; with 429 the problem has no `type` and no `Retry-After` unless `OnRejected` writes them | [aspnetcore-pipeline.md](aspnetcore-pipeline.md#authentication-authorization-and-rate-limiting) |
| `Accept: text/html` → `TryWriteAsync` returns `false`; status code pages writes `text/plain`; `TypedResults.Problem` writes JSON without customization or `traceId` | [aspnetcore-pipeline.md](aspnetcore-pipeline.md#content-negotiation) |
| .NET 10: a handler that returns `true` suppresses the middleware's exception log; `SuppressDiagnosticsCallback = _ => false` restores it | [aspnetcore-pipeline.md](aspnetcore-pipeline.md#exceptions-useexceptionhandler-and-iexceptionhandler) |
| Default types and titles per status (RFC 9110 links for most codes, RFC 4918 for 422, none for 402, 418, 423-425, 428, 429, 431, 451 and 506+; 500 title "An error occurred while processing your request.") | [rfc9457.md](rfc9457.md#aspnet-core-shapes-versus-the-rfc) |
| `CustomizeProblemDetails` applies to validation, `TypedResults.Problem`, status code pages and the exception handler; `instance` from `PathBase + Path` is escaped | [aspnetcore-pipeline.md](aspnetcore-pipeline.md#iproblemdetailsservice-and-customizeproblemdetails) |
| MVC's problem writer for `[ApiController]` endpoints rebuilds the problem, customizes before copying extensions and drops `errors`; `ToActionResult` re-runs the customization so the catalog applies | [aspnetcore-pipeline.md](aspnetcore-pipeline.md#mvc-controllers) |
| `StatusCodeSelector` sets the status before the handler runs; client aborts are answered 499 by the middleware | [aspnetcore-pipeline.md](aspnetcore-pipeline.md#exceptions-useexceptionhandler-and-iexceptionhandler) |
| Every class in `assets/code` builds with the analyzers of `csharp-coding-standards` and warnings as errors; every test in `assets/tests` passes | [SKILL.md](../SKILL.md) |
