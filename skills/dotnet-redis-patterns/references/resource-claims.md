# Resource claims: one user works on a record at a time

A claim ("checked out", "being edited by") tells other users that someone is working on a record
and until when. It is coordination for people, measured in minutes; the database still decides
which write wins.

## Contents
- [Claim, lock and concurrency token](#claim-lock-and-concurrency-token)
- [Flow](#flow)
- [API](#api)
- [The database as arbiter](#the-database-as-arbiter)
- [Durations and heartbeats](#durations-and-heartbeats)
- [Privacy and administration](#privacy-and-administration)

## Claim, lock and concurrency token

| Mechanism | Holder | Duration | Purpose |
|---|---|---|---|
| Distributed lock | A process | Seconds, renewed | Avoid duplicate processing |
| **Resource claim** | A user | Minutes, renewed by heartbeat | Tell other users the record is taken |
| Concurrency token (`rowversion`, `xmin`) | Nobody | One write | Reject a write based on an old version |

Use the claim for the user experience and the concurrency token for correctness. A claim can
expire while the user is still typing (a closed laptop, a lost connection); the concurrency token
still rejects a save based on data that changed meanwhile.

## Flow

```text
User A opens order 42      → ClaimAsync(order, 42, A, 5 min)   → claim granted, edit form enabled
User B opens order 42      → ClaimAsync(order, 42, B, 5 min)   → 409 Claim.HeldByAnother (holder A, until 10:35)
                                                                → read-only view: "Being edited by Ana until 10:35"
A's form, every minute     → RenewAsync(order, 42, A, 5 min)   → extended
A saves                    → UPDATE ... WHERE Id = 42 AND Version = @version   (database decides)
A closes the form          → ReleaseAsync(order, 42, A)        → claim removed, B can claim
A's laptop sleeps          → no heartbeat → claim expires after 5 min → B can claim
```

## API

`RedisResourceClaims` (in `assets/code/Claims`), each operation one atomic Lua script (covered by
the integration tests):

| Method | Result |
|---|---|
| `ClaimAsync(type, id, ownerId, duration)` | The claim, or `Claim.HeldByAnother` (409) with `holderId` and `expiresAt` in the error metadata; claiming again as the same owner renews |
| `RenewAsync(type, id, ownerId, duration)` | The renewed claim, or `Claim.NotHeld` when it expired or someone else holds it |
| `ReleaseAsync(type, id, ownerId)` | Success, or `Claim.NotHeld`; another user's release never removes the claim |
| `GetAsync(type, id)` | The current claim or `null`, to show who holds it |
| `ForceReleaseAsync(type, id)` | Administrative removal; audit every use |

```csharp
app.MapPost("/api/orders/{orderId}/claim", async Task<Results<Ok<ResourceClaim>, ValidationProblem, ProblemHttpResult>> (
        Guid orderId, ClaimsPrincipal user, RedisResourceClaims claims, CancellationToken cancellationToken) =>
    (await claims.ClaimAsync("order", orderId.ToString("N"), (user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier))!, TimeSpan.FromMinutes(5), cancellationToken)).ToHttpResult());
```

The holder is the user id: `sub` when inbound claim mapping is off (`dotnet-auth0`), `ClaimTypes.NameIdentifier`
with ASP.NET Core's default mapping.

The 409 response is a problem details with `errorCodes: ["Claim.HeldByAnother"]` (the
`dotnet-problem-details` skill); add the holder's display name and the expiry as problem extensions
in the endpoint if the UI needs them.

## The database as arbiter

```csharp
public async Task<Result> SaveAsync(Guid orderId, OrderChanges changes, string userId, CancellationToken cancellationToken)
{
    // Courtesy check: a user without the claim gets a clear message instead of overwriting someone else's work.
    ResourceClaim? claim = await claims.GetAsync("order", orderId.ToString("N"), cancellationToken);
    if (claim is not null && claim.OwnerId != userId)
    {
        return ClaimErrors.HeldByAnother(claim.OwnerId, claim.ExpiresAt);
    }

    // Correctness: the concurrency token rejects a save based on an old version, claim or no claim.
    int updated = await dbContext.Orders
        .Where(order => order.Id == orderId && order.Version == changes.Version)
        .ExecuteUpdateAsync(setters => setters.SetProperty(order => order.Notes, changes.Notes), cancellationToken);
    return updated == 1 ? Result.Success() : OrderErrors.ConcurrencyConflict;
}
```

- The claim check and the `UPDATE` are not atomic together; that is fine because the concurrency
  token is the guarantee.
- When the claim must be enforced by the database too (regulated records), store
  `ClaimedBy`/`ClaimedUntil` columns and include them in the `WHERE` of the save.

## Durations and heartbeats

| Setting | Guidance |
|---|---|
| Claim duration | 2 to 15 minutes: long enough for a heartbeat to be missed once, short enough that an abandoned claim frees itself |
| Heartbeat | About a third of the duration, while the form is open and the user is active |
| Release | On save, cancel and page unload (best effort; expiry covers the rest) |
| Expired claim on save | The save still works if the concurrency token matches; otherwise 409 and reload |

## Privacy and administration

- `OwnerId` is an opaque identifier; translate it to a display name only for users allowed to see
  who is working on the record.
- `ForceReleaseAsync` belongs to an administrative endpoint with its own authorization and an audit
  log entry (who removed whose claim).
- Claims are not authorization: a user who may not edit the record gets 403 before any claim.
