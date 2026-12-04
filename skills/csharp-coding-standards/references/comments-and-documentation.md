# Comments and XML documentation

Sources: *Common C# code conventions* (comment style), *Generate XML API documentation
comments* and *Recommended XML tags for C# documentation comments*. The "English only" and
"explain why" rules are policies of this skill, consistent with those guides.

## Contents
- [Language](#language)
- [When to comment](#when-to-comment)
- [Comments inside complex methods](#comments-inside-complex-methods)
- [Comment format](#comment-format)
- [What is not commented](#what-is-not-commented)
- [TODO, FIXME and HACK](#todo-fixme-and-hack)
- [Analyzer suppressions](#analyzer-suppressions)
- [XML documentation: what to document](#xml-documentation-what-to-document)
- [Tags and wording](#tags-and-wording)
- [inheritdoc](#inheritdoc)
- [Complete example](#complete-example)
- [Configuration and verification](#configuration-and-verification)

## Language

- **Everything in English**: `//` comments, `///` documentation, exception and log messages,
  `Debug.Assert` texts, test names, `[SuppressMessage]` justifications.
- It does not depend on the language of whoever asks for the code or on the project's country:
  the conversation can be in any language; the code is written in English.
- Text visible to end users: `.resx` files (localizable). Code does not contain UI sentences in
  other languages.
- Domain terms without an established translation (names of legal documents, agencies, regulations):
  a descriptive English name and, if it helps, the original term once in the XML documentation
  (`/// <remarks>Known locally as ...</remarks>`).
- US spelling, like the framework (`Canceled`, `Color`, `Initialize`).

## When to comment

The code says **what** it does and **how**; the comment says **why**. Comment:

- A decision that cannot be deduced from the code: why this order, why this rounding, why the
  obvious alternative is not used.
- An external constraint: a standard, another system's contract, a known library bug, a legal
  requirement.
- A non-obvious invariant or side effect.
- A private constructor or code that looks unnecessary but is used by a framework.

```csharp
// Bad: repeats the code.
// Increment the sequence.
sequence = ++_sequence;

// Good: explains the reason.
// The sequence restarts every UTC day so that numbers stay short; the date in
// the number keeps them unique across days.
if (today != _currentDay)
```

Before writing a comment, try to make it unnecessary: rename the variable, extract a method
whose name explains the step, or introduce a named constant.

## Comments inside complex methods

In algorithms, multi-step business rules or calculations with edge conditions, guiding the
reader step by step does help, always explaining the intent of each block:

```csharp
foreach (DiscountPolicy policy in _policyProvider.GetActivePolicies())
{
    // Policies are evaluated in the shop's time zone because their validity
    // windows are published to customers as local dates.
    DateTime localNow = TimeZoneInfo.ConvertTime(now, policy.TimeZone).DateTime;
    if (localNow < policy.ValidFrom || localNow >= policy.ValidUntil)
    {
        continue;
    }

    // Discounts do not stack: customers get the single best rate, which keeps the
    // result independent of the order in which policies are returned.
    bestRate = Math.Max(bestRate, policy.RateFor(order));
}

// Rounded to cents with banker's rounding to match the totals shown on receipts.
decimal cappedRate = Math.Min(bestRate, MaxDiscountRate);
return Math.Round(order.Total * cappedRate, 2, MidpointRounding.ToEven);
```

- One comment per logical block, above the block, separated from the previous block by a blank line.
- If a method needs many comments to be understood, it probably should be split.
- Refer to standards or specifications by name (`// RFC 4180: ...`, `// ISO 4217 minor units.`).

## Comment format

Rules from the Microsoft C# conventions:

- `//` for explanations; avoid `/* */` blocks.
- The comment on its own line, above the code; not at the end of a line of code.
- One space after `//`; start with an uppercase letter and end with a period.
- Complete, concise sentences; several `//` lines for long texts.
- Indented at the level of the code it explains.

## What is not commented

- **Commented-out code**: delete it; source control keeps the history.
- Comments that repeat the method or type name (`// Constructor`, `// Gets the id`).
- Change history, authors or dates: that is in source control.
- Decorative separators (`//////////`, `// ---- Properties ----`) and `#region` to hide types
  that are too large: split the type.
- Long explanations of concepts: they go in the project documentation, with a link.
- Sensitive information (connection strings, credentials, customer data).

## TODO, FIXME and HACK

Only with a traceable reference and in English:

```csharp
// TODO(#482): Remove the legacy number format after all clients migrate.
// HACK(#517): The carrier returns 200 with an error body; check the payload until they fix it.
```

A TODO without a reference gets forgotten; the audit script flags it (STD009).

## Analyzer suppressions

Always with a justification in English and the smallest possible scope:

```csharp
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
    Justification = "Error is the established domain term; renaming would hurt readability.")]
public sealed record Error(string Code, string Description);

#pragma warning disable CA2000 // Ownership of the stream is transferred to the caller.
Stream stream = File.OpenRead(path);
#pragma warning restore CA2000
```

## XML documentation: what to document

- **Everything visible from outside**: `public` and `protected` types and members (including
  `protected` members of unsealed classes, which are API for derived types). CS1591 requires it
  with `GenerateDocumentationFile`.
- At minimum `<summary>`; on methods, a `<param>` for each parameter, `<returns>` if it returns
  something, `<exception>` for each expected exception; `<typeparam>` on generics.
- `private`/`internal` members: no XML doc needed; use `//` if the why is not obvious.
- Positional records and primary constructors: `<param>` on the type documents the parameters
  (see `OrderDto`).
- Test projects: no XML docs (CS1591 disabled in `Directory.Build.targets`).
- In ASP.NET Core 10, `Microsoft.AspNetCore.OpenApi` adds the XML comments of methods, classes
  and members to the OpenAPI document when `GenerateDocumentationFile` is enabled. The compiler
  does not capture comments on lambdas: to document a Minimal API endpoint, declare the handler
  as a method and pass it to `MapGet`/`MapPost`.

## Tags and wording

| Tag | Use | Recommended wording |
|---|---|---|
| `<summary>` | What it is or what it does (shown by IntelliSense) | Type: "Represents ...", "Provides ...". Method: third-person verb ("Calculates ..."). Property: "Gets ..." / "Gets or sets ..." |
| `<param name="x">` | Each parameter | "The identifier of the order." |
| `<returns>` | Return value | "The discount amount, never greater than ..." / "`true` if ...; otherwise, `false`." |
| `<exception cref="T">` | Each expected exception | The condition that causes it: "<paramref name="number"/> is empty." |
| `<remarks>` | Details, rules, usage warnings | Paragraphs with `<para>` |
| `<value>` | Meaning of a property value | Optional |
| `<typeparam>` | Each type parameter | "The type of the exported rows." |
| `<example>` + `<code>` | Non-obvious usage | Complete, compilable code |
| `<see cref="T"/>`, `<seealso>` | References to types and members (validated by the compiler) | `<see cref="Order.AddLine(string, int, decimal)"/>` |
| `<see langword="null"/>` | Keywords | `null`, `true`, `false` |
| `<paramref>`, `<typeparamref>`, `<c>` | Names and fragments inside the text | `<c>text/csv</c>` |
| `<inheritdoc/>` | Reuse the documentation of the base or the interface | See below |

- Complete sentences ending with a period, even in `<param>`.
- Describe the contract (what it receives, what it guarantees, what it throws), not the implementation.
- Generics in `cref` with braces: `<see cref="List{T}"/>`; `<` and `>` in text as `&lt;` `&gt;`.
- Do not use tags from later versions (for example `<safety>`, from C# 15).

## inheritdoc

```csharp
/// <inheritdoc/>
public override string ContentType => "text/csv";
```

- On overrides and interface implementations, instead of copying the text.
- Document the interface or the base class; implementations inherit.
- `<inheritdoc cref="Other.Member"/>` to copy from a specific member (for example, from the
  synchronous version to the asynchronous one).
- Visual Studio shows inherited documentation even without `<inheritdoc/>`, but the generated
  XML file does not include it: in distributed libraries, write the tag.

## Complete example

```csharp
/// <summary>
/// Creates a new draft order.
/// </summary>
/// <param name="number">The business number shown to customers.</param>
/// <param name="customerId">The identifier of the customer who owns the order.</param>
/// <returns>A new order in the <see cref="OrderStatus.Draft"/> state.</returns>
/// <exception cref="ArgumentException"><paramref name="number"/> is empty or white space.</exception>
public static Order Create(string number, Guid customerId)
```

## Configuration and verification

- `GenerateDocumentationFile=true` (in `Directory.Build.props`): generates the XML, validates
  `<param>` and `cref` (CS1572, CS1573, CS1574) and enables CS1591 and IDE0005 in the build.
- `scripts/audit-standards.sh`: STD001 (non-English comment), STD002 (non-English literal),
  STD004 (commented-out code), STD005 (comment at the end of a line), STD006 (format), STD009
  (TODO without a reference).
