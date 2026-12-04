# Extension members

## Contents
- [Standard extensions of this API](#standard-extensions-of-this-api)
- [traceId](#traceid)
- [errorCodes](#errorcodes)
- [errors](#errors)
- [Problem-specific extensions](#problem-specific-extensions)
- [Naming rules](#naming-rules)
- [What never goes in a problem](#what-never-goes-in-a-problem)

## Standard extensions of this API

| Member | Type | Present in | Producer |
|---|---|---|---|
| `traceId` | string | Every problem | ASP.NET Core (`IProblemDetailsService`) |
| `errorCodes` | array of strings | Every problem from a `Result` failure, except 500; **not** in the 400s of the built-in validation (`AddValidation()`, `[ApiController]`) | `ToHttpResult()`, `ToActionResult(this)`, `ValidationEndpointFilter<T>` |
| `errors` | object: property path → array of messages | 400 validation problems | `ValidationProblem` / `ValidationProblemDetails` |

Keep the set small and identical across the API; document it once.

## traceId

- The W3C trace context identifier of the request (`Activity.Current?.Id`) or, without an active
  activity, `HttpContext.TraceIdentifier`. ASP.NET Core adds it; do not add it again.
- Log with the same value (`ProblemExceptionHandler` does): support staff find the exception from
  the identifier the client reports. Its second part is the 32-character trace id that every log line and span of the
  request carries (`dotnet-opentelemetry`).
- It reveals nothing about the server and is safe to show to users ("Reference:
  00-4bf9...").

## errorCodes

- The stable codes of the `Error` values (`Order.DuplicateNumber`, `Format.Email`), in the order the
  errors were produced. Clients switch on them; they never change for a given problem.
- An array even for one code, so that validation (many codes) and business failures (one code)
  have the same shape.
- A 500 never carries codes: unexpected errors expose nothing.
- The catalog uses them to choose the problem `type` (see [problem-types.md](problem-types.md)).

## errors

- The ASP.NET Core validation shape: keys are the JSON paths of the invalid fields
  (`lines[0].quantity`, the conversion of the `dotnet-input-validation` skill), values are
  human-readable messages. The built-in validation of .NET 10 (`AddValidation()`) uses CLR names
  instead (`Child.Email`); choose one mechanism per API.
- An empty key holds errors about the whole input.
- RFC 9457's example uses another shape (an array of `{ detail, pointer }` with JSON Pointers).
  Both are valid extensions; ASP.NET Core clients, OpenAPI tooling and the form helpers of the
  `dotnet-input-validation` skill expect the object shape, so keep it and document it.

## Problem-specific extensions

A problem type may define its own members; document them on the type's page.

```csharp
private static readonly string[] s_insufficientFundsCodes = ["Payment.InsufficientFunds"];

// 422 Payment.InsufficientFunds: the client needs the numbers to show a useful message.
return TypedResults.Problem(
    detail: "The balance is lower than the amount.",
    statusCode: StatusCodes.Status422UnprocessableEntity,
    extensions: new Dictionary<string, object?>
    {
        ["errorCodes"] = s_insufficientFundsCodes,
        ["balance"] = 30.00m,
        ["currency"] = "EUR",
    });
```

- Values are data for the client that made the request, about its own resources.
- With `Result`, add them as `Error` metadata and map them explicitly in the endpoint; the generic
  translation does not copy metadata into the response.

## Naming rules

- camelCase, starting with a letter, letters and digits only, at least three characters
  (RFC 9457 recommends letters, digits and underscore, three or more characters, for XML
  compatibility).
- Do not reuse the standard member names (`type`, `title`, `status`, `detail`, `instance`) for
  other data.
- Clients must ignore members they do not know; never require clients to understand a new member
  to keep working.

## What never goes in a problem

| Data | Why |
|---|---|
| Exception message, type, stack trace, inner exceptions | Implementation details (RFC 9457 §5, OWASP A10) |
| SQL, table, index or constraint names | Schema disclosure |
| File paths, host names, internal URLs, configuration values | Infrastructure disclosure |
| The rejected input value | Reflected content (XSS in clients that render it), personal data in logs |
| Other users' or tenants' data, or whether they exist | Enumeration and privacy |
| Secrets, tokens, connection strings | Credentials |
