---
name: dotnet-input-validation
description: Designs, implements and reviews input validation in C# 14 / .NET 10 at every trust boundary - HTTP requests (Minimal APIs with the built-in .NET 10 validation, MVC, route/query/header/body, strict JSON, limits), UI input (Blazor forms, MVC and Razor Pages, MVVM desktop and mobile apps, mapping server errors back to fields), event and message consumers (envelope checks, strict deserialization, schema versions, dead-lettering, webhooks) and caching (safe cache keys, what may be cached, values read back from a distributed cache, output-cache vary rules). Uses only free permissive libraries (DataAnnotations, Microsoft.Extensions.Validation, FluentValidation under Apache-2.0, CommunityToolkit.Mvvm, NJsonSchema) and reports every failure as Error.Validation with the Result pattern. Ships reusable code, format rules based on international standards, tests and an audit script. Use whenever writing or reviewing code that accepts data from users, clients, other services, brokers, files, configuration or a cache.
when_to_use: Trigger on "validation", "input validation", "DataAnnotations", "FluentValidation", "AddValidation", "ValidationProblem", "400 Bad Request", "ModelState", "EditForm", "form validation", "ObservableValidator", "validate message", "consumer", "event payload", "dead letter", "poison message", "webhook payload", "cache key", "HybridCache", "output cache", "sanitize", "allow-list", "regex validation", "email/phone/currency format", "ValidateOnStart".
argument-hint: "[file, endpoint, form, consumer, cache or validation question]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  csharp-version: "14"
---

# Input validation in C# 14 / .NET 10

Goal: data that crosses a **trust boundary** is checked once, completely and in the right
place, before it can change state, reach a query, enter a cache or be shown to someone.
Every rejected input becomes `Error.Validation(code, description, property)` and leaves the
system with the same contract, whatever the channel.

Arguments received: $ARGUMENTS

## Principles

1. **Validate at every trust boundary, and only trust what you validated.** HTTP clients, UI
   forms, message brokers, webhooks, files, third-party APIs, configuration and shared caches
   are all boundaries. A client-side check is a convenience; the server repeats it.
2. **Allow-list, never deny-list.** State what is valid (type, length, range, format, closed
   set) and reject the rest. Do not "clean up" bad input and continue: reject the request.
3. **Parse, then validate, then use.** Bind to strong types (`Guid`, `DateOnly`, enums, value
   objects) with strict deserialization; only then run the rules. Unknown or duplicate JSON
   members, wrong types and missing required members fail before any rule runs.
