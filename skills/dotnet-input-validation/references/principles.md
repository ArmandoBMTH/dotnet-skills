# Validation principles

## Contents
- [Trust boundaries](#trust-boundaries)
- [Validation layers](#validation-layers)
- [Order of the checks](#order-of-the-checks)
- [Allow-lists and closed sets](#allow-lists-and-closed-sets)
- [Normalization](#normalization)
- [Limits](#limits)
- [Parse, do not just validate](#parse-do-not-just-validate)
- [Error contract](#error-contract)
- [Validation, sanitization and encoding](#validation-sanitization-and-encoding)

## Trust boundaries

A trust boundary is any point where data enters code that did not produce it. Validate there,
even when the producer is "ours":

| Boundary | Examples | Who can send bad data |
|---|---|---|
| Public or partner HTTP | REST endpoints, webhooks received, file uploads | Anyone, including attackers and buggy clients |
| User interface | Blazor, MVC/Razor Pages forms, desktop and mobile apps | The user, a modified client, a script |
| Messaging | Queues, topics, event streams, outbox relays | Another service, an older or newer version, a replayed message |
| Cache | Distributed cache read back, output cache keys | A previous version of the app, another service sharing the cache, a corrupted entry |
| Configuration | `appsettings.json`, environment variables, secret stores | An operator mistake |
| Third-party responses | Partner APIs, SDK results | The partner, a compromised partner (OWASP API10) |
| Files and imports | CSV, Excel, XML, JSON uploaded or dropped in storage | The user or another system |

Internal calls between methods of the same process are **not** boundaries: there, a wrong
argument is a programming error and throws `ArgumentException` (the `csharp-result-pattern`
skill).

## Validation layers

| Layer | What it checks | Where | Failure |
|---|---|---|---|
| 1. Transport | Size, content type, encoding, JSON well-formedness, unknown or duplicate members, types | Kestrel limits, JSON options, envelope checks | 400 / 413 / 415, dead-letter |
| 2. Shape (syntactic) | Required, length, range, format, closed sets, item counts, cross-field rules without I/O | Input validator (DataAnnotations or FluentValidation) | `Error.Validation` → 400 |
| 3. State (semantic) | Exists, unique, belongs to the tenant, allowed transition, stock available | Handler, with the data it loads | `NotFound`, `Conflict`, `Failure`, `Forbidden` |
| 4. Invariants | What must always be true for the entity | Domain constructors and methods | `Result` from the domain, or exception for programming errors |
| 5. Storage | Unique, foreign key, `CHECK`, `NOT NULL`, length | Database constraints | Translated to `Conflict` at the boundary |

- **Shape rules do no I/O.** A validator that queries the database to check uniqueness has a race
  condition (another request inserts between the check and the `INSERT`), hides latency and makes
  the validator untestable without a database. Uniqueness is a state rule: check it in the handler
  for a good message and rely on the unique index for correctness.
- If the command pipeline runs existence checks in a separate asynchronous validator
  (`IAsyncValidator<T>` of the `csharp-result-pattern` skill), keep it server-only and apart from
  the shape validators that clients share, and still keep the database constraint.
- **The same rule may exist in several layers on purpose**: a length in the validator (good
  message), in the domain (invariant) and in the column (last line of defense). Share the number
  (`DbFieldLengths` in the `entity-framework-core` skill) so that they cannot drift.
- **Do not repeat the shape rules in the handler.** The handler trusts the validated input and
  checks only what needs state.

## Order of the checks

```text
Authentication → Authorization → Transport limits → Deserialization → Shape validation → Handler (state) → Domain → Database
```

- Authorize before validating: otherwise an unauthorized caller learns which values are valid
  (`dotnet-owasp-security`, secure design patterns).
- Reject as early and as cheaply as possible: size limits before reading the body, the envelope
  before deserializing a message, deserialization before rules.
- Run **all** the shape rules and return every error at once (better UX, fewer round trips);
  stop at the first failure only inside a single field (`Cascade(CascadeMode.Stop)`), for example
  "required" before "format".

## Allow-lists and closed sets

- Model closed sets as enums or as an explicit `FrozenSet<string>`: sort fields, filter
  operators, currencies the business supports, file types.
- Bind enums as strings and reject unknown names; do not accept numeric values that are not
  defined (`Enum.IsDefined` or a validator rule `IsInEnum()`).
- Never build SQL, file paths, cache keys or URLs from a value that is not in an allow-list or
  strictly validated.

```csharp
public static class OrderSort
{
    public static readonly FrozenSet<string> Fields =
        FrozenSet.Create(StringComparer.Ordinal, "createdAt", "number", "total");
}

public sealed class ListOrdersQueryValidator : AbstractValidator<ListOrdersQuery>
{
    public ListOrdersQueryValidator()
    {
        RuleFor(query => query.SortBy)
            .Must(field => field is null || OrderSort.Fields.Contains(field))
            .WithErrorCode("Orders.SortField")
            .WithMessage("The sort field is not supported.");
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}
```

## Normalization

| Data | Normalization | Why |
|---|---|---|
| Free text you store and display | Trim + Unicode NFC (`TextRules.NormalizeText`) | NFC keeps the meaning; equal-looking text has one representation |
| Identifiers you compare (user names, slugs, tags) | Trim + NFKC + lowercase invariant (`TextRules.NormalizeIdentifier`) + an allow-list such as `[a-z0-9-]` | Full-width and compatibility characters must not create duplicates; the lowercase mapping is not full case folding and does not catch look-alikes from other scripts, so the allow-list is what prevents spoofing |
| Codes (currency, country) | None: reject anything that is not exactly the expected form | Upper-casing silently would accept unexpected input |
| Email addresses | Trim; compare the domain case-insensitively | The local part may be case-sensitive by standard; most providers are not |
| Passwords | No trimming or other changes; the only transformation NIST SP 800-63B recommends is NFKC or NFKD normalization before hashing | Any other change would make the password not match |

- Validate the **normalized** value and store the same normalized value; otherwise length and
  format checks apply to a different string than the one saved.
- Reject control characters, the line and paragraph separators U+2028 and U+2029, invisible format
  characters (bidirectional overrides and isolates that disguise text, CVE-2021-42574; zero-width
  space, soft hyphen, byte order mark and tag characters that hide text) and invalid UTF-16 (lone
  surrogates break normalization, JSON and databases): `TextRules.HasUnsafeCharacters`. It keeps
  the zero-width joiner and non-joiner and the direction marks, which written languages need.
- Compare with `StringComparison.Ordinal` or `OrdinalIgnoreCase`, never with the current
  culture.

The validator only **checks** the normalized form; the code that maps the request to the command
**applies** it, so that the handler and the database receive exactly what was validated:

```csharp
public sealed record RegisterCustomerRequest(string FullName, string Email, string? Nickname)
{
    // Called after validation: the values are valid, so normalization cannot fail.
    public RegisterCustomerCommand ToCommand() => new(
        FullName: TextRules.NormalizeText(FullName)!,
        Email: Email.Trim(),
        Nickname: Nickname is null ? null : TextRules.NormalizeIdentifier(Nickname));
}
```

## Limits

Every input has a maximum, chosen from the meaning of the field and enforced at the first layer
that can enforce it:

| Input | Typical limit | Where |
|---|---|---|
| Request body | 1 MB recommended (Kestrel's default is 30,000,000 bytes); raise it only on upload endpoints | Kestrel `MaxRequestBodySize`, `[RequestSizeLimit]` |
| JSON depth | 32 | `JsonSerializerOptions.MaxDepth` |
| Text field | Column length (`DbFieldLengths`) | Validator + column |
| Collection | Business maximum (for example 200 order lines) | Validator |
| Page size | 100 | Validator |
| Message body | 256 KiB unless the broker or the contract says otherwise | `MessageContract.MaxBodyBytes` |
| File | Per use case | Endpoint limit + file validation (`dotnet-owasp-security`) |
| Cache key | 512 characters | `CacheKeyBuilder` |

`string.Length` counts UTF-16 code units. SQL Server `nvarchar(n)` also counts UTF-16 code units
and PostgreSQL `varchar(n)` counts characters (code points), so validating `Length <= n` is safe
for both. For SQL Server `varchar(n)` with a UTF-8 collation, `n` counts bytes: validate
`Encoding.UTF8.GetByteCount(value) <= n`.

## Parse, do not just validate

After validation, convert the input into types that cannot hold invalid values, so that the rest
of the code does not re-check them:

```csharp
public readonly record struct CurrencyCode
{
    private CurrencyCode(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<CurrencyCode> Create(string? value) =>
        InputFormats.IsCurrencyCode(value)
            ? new CurrencyCode(value)
            : Error.Validation("Format.CurrencyCode", "The currency must be an ISO 4217 code.", "currency");

    public override string ToString() => Value;
}
```

Value objects are the domain's last check (layer 4). The validator still runs first so that the
client receives every error at once with the field paths.

## Error contract

- **Code**: stable, documented and independent of the message text; clients and tests depend on
  it. Use the domain catalog (`Order.LinesRequired`) or the reusable codes of
  `RuleBuilderExtensions` (`Format.Email`, `Text.TooLong`).
- **Property**: the JSON path the client sent (`lines[0].unitPrice`), so that a form can place the
  message next to the field. The adapter converts each member name with the JSON naming policy
  (camel case by default, the policy of `ConfigureHttpJsonOptions` in the endpoint filter); members
  renamed with `[JsonPropertyName]` need `OverridePropertyName` in the validator (see the
  FluentValidation reference for names that keep uppercase letters). Use an empty
  property for errors that concern the whole input.
- **Description**: written for people, localizable, without the rejected value, internal type
  names or stack traces. Echoing input enables reflected XSS in clients that render the message
  as HTML and leaks personal data into logs.
- **One format per API**: `ToValidationProblem` (Minimal APIs) and `ToActionResult` (MVC) of the
  `csharp-result-pattern` skill produce `ValidationProblemDetails` with `errors` and `errorCodes`.
  The automatic 400 of `[ApiController]` and of the built-in `AddValidation()` have no
  `errorCodes`: choose one mechanism per API.

## Validation, sanitization and encoding

| Technique | Purpose | Use |
|---|---|---|
| Validation | Decide whether input is acceptable | Always, at the boundary |
| Normalization | One canonical form before validating | Text and identifiers |
| Sanitization | Remove dangerous parts of input that must allow markup | Only for rich text (HTML from an editor) with `HtmlSanitizer` (MIT), after validation |
| Encoding | Make data safe for an output context (HTML, URL, JavaScript, SQL parameter) | Always, when writing output; it is not a substitute for validation |

Do not sanitize plain text fields: reject the request instead. Sanitizing names or codes changes
data silently and hides attacks.
