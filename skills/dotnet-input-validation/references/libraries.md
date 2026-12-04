# Libraries for input validation on .NET 10

Dependency policy (mandatory): only permissive, royalty-free licenses valid for commercial
software (MIT, Apache-2.0, BSD or another license in the permissive allow-list of the
`csharp-design-patterns` skill). Check the license of the **exact version** before adding or
updating a package with the `check-licenses.sh` script of that skill. `Microsoft.*` and `System.*`
packages stay on their **10.x** line: do not install 11.x versions in a `net10.0` project.

## Contents
- [Built into .NET 10](#built-into-net-10)
- [Allowed packages](#allowed-packages)
- [Forbidden or discouraged](#forbidden-or-discouraged)

## Built into .NET 10

| API | Use |
|---|---|
| `System.ComponentModel.DataAnnotations` | Attributes for simple rules; options validation; MVC and Blazor |
| `builder.Services.AddValidation()` (`Microsoft.Extensions.Validation`, part of ASP.NET Core 10) | Minimal API and Blazor validation with a source generator |
| `[OptionsValidator]` + `ValidateOnStart()` | Source-generated options validation |
| `System.Text.Json` options (`UnmappedMemberHandling`, `AllowDuplicateProperties`, `RespectNullableAnnotations`, `RespectRequiredConstructorParameters`, `NumberHandling`) | Strict deserialization |
| `SearchValues<T>`, `char.IsAscii*`, `Rune`, `string.Normalize`, `IdnMapping` | Fast, allocation-free format and text checks |
| `[GeneratedRegex]` | Regular expressions with a timeout, compiled at build time |

## Allowed packages

Versions and licenses read from the nuget.org `.nuspec` of each version, December 2026:

| Package | Version | License | Targets | Use |
|---|---|---|---|---|
| `FluentValidation` | 12.2.0 | Apache-2.0 | net8.0 | Validators with conditional, cross-field and collection rules |
| `FluentValidation.DependencyInjectionExtensions` | 12.2.0 | Apache-2.0 | net8.0 | `AddValidatorsFromAssemblyContaining` |
| `Microsoft.Extensions.Validation` | 10.0.15 | MIT | net10.0 | The validation of `AddValidation()` outside ASP.NET Core projects |
| `Microsoft.Extensions.Caching.Hybrid` | 10.11.1 | MIT | net10.0, net9.0, net8.0, netstandard2.1, netstandard2.0, net462 | `HybridCache` with key and payload limits |
| `CommunityToolkit.Mvvm` | 8.4.2 | MIT | net8.0, net8.0-windows10.0.17763, netstandard2.1, netstandard2.0 | `ObservableValidator` (`INotifyDataErrorInfo`) for MVVM apps |
| `NJsonSchema` | 11.6.2 | MIT | net8.0, netstandard2.0 | Validation against partner JSON Schemas (depends on `Newtonsoft.Json` and `Namotion.Reflection`, both MIT) |
| `libphonenumber-csharp` | 9.0.44 | Apache-2.0 | net10.0, net8.0, netstandard2.0 | Phone numbers against real numbering plans |
| `HtmlSanitizer` | 11.0.74 | MIT | net8.0, netstandard2.0 | Rich text from editors, after validation |
| `CsCheck` | 5.0.2 | Apache-2.0 | net10.0, net11.0 | Property-based tests |
| `Microsoft.Extensions.TimeProvider.Testing` | 10.11.1 | MIT | net10.0, net9.0, net8.0 | `FakeTimeProvider` in tests |
| `jquery-validation` / `jquery-validation-unobtrusive` (npm) | 1.22.1 / 4.0.0 | MIT | — | Client-side rules of MVC and Razor Pages |
| `Blazored.FluentValidation` | 2.2.0 | MIT | up to net8.0 | Optional; the asset component avoids the dependency |

"Targets" are the frameworks declared in the package; all of them can be used from `net10.0`.

## Forbidden or discouraged

| Package | Status | Reason | Instead |
|---|---|---|---|
| `JsonSchema.Net` 9.0.0 and later | ❌ Forbidden | The license changed from MIT (8.x) to the Open Source Maintenance Fee EULA (`OSMFEULA.txt`), which is not on the permissive allow-list | `NJsonSchema` (MIT) |
| `JsonSchema.Net` 8.0.5 and earlier | ⚠️ Discouraged | MIT, but frozen: upgrading means accepting the new license | `NJsonSchema` |
| `FluentValidation.AspNetCore` 11.3.1 | ⚠️ Discouraged | Automatic validation no longer recommended or supported by its authors; targets up to `net6.0` | `ValidationEndpointFilter<T>`, command decorator |
| `MassTransit` 9 and later, `NServiceBus` | ❌ Forbidden | Commercial licenses | `WolverineFx`, `Rebus` (MIT) or the transport SDK |
| `Microsoft.Extensions.*` / `System.*` 11.x | ❌ Not for net10.0 | They belong to .NET 11 | The 10.x line |

Several popular .NET libraries have moved to commercial or source-available licenses in major
versions. Read the license of each new major version before upgrading, even for packages listed
here.