4. **Three layers, three owners.** Shape rules (required, length, format, range) live in the
   input validator; rules that need state (exists, unique, allowed for this user) live in the
   handler; invariants live in the domain and in database constraints. See
   [references/principles.md](references/principles.md#validation-layers).
5. **Limits everywhere.** Every string, collection, file, message and JSON document has a
   maximum size, aligned with the database column and with the transport limits.
6. **Normalize before validating.** Trim, Unicode normalization, case folding for comparisons,
   and rejection of control and bidirectional override characters.
7. **One error contract.** `Error.Validation` with a stable code and the JSON path of the field
   (`lines[0].quantity`); HTTP turns it into a 400 `ValidationProblemDetails`, a consumer turns
   it into a dead-letter reason, a form shows it next to the field. Never echo the raw value.
8. **Authorize before validating** (the `dotnet-owasp-security` skill): an unauthorized caller must
   not learn which fields are valid.
9. **Only free, permissive libraries** (MIT, Apache-2.0, BSD or another license in the permissive
   allow-list of the `csharp-design-patterns` skill), checked per exact version. See
   [references/libraries.md](references/libraries.md).

## Workflow for a new input

- [ ] 1. **Identify the boundary and the channel**: HTTP, UI, message/webhook, cache,
      configuration, file or third-party response. Open its reference below.
- [ ] 2. **Write the input contract**: a DTO or message record with strong types, nullable
      annotations that match reality and no domain entities.
- [ ] 3. **Write the shape rules** with limits taken from the database model (the
      `entity-framework-core` skill, `DbFieldLengths`) and formats from
      [references/formats-and-standards.md](references/formats-and-standards.md).
- [ ] 4. **Choose the mechanism**: built-in DataAnnotations/`AddValidation()` for simple flat
      inputs, FluentValidation for conditional, cross-field or collection rules
      ([decision table](#choosing-the-mechanism)).
- [ ] 5. **Wire it at the boundary**: endpoint filter or decorator (HTTP and commands), form
      validator (UI), inbound message validator (events), cache key builder (cache).
- [ ] 6. **Put state rules in the handler** and keep the database constraint as the final
      guarantee (unique index, `CHECK`, foreign key).
- [ ] 7. **Tests**: boundary values (min-1, min, max, max+1), every rule, the error contract
      and one end-to-end rejection per channel ([references/testing.md](references/testing.md)).
- [ ] 8. **Audit**: `bash ${CLAUDE_SKILL_DIR}/scripts/audit-validation.sh <path>`.

## Channels

| Channel | Main risks | Reference |
|---|---|---|
| HTTP (Minimal APIs, MVC) | Over-posting, lenient JSON, missing limits, route constraints used as validation, inconsistent 400s | [http-requests.md](references/http-requests.md) |
| UI (Blazor, MVC/Razor Pages, MVVM) | Trusting the client, rules that drift between client and server, server errors not shown next to the field | [ui-requests.md](references/ui-requests.md) |
| Events, messages, webhooks | Poison messages retried forever, unknown schema versions, unsigned payloads, stale or future timestamps | [event-messages.md](references/event-messages.md) |
| Cache | Keys built from raw input, cross-tenant leaks, key explosion, caching failures, corrupt or outdated cached values | [caching.md](references/caching.md) |
| Configuration, third-party APIs, file imports | Silent bad settings, trusting partner responses, unbounded imports | [other-boundaries.md](references/other-boundaries.md) |

## Choosing the mechanism

| Situation | Use | Why |
|---|---|---|
| Flat DTO, simple required/length/range rules, Minimal API | DataAnnotations + `builder.Services.AddValidation()` (.NET 10) | Built-in, source-generated, 400 with no code |
| Conditional rules, cross-field rules, collections, reusable rule sets, custom codes | FluentValidation 12 (Apache-2.0) + the adapter to `Result` in `assets/code` | Expressive, testable, independent of the transport |
| Commands dispatched by a mediator or handler pipeline | The validation decorator of the `csharp-result-pattern` skill, fed by FluentValidation or your own `IValidator<T>` | One place for every channel that sends the command |
| Blazor forms | `DataAnnotationsValidator`, or the `FluentValidationValidator` component in `assets/code/Blazor` | Same validators as the server |
| MVVM (WPF, WinUI, .NET MAUI, Avalonia) | `ObservableValidator` from CommunityToolkit.Mvvm (MIT) | `INotifyDataErrorInfo` without boilerplate |
| Messages and events | `InboundMessageValidator` (envelope + strict JSON) + FluentValidation for the payload | Classifies failures as permanent so they are dead-lettered |
| JSON documents defined by a partner's JSON Schema | NJsonSchema (MIT) | JsonSchema.Net 9.x is no longer under a permissive license |
| Options (`IOptions<T>`) | `ValidateDataAnnotations()` or `[OptionsValidator]` + `ValidateOnStart()` | Fails at startup, not at the first request |

Pick **one** mechanism per input type. Mixing built-in validation and FluentValidation on the
same DTO produces two 400 formats (the built-in one uses CLR names such as `Child.Email`; the
adapter uses JSON paths such as `child.email`).

## Example: one validator, every channel

```csharp
public sealed record CreateOrderRequest(string CustomerReference, string Currency, IReadOnlyList<OrderLineRequest> Lines);

public sealed record OrderLineRequest(string ProductCode, int Quantity, decimal UnitPrice);

public sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderRequestValidator()
    {
        RuleFor(request => request.CustomerReference).SingleLineText(maxLength: 64);
        RuleFor(request => request.Currency).IsoCurrencyCode();
        RuleFor(request => request.Lines)
            .NotEmpty().WithErrorCode("Order.LinesRequired")
            .Must(lines => lines.Count <= 200).WithErrorCode("Order.TooManyLines").WithMessage("An order accepts at most 200 lines.");
        RuleForEach(request => request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductCode).SingleLineText(maxLength: 32);
            line.RuleFor(item => item.Quantity).InclusiveBetween(1, 10_000);
            line.RuleFor(item => item.UnitPrice).InclusiveBetween(0m, 1_000_000m).PrecisionScale(19, 4, ignoreTrailingZeros: true);
        });
    }
}

// HTTP: 400 ValidationProblemDetails with JSON paths, before the handler runs.
orders.MapPost("/", CreateOrderAsync).WithValidation<CreateOrderRequest>();

// Message consumer: the same validator runs after the envelope checks; a failure is dead-lettered.
Result<CreateOrderRequest> message = await inboundValidator.ValidateAsync(envelope, contract, validator, cancellationToken);
```

The same rules run in a Blazor form through `FluentValidationValidator`. The full
code is in [assets/code](assets/code) and the details in each channel reference.

## Error contract

| Element | Rule |
|---|---|
| Code | Stable and documented (`Order.LinesRequired`, `Format.CurrencyCode`); the adapter generates `<Prefix>.<Path>.<Rule>` when the rule has no explicit code |
| Property | JSON path of the field as the client sent it, with the JSON naming policy of the API: `lines[0].unitPrice` |
| Description | For people; no raw input value, no internal names, localizable |
| HTTP | 400 `ValidationProblemDetails` with `errors` by property and the `errorCodes` extension (`ToValidationProblem` of the `csharp-result-pattern` skill) |
| Messages | Dead-letter with the codes as the reason; never retry |
| Logs | Codes and property paths, never the rejected value when it may contain personal data or secrets |

## What not to do

- Validating only in the browser, the mobile app or the API gateway.
- Route constraints (`{id:int:min(1)}`) as validation: they return 404, not 400, and Microsoft
  documents them for disambiguation only.
- `^...$` in a .NET regex for a whole value: `$` also matches before a final `\n` (verified on
  .NET 10); use `\A...\z`, and `[GeneratedRegex]` with a timeout against ReDoS.
- Abstract polymorphic request bodies (`[JsonPolymorphic]`) in Minimal APIs: a missing or misplaced
  `$type` discriminator returns 500, not 400 (verified on .NET 10); see the HTTP reference.
- `EmailAddressAttribute` or `MailAddress.TryCreate` alone: both accept `Name <a@b.co>` and
  `x y@z` (verified on .NET 10); use the `Email()` rule in `assets/code`.
- Database queries inside a shape validator, and uniqueness checks in any validator: race
  conditions and hidden I/O. Check uniqueness in the handler and keep the unique index; existence
  checks go in the handler or a separate server-only `IAsyncValidator<T>`.
- `ValidateAndThrow` / exceptions for invalid input: return `Result` (the `csharp-result-pattern` skill).
- `FluentValidation.AspNetCore` automatic validation: no longer recommended or supported by its
  authors; use the endpoint filter or the decorator.
- Caching a failed `Result` or building a cache key by concatenating raw query values.
- Retrying a message that failed validation: it will fail forever and block the queue.

## Related skills

- `dotnet-owasp-security`: authorization order, strict JSON baseline, ReDoS, deserialization,
  files, SSRF, webhook signatures and limits.
- `csharp-result-pattern`: `Error`, `Result`, `ToValidationProblem`, validation decorator.
- `csharp-design-patterns`: decorators, CQRS pipeline, license policy and `check-licenses.sh`.
- `entity-framework-core`: column lengths and precision by field meaning, unique and check
  constraints that back up the validators.
- `csharp-coding-standards`: naming and documentation of every file in `assets/code`.
- `dotnet-opentelemetry`: incoming `traceparent`, `tracestate` and `baggage` are untrusted input.
- `dotnet-server-sent-events`: `Last-Event-ID` and stream query parameters, validated before the stream starts.
- `dotnet-auth0`: user, tenant and organization identifiers come from validated token claims (`CurrentUser`), never
  from the request body or query.
- `dotnet-resilience`: `WithIdempotencyKey` sends keys in the format `IdempotencyKey.IsValid` accepts (16 to 64
  letters, digits, `-` or `_`); message ids recorded by `SaveChangesOnceAsync` are bounded ASCII keys.
- `dotnet-problem-details`: the 400 response shape (`errors` keys, `errorCodes`) of validation failures.
- `dotnet-redis-patterns`: cache keys built from validated input and the `Idempotency-Key` stored for duplicates.
- `dotnet-testing`: which validators deserve tests (business rules) and which do not (framework validation).
- `dotnet-clean-architecture`: `IValidator<T>` in the pipeline and the paging limits of its application building block.

## References

- [references/principles.md](references/principles.md) — trust boundaries, layers, normalization, limits, error contract.
- [references/http-requests.md](references/http-requests.md) — Minimal APIs, MVC, binding sources, strict JSON, limits.
- [references/ui-requests.md](references/ui-requests.md) — Blazor, MVC/Razor Pages, MVVM, server errors in forms.
- [references/event-messages.md](references/event-messages.md) — brokers, webhooks, schema versions, dead-lettering.
- [references/caching.md](references/caching.md) — cache keys, cached values, output caching.
- [references/other-boundaries.md](references/other-boundaries.md) — options, third-party responses, file imports.
- [references/fluentvalidation.md](references/fluentvalidation.md) — FluentValidation 12 on .NET 10 and its adapter to `Result`.
- [references/formats-and-standards.md](references/formats-and-standards.md) — email, phone, currency, country, dates, URLs, text, regex.
- [references/testing.md](references/testing.md) — validator, endpoint, consumer and cache key tests.
- [references/libraries.md](references/libraries.md) — verified licenses and versions, forbidden packages.
- [references/sources.md](references/sources.md) — official documentation and standards consulted.

## Scripts and assets

- `bash ${CLAUDE_SKILL_DIR}/scripts/audit-validation.sh [path ...] [--strict]` — heuristic audit (IV001-IV012).
- `bash ${CLAUDE_SKILL_DIR}/scripts/install-validation.sh <destination> <namespace> <results-namespace> [--core] [--http] [--messaging] [--caching] [--blazor] [--tests]` —
  copies the reusable code; `<results-namespace>` is where the Result pattern code of the
  `csharp-result-pattern` skill was installed.
- [assets/code](assets/code) — adapter to `Result`, reusable rules, text normalization, endpoint filter, inbound
  message validator, cache key builder and Blazor components.
- [assets/tests](assets/tests) — xUnit v3 tests of the reusable code, as examples of the testing approach.
