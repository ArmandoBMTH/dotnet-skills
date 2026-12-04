# Design patterns with security (OWASP A06 Insecure Design)

How each pattern from the **csharp-design-patterns** skill helps or hurts security, plus
security-specific patterns. Principles: **deny by default**, **fail closed**,
**least privilege**, **defense in depth** and **separation of duties**.

## Contents
- [Patterns and their role in security](#patterns-and-their-role-in-security)
- [Command pipeline order](#command-pipeline-order)
- [Authorization as a decorator](#authorization-as-a-decorator)
- [Fail closed](#fail-closed)
- [Idempotency](#idempotency)
- [Security-specific patterns](#security-specific-patterns)

## Patterns and their role in security

| Pattern | Secure use | Risk if misused |
|---|---|---|
| Decorator / Mediator behaviors | Authorization, validation, auditing and limits that cut across every use case | Wrong order (validating before authorizing leaks information) |
| Repository / Specification | Always filter by tenant/owner; reusable authorization specifications | Exposing `IQueryable` lets callers bypass the filters |
| Adapter (anti-corruption layer) | Validate and normalize third-party responses (API10) before they enter the domain | Propagating external types and data without validation |
| Facade | A single, audited entry point for sensitive operations | A "god" facade with permissions for everything |
| Factory / Abstract Factory | Closed list of creatable types (do not load types by name) | `Activator.CreateInstance` with external text (CWE-470) |
| Builder | Build queries or documents from allowed parts (ordering, columns) | Concatenating received fragments |
| Strategy | **Crypto agility**: a versioned algorithm, migratable without rewriting | Choosing the algorithm based on client input |
| State | Explicit allowed transitions: prevents business logic abuse (paying twice, reopening canceled items) | Changing state through a public setter |
| Result | Business errors without leaking internal details | Messages that reveal the existence of resources or other people's data |
| Options | Security configuration validated at startup (`ValidateOnStart`) | Silent insecure defaults |
| Null Object | Optional dependencies that are **not** security-related (disabled email) | A `NullAuthorizer` that allows everything = fail open |
| Singleton | Stateless, thread-safe services | Storing a user's/tenant's data in a singleton (leakage between users) |
| Cache-aside | Cache keys that include tenant and user | A cache shared across tenants; sensitive data in an unencrypted distributed cache |
| Outbox / Observer | Events without unnecessary sensitive data; idempotent consumers | Events with PII that end up in logs and queues |
| Retry / Circuit breaker | Retry only idempotent operations | Retrying charges without an idempotency key |
| Command | Audit trail of who executed what | Commands that carry implicit permissions |
| Chain of Responsibility | A chain of validations that stops at the first failure | A link that "lets it through" on error |

## Command pipeline order

```
Logging/metrics → Authentication (middleware) → Authorization → Validation → Transaction → Handler → Auditing
```

Authorize **before** validating: a user without permission must not learn which fields are valid or
whether a resource exists.

## Authorization as a decorator

A decorator applied to every handler makes it impossible to forget authorization in a new
use case (deny by default). `ICommand<T>` and `ICommandHandler<,>` are the CQRS abstractions of
`csharp-design-patterns` (also used by `csharp-result-pattern` and `dotnet-input-validation`);
`Result` and `Error.Forbidden` (403) are those of `csharp-result-pattern`:

```csharp
public interface ISecuredRequest
{
    string RequiredPermission { get; }
}

public interface IPermissionChecker
{
    Task<bool> HasPermissionAsync(string permission, CancellationToken cancellationToken);
}

public sealed class AuthorizationCommandDecorator<TCommand, TResponse>(
    ICommandHandler<TCommand, TResponse> inner,
    IPermissionChecker permissions) : ICommandHandler<TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken = default)
    {
        // A command type without a declared permission is a programming error: fail closed with
        // an exception (500), so the gap is found in testing instead of being silently allowed.
        if (command is not ISecuredRequest secured)
        {
            throw new InvalidOperationException($"{typeof(TCommand).Name} does not declare a required permission.");
        }

        // A user without the permission is an expected outcome: 403 through the Result pattern.
        if (!await permissions.HasPermissionAsync(secured.RequiredPermission, cancellationToken))
        {
            return Error.Forbidden("Authorization.Forbidden", "Insufficient permission.");
        }

        return await inner.HandleAsync(command, cancellationToken);
    }
}
```

Register it between validation and logging, so it wraps validation and runs first (the order above).
With Scrutor, the last decorator registered is the outermost:

```csharp
services.Decorate(typeof(ICommandHandler<,>), typeof(ValidationCommandDecorator<,>));
services.Decorate(typeof(ICommandHandler<,>), typeof(AuthorizationCommandDecorator<,>));
services.Decorate(typeof(ICommandHandler<,>), typeof(LoggingCommandDecorator<,>));
// Queries: the same decorator over IQueryHandler<,> (where TQuery : IQuery<TResponse>).
```

Public requests implement `ISecuredRequest` with an explicit permission such as
`"public"`: the decision is written down and reviewable.

## Fail closed

| Situation | Fail open (bad) | Fail closed (good) |
|---|---|---|
| The permission service does not respond | Allow | Deny and log |
| Exception while validating a token | Continue as anonymous with access | 401 |
| Tenant filter without a value | Query without the filter | Error / no rows (RLS) |
| Timeout in a validation regex | Accept the input | Reject |
| Writing the audit record of a critical operation fails | Complete the operation | Roll back |

## Idempotency

Operations with a financial or external effect (charges, shipments, transfers, document issuance):

1. The client sends a unique `Idempotency-Key` per operation.
2. The server stores the key under a unique constraint together with the result.
3. A repeat with the same key returns the stored result without executing again.

This way, retries (from the network, the user or resilience policies) do not duplicate charges.

## Security-specific patterns

| Pattern | Description | In .NET |
|---|---|---|
| Gatekeeper | An exposed component validates and filters before reaching the internal services | API gateway / reverse proxy with authentication and limits |
| Valet Key | Temporary, scoped access to a resource without going through the app | Signed storage URLs with a short expiration |
| Federated Identity | Delegate authentication to an identity provider | OIDC + JWT Bearer |
| Secure Token Service | Centralized issuance of short-lived tokens | Identity provider / OpenIddict (Apache-2.0) |
| Throttling | Limit consumption per client | `AddRateLimiter` |
| Compartmentalization (Bulkhead) | Isolate resources so that one abuse does not bring everything down | Per-endpoint concurrency limits, separate pools |
