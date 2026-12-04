# Logging, alerting and error handling (OWASP A09 and A10)

## Contents
- [Security logging](#security-logging)
- [What never to log](#what-never-to-log)
- [Alerts](#alerts)
- [Handling exceptional conditions](#handling-exceptional-conditions)

## Security logging

Events that must be logged (OWASP Logging Cheat Sheet, ASVS V16):

| Event | Useful data |
|---|---|
| Successful and failed sign-in, account lockout | User (or identifier), IP, result, generic reason |
| Authorization failures (403/404 due to ownership) | User, resource, action |
| Repeated input validation failures | Endpoint, type of failure |
| Changes to credentials, MFA, permissions and roles | Who, to whom, what changed |
| Administrative actions and bulk exports | Who, what, volume |
| Deserialization errors or invalid signatures | Source |
| Rate limits exceeded | Client, endpoint |

- **Structured** logging (templates with parameters, `[LoggerMessage]`): prevents CR/LF
  injection into the logs and makes alerting easier.
- Include the W3C trace context: `TraceId` and `SpanId` in every entry (`ActivityTrackingOptions`), the same trace
  that error responses report in `traceId`. `HttpContext.TraceIdentifier` is a Kestrel request counter, only a fallback
  when there is no activity (`dotnet-opentelemetry`).
- A collector or log backend that is down must not stop console logs: keep stdout as the path that has no network
  dependency (`dotnet-opentelemetry`).
- Logs go to a destination that the application cannot delete or modify.
- A failure of the logging system must not bring the application down, but it must raise an alert.

```csharp
public static partial class SecurityLog
{
    [LoggerMessage(EventId = 4001, Level = LogLevel.Warning, Message = "Failed sign-in for {UserKey} from {RemoteIp}")]
    public static partial void LoginFailed(ILogger logger, string userKey, string? remoteIp);

    [LoggerMessage(EventId = 4003, Level = LogLevel.Warning, Message = "Access denied: {UserId} attempted {Action} on {Resource}")]
    public static partial void AccessDenied(ILogger logger, string? userId, string action, string resource);

    [LoggerMessage(EventId = 4010, Level = LogLevel.Information, Message = "Permission change: {ActorId} assigned {Role} to {TargetId}")]
    public static partial void RoleChanged(ILogger logger, string actorId, string role, string targetId);
}
```

## What never to log

Passwords, access or session tokens, keys, connection strings, webhook secrets,
card numbers, health data and, in general, any personal data that is not essential.

- Log identifiers (user id) instead of personal data (email, name).
- `Microsoft.Extensions.Compliance.Redaction` with `Microsoft.Extensions.Telemetry` (both MIT; `EnableRedaction` and the
  logging generator) lets you classify data and redact it automatically in the logs (`dotnet-opentelemetry`).
- EF Core's `EnableSensitiveDataLogging` only in development.
- `record` types include all their properties in `ToString()`: do not log whole objects
  that contain secrets.

## Alerts

Logging without alerting does not detect attacks (A09). Define alerts for: spikes in failed
sign-ins, mass lockouts, anomalous 401/403 per client, sustained 429s, signature or
deserialization errors, changes to administrative permissions and off-hours access to sensitive data.

## Handling exceptional conditions

A10:2025 (new) covers mishandled errors that leave the system in an insecure state, leak
information or enable denial of service.

**Rules**

1. **Fail closed** on errors in authentication, authorization, validation or encryption
   ([secure-design-patterns.md](secure-design-patterns.md#fail-closed)).
2. **Generic** error responses with Problem Details and a trace identifier; details
   only in the logs.
3. Do not swallow exceptions (`catch { }`): handle the ones you expect, let the rest bubble up.
4. Expected business errors through the Result pattern, not exceptions (the
   `csharp-result-pattern` skill: `Unexpected` responds with a generic 500 and never exposes `exception.Message`).
5. Release resources and roll back transactions (`using`, `await using`, EF transactions).
6. Timeouts and cancellation on all I/O: a slow service must not block threads.

Global handler: `ProblemExceptionHandler` of the `dotnet-problem-details` skill, registered with
`AddStandardProblemDetails()` and `app.UseExceptionHandler()`. It answers a generic 500 problem
with the `traceId`, gives malformed requests (`BadHttpRequestException`) their own status, keeps
the status chosen by `StatusCodeSelector`, never copies the exception into the response and logs
it with the same trace identifier. A client that disconnects is answered 499 by the middleware
itself; an internal timeout is a 500, a dependency outage (timeouts included) a 503 with `Retry-After`
(`dotnet-resilience`, registered before it) and the request timeout middleware a 504.
Since .NET 10 the exception handler middleware does not log exceptions that a handler reports as
handled, so the handler must log them itself.

Never in production: `UseDeveloperExceptionPage`, exception messages or stack traces in the
response, database table/index names, server paths.
