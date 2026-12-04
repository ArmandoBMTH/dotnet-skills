# Problem types

## Contents
- [When a problem needs its own type](#when-a-problem-needs-its-own-type)
- [Designing type URIs](#designing-type-uris)
- [The catalog](#the-catalog)
- [Titles and localization](#titles-and-localization)
- [Documentation pages](#documentation-pages)
- [From Result errors to problem types](#from-result-errors-to-problem-types)
- [Evolving types](#evolving-types)

## When a problem needs its own type

| Situation | Type |
|---|---|
| The status code says everything (404 for an unknown id, 401, 405, 413, 500) | The default (`about:blank` or the RFC link of the status) |
| Clients must react differently to two problems with the same status (two kinds of 409) | A type per problem |
| The problem carries extension members with a defined meaning (a balance, a limit, a list of fields) | A type that documents those members |
| Partners integrate against the error | A type with a documentation page |

Error codes (`errorCodes`) already let clients distinguish problems. A type adds a **stable,
documented identifier**; register types for the codes that clients act on, not for every code.

## Designing type URIs

- An absolute `https` URI under a domain you control, for example
  `https://api.example.com/problems/Order.DuplicateNumber`. The catalog builds it from a
  documentation base and the error code, so code and type stay aligned.
- Never put occurrence data in the type (no ids, no values): the type names a kind of problem.
- Never version the type URI with the API version unless the meaning changes: clients compare it
  as an opaque string.
- The URI should resolve to documentation, but clients must not fetch it automatically. If you
  cannot host documentation, a non-resolvable URI (`tag:example.com,2026:problems/Order.DuplicateNumber`)
  is valid; moving later to an `https` URI is a breaking change.

## The catalog

```csharp
ProblemTypeCatalog problemTypes = new ProblemTypeCatalog(new Uri("https://api.example.com/problems/"))
    .Add("Order.DuplicateNumber", "Duplicate order number", StatusCodes.Status409Conflict)
    .Add("Order.NoLines", "Order without lines", StatusCodes.Status422UnprocessableEntity)
    .Add("Payment.InsufficientFunds", "Insufficient funds", StatusCodes.Status422UnprocessableEntity);

builder.Services.AddStandardProblemDetails(problemTypes);
```

`ProblemDetailsConventions` (run by `CustomizeProblemDetails`) replaces the default `type` and
`title` when the problem has an `errorCodes` extension with a registered code **for the same
status**. It works with `ToHttpResult()` and with `ToActionResult(this)`, which re-runs the
customization after adding the codes (see the MVC section of the pipeline reference). It never replaces a type the endpoint set explicitly. Codes keep their own catalog in
the domain (`OrderErrors` in the `csharp-result-pattern` skill); the problem type catalog only
adds the HTTP identity of the codes that need one.

- The catalog is configured at startup and frozen when registered; adding entries later throws.
- A code registered with one status and returned with another keeps the default type: the
  mismatch is a bug to fix, not a type to guess.
- For validation (400 with several codes), the first registered code wins; usually validation
  keeps the default type and clients read `errors` and `errorCodes`.

## Titles and localization

- The title summarizes the **type**: "Duplicate order number", not "Order 2026-001 already
  exists" (that is `detail`) and not `Order.DuplicateNumber` (that is the code).
- The title is the same for every occurrence. It may be localized by content negotiation
  (`Accept-Language`); localize in `CustomizeProblemDetails` with `IStringLocalizer`, keyed by the
  error code, and send `Content-Language`.
- `detail` is localized the same way; the `type` and `errorCodes` never are.

## Documentation pages

Each registered type deserves a page at its URI with:

1. The title and the status code.
2. When it happens and how the client can fix it or retry.
3. The extension members it carries and their types.
4. An example response.

`ProblemTypeCatalog.Entries` lists every registered type, so the pages (or a single page with one
anchor per type) can be generated from the same source as the API.

## From Result errors to problem types

| `ErrorType` (`csharp-result-pattern`) | Status | Default type | Typical catalog entry |
|---|---|---|---|
| `Validation` | 400 | RFC 9110 §15.5.1 | Rarely; clients use `errors` |
| `Unauthorized` | 401 | RFC 9110 §15.5.2 | No |
| `Forbidden` | 403 | RFC 9110 §15.5.4 | Only if clients must distinguish reasons |
| `NotFound` | 404 | RFC 9110 §15.5.5 | No |
| `Conflict` | 409 | RFC 9110 §15.5.10 | Yes, one per kind of conflict |
| `Failure` | 422 | RFC 4918 §11.2 | Yes, one per business rule clients act on |
| `Unexpected` | 500 | RFC 9110 §15.6.1 | Never: no code or description reaches the client |

## Evolving types

- Adding an extension member to a type is compatible (clients ignore unknown members).
- Changing the meaning of a type, renaming its URI or removing members is breaking: create a new
  type and keep the old one documented while clients migrate.
- Splitting a generic problem into specific types is compatible only if the old code and status
  remain.
