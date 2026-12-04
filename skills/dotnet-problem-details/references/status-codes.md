# Choosing the status code

The status code is what generic HTTP software (proxies, retries, monitoring) understands; choose it
first, then let the problem refine it. RFC 9110 defines the codes unless stated otherwise.

## Contents
- [Client errors](#client-errors)
- [Server errors](#server-errors)
- [Frequent decisions](#frequent-decisions)
- [Headers that go with the status](#headers-that-go-with-the-status)

## Client errors

| Status | Use | Problem |
|---|---|---|
| 400 Bad Request | Malformed request or invalid input (validation) | `ValidationProblem` with `errors` and `errorCodes` |
| 401 Unauthorized | Missing or invalid credentials | Generic; `WWW-Authenticate` header |
| 403 Forbidden | Authenticated but not allowed | Generic; no hint about what would be allowed |
| 404 Not Found | Unknown resource, or a resource the caller must not know exists | Default type; same body whatever the reason |
| 405 Method Not Allowed | Method not supported by the route | `Allow` header |
| 406 Not Acceptable | No representation matches `Accept` | Rare in JSON APIs |
| 409 Conflict | The request conflicts with the current state (duplicate, concurrency, invalid transition) | Catalog type per kind of conflict |
| 410 Gone | The resource existed and was removed for good | Default type |
| 412 Precondition Failed | `If-Match` / `If-Unmodified-Since` failed (optimistic concurrency with ETags) | Default type |
| 413 Content Too Large | Body over the limit | Default type, from the server |
| 415 Unsupported Media Type | Wrong `Content-Type` | Default type, from the server |
| 422 Unprocessable Content | Valid input that breaks a business rule | Catalog type per rule (`ErrorType.Failure`) |
| 428 Precondition Required (RFC 6585) | The API requires `If-Match` and it is missing | Explicit type |
| 429 Too Many Requests (RFC 6585) | Rate limit | `RateLimiterProblemDetails`, `Retry-After` |

## Server errors

| Status | Use | Problem |
|---|---|---|
| 500 Internal Server Error | Unexpected failure | Generic, `traceId` only |
| 501 Not Implemented | Method not implemented at all | Default type |
| 502 Bad Gateway / 504 Gateway Timeout | A dependency answered badly / too late, when the API is a gateway | Generic; no dependency names |
| 503 Service Unavailable | Temporary overload or maintenance | `Retry-After` when known |

A dependency that is unavailable inside a normal endpoint (open circuit, timeouts, retries exhausted) is a 503 with
`Retry-After` (`dotnet-resilience`), or a `Result` the caller can degrade from; not a 502: 502/504 describe proxies and
gateways. A 500 is for bugs, including a dependency rejecting a request this API built wrongly.

## Frequent decisions

| Question | Answer |
|---|---|
| Validation: 400 or 422? | 400 for invalid input (the ASP.NET Core and `csharp-result-pattern` convention); 422 for business rules on valid input. Keep the split across the API |
| Another tenant's resource: 403 or 404? | 404: a 403 confirms that it exists |
| Duplicate on create: 409 or 422? | 409: it conflicts with existing state |
| Optimistic concurrency: 409 or 412? | 412 when the client sent `If-Match`; 409 when the conflict is detected by a version in the body |
| Business rule failed: 400 or 422? | 422 (`ErrorType.Failure`) |
| Problem details on 2xx/3xx? | No: problem details describe errors |

## Headers that go with the status

| Status | Header | Notes |
|---|---|---|
| 401 | `WWW-Authenticate` | Written by the authentication handler (for example `Bearer`) |
| 405 | `Allow` | Written by routing; status code pages keeps it |
| 429, 503 | `Retry-After` | Seconds or an HTTP date; `RateLimiterProblemDetails` sets it from the rate limiter lease |
| Problems that create or point to a resource | `Location` | Only when it helps the client (for example the existing resource in a duplicate) |
| Every problem | `Content-Type: application/problem+json` | Set by `IProblemDetailsService` |
| Localized titles | `Content-Language` | When the title or detail is localized |
