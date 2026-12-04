---
name: csharp-coding-standards
description: Applies the official Microsoft coding conventions for C# 14 / .NET 10 (C# coding conventions, identifier naming, .NET runtime coding style and Framework Design Guidelines) to every line of C# it writes or reviews - naming of types, members, fields (private, static, injected dependencies, inherited/protected), parameters and locals; declarations (var, fields, properties with get/set/init/required and the C# 14 field keyword, primary constructors, records, inheritance); method and async naming; comments and XML documentation (English only, explain why not how, inline comments for complex logic); file layout and formatting; entity, DTO and repository property shapes; mapping between layers and external contracts (JSON, third-party SDKs, P/Invoke). Ships a verified .editorconfig, Directory.Build.props/targets enforced at build time and an audit script for non-English comments, commented-out code and missing Async suffixes. Use whenever writing, generating, refactoring or reviewing any C# code.
when_to_use: Trigger on "coding standards", "coding conventions", "naming conventions", "how to name", "variable names", "private fields", "_camelCase", "properties", "get set", "init", "required", "field keyword", "primary constructor", "injected dependencies", "inheritance", "comments", "XML docs", "code documentation", "/// summary", "inheritdoc", "editorconfig", "dotnet format", "code style", "IDE1006", "DTO mapping", "JsonPropertyName", and before writing any new C# file.
argument-hint: "[file, folder or style question]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  csharp-version: "14"
---

# C# 14 / .NET 10 coding standards

Goal: every piece of C# you write or review follows the official Microsoft conventions, reads
as if one person wrote it, and is validated by the build rather than by manual review.

Arguments received: $ARGUMENTS

## Rules that are never broken

1. **All code in English**, whatever the language of the conversation: identifiers, comments,
   XML docs, exception and log messages, test names and file names. Text shown to end users
   goes in `.resx` resources (PascalCase keys), not hand-translated in code. Reply to the user
   in their language; the code does not change.
2. **Comments explain why, not how.** The code already says what it does; the comment gives
   the reason, the external constraint or the non-obvious decision. In complex methods,
   comments inside the method that guide each non-obvious step are welcome.
3. **XML docs on everything public** (`<summary>` at minimum, complete sentences ending with a
   period) and `<inheritdoc/>` on implementations and overrides.
4. **Names by symbol kind** (table below), in English, with no abbreviations or Hungarian
   notation; clarity over brevity.
5. **.NET 10 / C# 14 only** (`net10.0`): nothing from C# 15 / .NET 11 even if it appears in
   the documentation (for example `[JsonNamingPolicy]` on properties or the `<safety>` tag).
6. **If a file already has a different, consistent style, respect it** (rule 9 of the .NET
   runtime coding style) and propose the migration separately, not mixed with a functional change.

## Naming at a glance

| Symbol | Style | Example |
|---|---|---|
| Namespace, class, record, struct, enum, delegate | PascalCase | `MyApp.Sales.Domain`, `OrderService` |
| Interface | `I` + PascalCase | `IOrderRepository` |
| Type parameter | `T` + PascalCase | `TResult`, `TEntity` |
| Method, property, event, local function | PascalCase | `PlaceAsync`, `IsActive`, `Exported` |
| Constant (field of any accessibility, or local) | PascalCase | `MaxLines` |
| `private`/`internal` instance field (including injected dependencies) | `_camelCase` | `_repository` |
| `private`/`internal` `static` field (including `static readonly`) | `s_camelCase` | `s_numberFormat` |
| `[ThreadStatic]` field | `t_camelCase` | `t_buffer` |
| `public`/`protected` field (avoid it: use properties) | PascalCase | `Empty` |
| Parameter, local variable, class/struct primary constructor parameter | camelCase | `orderId`, `timeProvider` |
| Positional `record` parameter (becomes a property) | PascalCase | `record OrderDto(Guid Id)` |
| Asynchronous method (returns `Task`/`ValueTask`/`IAsyncEnumerable<T>`) | `Async` suffix | `FindAsync`, `ReadAllAsync` |
| Test names | `Method_Scenario_ExpectedBehavior` | `TryPlace_WithoutLines_ReturnsFalse` |

Two-letter acronyms in uppercase (`IOStream`), three or more letters as a word (`HtmlTag`);
`Id` and `Ok` are not acronyms and are written as words. Details, mandatory suffixes (`Attribute`, `Exception`, `EventArgs`...) and edge
cases in [naming.md](references/naming.md).

## Workflow

```
- [ ] 1. Detect the existing style (.editorconfig, Directory.Build.props, neighboring code)
- [ ] 2. If there is no configuration: install the skill's configuration (without overwriting)
- [ ] 3. Write the code with the rules from the references that apply to what you touch
- [ ] 4. dotnet build without warnings (IDE + CA + CS1591 with TreatWarningsAsErrors)
- [ ] 5. dotnet format --verify-no-changes
- [ ] 6. scripts/audit-standards.sh on the files you touched
```

### 1–2. Configuration

```bash
ls -a | grep -E "^\.editorconfig$|^Directory\.Build\.(props|targets)$"
bash ${CLAUDE_SKILL_DIR}/scripts/install-standards.sh <repository-root>            # Never overwrites.
bash ${CLAUDE_SKILL_DIR}/scripts/install-standards.sh <repository-root> --editorconfig-only        # Style only.
```

