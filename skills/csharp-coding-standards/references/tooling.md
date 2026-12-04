# Tooling: .editorconfig, build and CI

Sources: *Code analysis in .NET*, *Code-style rule options*, *Naming rules*, *Code-style rules*
(IDE0001–IDE3000) and the `dotnet/docs` `.editorconfig`. Everything marked "verified" was
checked with SDK 10.0.404.

## Contents
- [Skill files](#skill-files)
- [How the rules are applied](#how-the-rules-are-applied)
- [Behaviors verified on SDK 10](#behaviors-verified-on-sdk-10)
- [What each tool detects](#what-each-tool-detects)
- [Severities](#severities)
- [CI pipeline](#ci-pipeline)
- [Adoption in existing code](#adoption-in-existing-code)
- [Exceptions per folder or project](#exceptions-per-folder-or-project)

## Skill files

| File | Location in the repository | Content |
|---|---|---|
| `assets/config/.editorconfig` | Root | Formatting, naming (IDE1006), style (IDE*), CA naming and design rules |
| `assets/config/Directory.Build.props` | Root | `net10.0`, `Nullable`, `ImplicitUsings`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`, `GenerateDocumentationFile`, `TreatWarningsAsErrors`, deterministic build |
| `assets/config/Directory.Build.targets` | Root | In tests: `NoWarn` for CA1707 and CS1591 |
| `scripts/install-standards.sh` | — | Copies the three files without overwriting |
| `scripts/audit-standards.sh` | — | Rules STD001–STD009 (language, comments, `Async`, Hungarian notation) |

`install-standards.sh` returns 3 if a file already existed (it does not touch it); compare with
`diff` and merge by hand only what is missing.

## How the rules are applied

```mermaid
flowchart LR
    A[.editorconfig] --> B[Editor: live suggestions]
    A --> C[dotnet build: EnforceCodeStyleInBuild]
    A --> D[dotnet format --verify-no-changes]
    C --> E[TreatWarningsAsErrors: the build fails]
    D --> F[CI: the pipeline fails]
```

- `EnforceCodeStyleInBuild=true` runs the IDE rules during `dotnet build`; without it they are
  only visible in the editor.
- `AnalysisLevel=latest-recommended` enables the recommended CA rules of the installed SDK as
  warnings; updating the SDK can add new rules (for example CA1873, from .NET 10, about
  expensive arguments in logging calls).
- `GenerateDocumentationFile=true` generates the documentation XML, validates `<param>`/`cref`,
  enables CS1591 and allows IDE0005 (unused `using`) to run in the build.

## Behaviors verified on SDK 10

| Behavior | Consequence |
|---|---|
| IDE1006 (naming) is not reported by `dotnet build` even if every `dotnet_naming_rule` has `severity = warning` | The `.editorconfig` includes `dotnet_diagnostic.IDE1006.severity = warning` |
| IDE0049 (`String` → `string`) and IDE0003 (`this.`) are not reported by `dotnet build`, only by `dotnet format` | Run `dotnet format --verify-no-changes` in CI |
| `dotnet_style_require_accessibility_modifiers = always` requires modifiers on interface members | `for_non_interface_members` is used |
| The `s_` rule for statics includes `const` (they are implicitly static) | Intersection rule: non-public constants in PascalCase |
| `[ThreadStatic]` fields with `t_` get IDE1006 (it asks for `s_`) | `#pragma warning disable IDE1006` with a justification on that field |
| xunit.v3 on Microsoft.Testing.Platform does not set `IsTestProject` | `Directory.Build.targets` also checks `IsTestingPlatformApplication` and the `.Tests` suffix |
| Two non-generic `extension` blocks in the same static class trigger CA1708 (false positive; generic blocks do not) | One block per class or private helper methods |
| Positional `record` parameters in PascalCase | IDE1006 does not flag them (they are properties) |
| A primary constructor parameter stored in a field and also used in a method | CS9124 |
| Rules CA1051, CA1707, CA2227 | Only for types visible outside the assembly |

## What each tool detects

| Topic | `dotnet build` | `dotnet format` | Skill script | Human review |
|---|---|---|---|---|
| Names by symbol kind | IDE1006, CA17xx | IDE1006 | STD003, STD007, STD008 | Meaningful names |
| Formatting, braces, blank lines | IDE0055, IDE0011, IDE2000, IDE2001 | ✔ (and fixes) | — | — |
| `using`, namespace | IDE0005, IDE0065, IDE0161 | ✔ | — | — |
| Modifiers, `readonly` | IDE0036, IDE0040, IDE0044 | ✔ | — | — |
| Keywords, `this.` | — | IDE0049, IDE0003 | — | — |
| XML docs | CS1591, CS1572–CS1574 | — | — | Quality of the text |
| Language of comments and literals | — | — | STD001, STD002 | ✔ |
| Comments that explain why | — | — | STD004–STD006, STD009 | ✔ |
| `var`, primary constructors, collections | Suggestions (IDE0007/8, IDE0290, IDE0300) | With `--severity info` | — | ✔ |

## Severities

- `warning`: what must always hold and is objective (naming, formatting, modifiers, docs). With
  `TreatWarningsAsErrors` it breaks the build.
- `suggestion`: preferences with legitimate exceptions (`var`, primary constructor, collection
  expressions, expression bodies). The editor shows them; they do not break the build.
- `silent`/`none`: available as refactorings, without a notice.

To see pending suggestions without changing anything:

```bash
dotnet format --verify-no-changes --severity info
```

## CI pipeline

```bash
dotnet restore
dotnet build --no-restore -c Release                           # IDE + CA + CS1591 as errors.
dotnet format --no-restore --verify-no-changes                 # Formatting, IDE0049, IDE0003.
bash <skills>/csharp-coding-standards/scripts/audit-standards.sh src tests --strict
dotnet test --no-build -c Release
```

## Adoption in existing code

1. Install the `.editorconfig` with `--editorconfig-only` and run
   `dotnet format --verify-no-changes --severity warn` to measure.
2. Apply the automatic, safe fixes first in their own commit, with no functional changes:
   `dotnet format whitespace`, then `dotnet format style`.
3. Renames (IDE1006) per project or folder, with the IDE refactoring tool (it updates
   references). Review the public API: renaming breaks consumers.
4. Enable `TreatWarningsAsErrors` when the project reaches zero warnings.
5. Meanwhile, temporarily lower the severity of a rule in an `.editorconfig` section for that
   folder, with a comment and a tracking reference.

## Exceptions per folder or project

```ini
# Generated code: not analyzed.
[**/Migrations/**.cs]
generated_code = true

# Native interop keeps the native names.
[**/Interop/**.cs]
dotnet_diagnostic.IDE1006.severity = none
dotnet_diagnostic.CA1707.severity = none
```

- Generated code (`*.g.cs`, `*.Designer.cs`, migrations): `generated_code = true`; it is not
  edited by hand.
- Test projects: `Directory.Build.targets` already disables CA1707 and CS1591.
- Every exception carries an English comment with the reason.
