# Layout, formatting and language usage

Sources: *Common C# code conventions* (style, formatting, language guidelines), *.NET Runtime C#
Coding Style* and *What's new in C# 14*.

## Contents
- [Files and namespaces](#files-and-namespaces)
- [Using directives](#using-directives)
- [Member order](#member-order)
- [Formatting](#formatting)
- [Strings](#strings)
- [Collections and LINQ](#collections-and-linq)
- [Patterns and expressions](#patterns-and-expressions)
- [Resources and exceptions](#resources-and-exceptions)
- [Features by C# version](#features-by-c-version)

## Files and namespaces

- One top-level type per file, named after the type; `partial` types across several files with
  a descriptive suffix (`Order.Validation.cs`). The only exception is a non-generic type and its
  generic counterpart with the same name (`Result` and `Result<T>` in `Result.cs`), as the .NET
  runtime does (`Nullable.cs`).
- File-scoped namespace (`namespace MyApp.Sales.Domain;`, IDE0161) that matches the folder (IDE0130).
- Folders by feature or layer (`Orders/`, `Customers/`), not by technical kind (`Interfaces/`,
  `Enums/`, `Dtos/`) unless the repository already uses that convention.
- UTF-8 encoding, LF line endings, a final newline, no trailing whitespace.
- Non-ASCII literals in code: the runtime recommends `\uXXXX` escapes; in application code,
  non-ASCII text goes in resources.

## Using directives

- Outside the `namespace` (IDE0065): inside it, resolution depends on the namespace and a new
  package can break the build.
- `System.*` first, the rest in alphabetical order, with no blank lines between groups.
- No unused `using` directives (IDE0005; requires `GenerateDocumentationFile` in the build).
- `using static` only for classes whose unqualified use is very clear (`Math`).

## Member order

The runtime requires fields at the top; the rest is this skill's convention (it matches
StyleCop SA1201/SA1202, which is optional):

1. Constants (`const`).
2. Static fields (`static readonly`, then `static`).
3. Instance fields (`readonly`, then mutable).
4. Constructors (static, public, private) and finalizer (rare).
5. Events and delegates.
6. Properties and indexers.
7. Methods: public, `protected`, `internal`, `private`; static factory methods next to the
   constructors or at the beginning of the public methods.
8. Nested types (avoid them in public APIs).

Within each group, from the widest to the narrowest accessibility. Overloads stay together.
When you touch an existing type, keep its order.

## Formatting

Applied by `dotnet format` with the `.editorconfig` (IDE0055):

- Four spaces, no tabs; Allman braces (each brace on its own line).
- Braces on every block (IDE0011); one statement and one declaration per line (IDE2001).
- One blank line between members and after each block; never two in a row (IDE2000).
- Short, readable lines: break before binary operators and after `(` or `,` in long argument
  lists, with a four-space continuation indent.
- Parentheses to clarify precedence in mixed expressions: `(a + b) * c`, `(x > 0) && (y > 0)`
  when they help.
- `&&` and `||` in comparisons, never `&` or `|` (they do not short-circuit).
- No `this.` except to disambiguate (IDE0003, only with `dotnet format`).
- Modifiers in order (IDE0036) and explicit accessibility (IDE0040).

## Strings

- Interpolation for short strings: `$"{customer.FullName} ({customer.Email})"`.
- `StringBuilder` to build text in loops.
- Raw string literals (`"""`) instead of escape sequences or `@""` for JSON, SQL or multiline text.
- Expression-based interpolation (`$"{count} items"`), not positional `string.Format`, except a
  cached `CompositeFormat` on hot paths.
- Explicit comparisons: `string.Equals(a, b, StringComparison.OrdinalIgnoreCase)`;
  `CultureInfo.InvariantCulture` for machine formats (CA1305, CA1307, CA1309, CA1310).
- `string.Empty` or `""`: either, but consistent within the repository.
- `nameof(...)` instead of hand-written member names.

## Collections and LINQ

- Collection expressions: `[]`, `[a, b]`, `[.. source]` (IDE0300–IDE0306).
- LINQ queries with meaningful names (`overdueOrders`); `where` before the other clauses;
  several `from` clauses for inner collections instead of `join` when it applies.
- In query syntax, clauses aligned under `from`. Method syntax is the most common; pick one per query.
- PascalCase aliases for anonymous type properties and names that disambiguate
  (`CustomerName`, `DistributorName`).
- `IEnumerable<T>` input parameters; `IReadOnlyList<T>`/`IReadOnlyCollection<T>` outputs.

## Patterns and expressions

- `is null`/`is not null`; property and list patterns when they make things clearer
  (`if (order is { Status: OrderStatus.Draft, Lines.Count: > 0 })`).
- `switch` expressions to map values; `switch` statements for effects with several lines per case.
- `??`, `??=`, `?.` and the C# 14 null-conditional assignment (`target?.Value = x`).
- `throw` expressions in assignments (`_name = name ?? throw new ArgumentNullException(...)`),
  although the `ThrowIf*` methods are preferred.
- Tuples with explicit names (`(int Count, decimal Total)`), not `Item1`/`Item2`.
- Deconstruction to swap or receive tuples: `(a, b) = (b, a);`.

## Resources and exceptions

- Declaration `using` (without braces) for disposable resources: `await using StreamWriter writer = new(...);`.
- A `try`/`finally` whose `finally` only calls `Dispose` → `using`.
- `catch` only exceptions you can handle, with a `when` filter when it applies;
  `catch (Exception)` only at the application boundary, with a `when` filter and logging.

## Features by C# version

All available in .NET 10 (C# 14). Use them in new code; do not rewrite existing code just to
adopt them (except with the automatic fixes of `dotnet format`).

| Version | Feature | Rule |
|---|---|---|
| C# 10 | File-scoped namespaces, `global using` | IDE0161 |
| C# 11 | Raw string literals, `required`, `file`, list patterns | — |
| C# 12 | Primary constructors, collection expressions, alias any type | IDE0290, IDE0300–0306 |
| C# 13 | `params` collections, `System.Threading.Lock`, `\e` | IDE0330 |
| C# 14 | `field` keyword, extension members (`extension` blocks), null-conditional assignment (`a?.B = x`), `nameof` with unbound generics, modifiers on simple lambda parameters, implicit span conversions, more `partial` members (constructors, events), user-defined compound assignment operators | IDE0340, IDE0360 |

Do not use C# 15 / .NET 11 features (for example labeled `break`/`continue` (IDE0410), unions
or `[JsonNamingPolicy]`) even if they appear in the current documentation.