- [assets/config/.editorconfig](assets/config/.editorconfig): naming (IDE1006), style (IDE*),
  four-space Allman formatting (IDE0055) and CA naming-design rules.
- [assets/config/Directory.Build.props](assets/config/Directory.Build.props): `net10.0`,
  `Nullable`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`,
  `GenerateDocumentationFile`, `TreatWarningsAsErrors`.
- [assets/config/Directory.Build.targets](assets/config/Directory.Build.targets): disables
  CA1707 (underscores in test names) and CS1591 in test projects.

If the repository already has configuration, compare it and propose only the differences.
Behaviors verified on SDK 10.0.404 that you must know (details in
[tooling.md](references/tooling.md)):

- IDE1006 (naming) is enforced by `dotnet build` **only** with an explicit
  `dotnet_diagnostic.IDE1006.severity`; the bundled `.editorconfig` already has it.
- IDE0049 (`String` → `string`) and IDE0003 (`this.`) are reported only by `dotnet format`: run it in CI.
- `dotnet_style_require_accessibility_modifiers = always` requires modifiers on interface
  members; use `for_non_interface_members`.

### 3. Write the code

```csharp
namespace MyApp.Sales.Application;

/// <summary>
/// Submits draft orders.
/// </summary>
/// <param name="repository">The order repository.</param>
/// <param name="unitOfWork">Saves the changes.</param>
/// <param name="logger">The logger for this handler.</param>
public sealed partial class PlaceOrderHandler(IOrderRepository repository, ISalesUnitOfWork unitOfWork, ILogger<PlaceOrderHandler> logger)
{
    /// <summary>
    /// Submits the order with the given identifier.
    /// </summary>
    /// <param name="orderId">The identifier of the order.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The read model of the order, or <see langword="null"/> if it cannot be placed.</returns>
    public async Task<OrderDto?> HandleAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        Order? order = await repository.FindAsync(orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        if (!order.TryPlace())
        {
            LogOrderNotPlaced(logger, orderId, order.Status);
            return null;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return order.ToDto();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} could not be placed from status {Status}.")]
    private static partial void LogOrderNotPlaced(ILogger logger, Guid orderId, OrderStatus status);
}
```

Injected dependencies: a primary constructor with the parameters used directly in small
classes; in large classes, or when they must not be reassigned, assign them to
`private readonly _camelCase` fields and do not use the parameter again (CS9124). Details in
[declarations.md](references/declarations.md#injected-dependencies).

### 4–6. Verify

```bash
dotnet build -warnaserror
dotnet format --verify-no-changes
bash ${CLAUDE_SKILL_DIR}/scripts/audit-standards.sh src/ tests/            # Report.
bash ${CLAUDE_SKILL_DIR}/scripts/audit-standards.sh src/ --strict          # Exit code 1 when there are warnings (CI).
```

The script covers what the analyzers do not see: STD001 non-English comment, STD002
non-English literal, STD003 non-ASCII identifier, STD004 commented-out code, STD005 comment at
the end of a code line, STD006 comment style, STD007 missing `Async`, STD008 Hungarian notation
or `m_`, STD009 TODO without a reference. It is heuristic: confirm every finding.

## What to read for each task

| Task | Reference |
|---|---|
| Naming anything (types, members, fields, events, enums, collections, tests) | [naming.md](references/naming.md) |
| Declaring variables, fields, constants, properties (`get`/`set`/`init`/`required`/`field`), constructors, inheritance, records | [declarations.md](references/declarations.md) |
| Methods: verbs, `Async`, `Try`, parameters, overloads, expression bodies, events, extension members | [methods-and-members.md](references/methods-and-members.md) |
| Comments, XML docs, `inheritdoc`, TODO | [comments-and-documentation.md](references/comments-and-documentation.md) |
| Entities, DTOs, repositories, Dapper, JSON contracts, third-party SDKs, P/Invoke, mapping between layers | [data-and-mapping.md](references/data-and-mapping.md) |
| File and member order, `using`, formatting, modern C# features | [layout-and-language.md](references/layout-and-language.md) |
| `.editorconfig`, severities, CI, adoption in existing code | [tooling.md](references/tooling.md) |
| Sources and verification | [sources.md](references/sources.md) |

Complete examples that compile without warnings with this configuration:
[assets/examples](assets/examples) (domain, application, infrastructure, inheritance and events)
and [assets/tests/OrderTests.cs](assets/tests/OrderTests.cs).

## Response format for reviews

1. **Summary**: compliant / not compliant, with the number of findings per category.
2. **Findings** by file and line: rule (analyzer ID or STD), what to change and why.
3. **Corrected code** for the affected fragments only.
4. **Missing configuration** so that the analyzer catches it next time.

## Related skills

`csharp-design-patterns` (which pattern and when), `csharp-result-pattern` (handling expected
failures), `entity-framework-core` (model and schema configuration), `dotnet-owasp-security`
(secure code), `csharp-algorithm-complexity` (performance), `dotnet-testing` (what to test and
how tests are named), `dotnet-opentelemetry` (`[LoggerMessage]`, log levels and telemetry conventions),
`dotnet-resilience` (timeouts, retries and failure handling), `dotnet-clean-architecture` (solution and folder
layout; its scaffold installs this skill's configuration), `git-no-ai-attribution` (commits).
This skill defines **how** code is written; the others define **what** is written.
