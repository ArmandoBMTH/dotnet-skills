# Sources

Official documentation and standards consulted (December 2026), plus the behavior verified by
building and running code with the .NET 10 SDK (10.0.404).

## Microsoft

- [What's new in ASP.NET Core in .NET 10](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0) — `AddValidation()`, source-generated validation, `DisableValidation()`.
- [Filters in Minimal API apps](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/min-api-filters) — `IEndpointFilter`, used by `ValidationEndpointFilter<T>`.
- [Blazor forms validation](https://learn.microsoft.com/en-us/aspnet/core/blazor/forms/validation?view=aspnetcore-10.0) — nested validation with `AddValidation()`, model types in `.cs` files, experimental `[ValidatableType]`/`[SkipValidation]`.
- [Routing: route constraints](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/routing?view=aspnetcore-10.0) — "Don't use constraints for input validation"; invalid input produces 404.
- [Model validation in ASP.NET Core MVC and Razor Pages](https://learn.microsoft.com/en-us/aspnet/core/mvc/models/validation) — `ModelState`, `[ApiController]`, client-side validation.
- [Output caching middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/output?view=aspnetcore-10.0) — default policy, cache key, `SetVaryByQuery`.
- [HybridCache library](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid) — keys, `MaximumKeyLength`, `MaximumPayloadBytes`, entry flags.
- [Options pattern: options validation](https://learn.microsoft.com/en-us/dotnet/core/extensions/options#options-validation) and [compile-time options validation](https://learn.microsoft.com/en-us/dotnet/core/extensions/options-validation-generator) — `ValidateOnStart`, `[OptionsValidator]`.
- [System.Text.Json: missing and unmapped members, required properties, nullable annotations](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/missing-members).
- [Best practices for regular expressions in .NET](https://learn.microsoft.com/en-us/dotnet/standard/base-types/best-practices-regex) and [.NET regular expression source generators](https://learn.microsoft.com/en-us/dotnet/standard/base-types/regular-expression-source-generators).
- [CommunityToolkit.Mvvm ObservableValidator](https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/observablevalidator).

## Libraries

- [FluentValidation documentation](https://docs.fluentvalidation.net/) — built-in validators, error codes, collections, async rules,
  [ASP.NET Core integration](https://docs.fluentvalidation.net/en/latest/aspnet.html) ("We no longer recommend using this approach for new projects").
- [NJsonSchema](https://github.com/RicoSuter/NJsonSchema), [libphonenumber-csharp](https://github.com/twcclegg/libphonenumber-csharp), [HtmlSanitizer](https://github.com/mganss/HtmlSanitizer), [CsCheck](https://github.com/AnthonyLloyd/CsCheck).
- nuget.org `.nuspec` files of every version listed in [libraries.md](libraries.md), including `JsonSchema.Net` 9.7.1 (`OSMFEULA.txt`).

## OWASP

- [Input Validation Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Input_Validation_Cheat_Sheet.html) — allow-lists, syntactic and semantic validation, Unicode.
- [Mass Assignment Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Mass_Assignment_Cheat_Sheet.html).
- [Authentication Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html) — password length and composition.
- [CSV Injection](https://owasp.org/www-community/attacks/CSV_Injection).
- [OWASP API Security Top 10 2023](https://owasp.org/API-Security/editions/2023/en/0x11-t10/) — API3 (object property level authorization), API4 (resource consumption), API10 (unsafe consumption of APIs).

## Standards

- RFC 5321 and RFC 5322 (email), RFC 3696 erratum 1690 (address length), RFC 6531 (internationalized email), Unicode UTS #46 (IDNA mapping).
- ITU-T E.164 (international public telecommunication numbering plan).
- ISO 4217 (currency codes), ISO 3166-1 (country codes), ISO 13616 (IBAN) and ISO 7064 (check characters).
- IETF BCP 47 (language tags), IANA time zone database.
- ISO 8601 and RFC 3339 (dates and times), RFC 9562 (UUIDs), RFC 3986 (URIs).
- RFC 9457 (Problem Details for HTTP APIs), RFC 9110 (HTTP semantics).
- Unicode Standard Annex #15 (normalization forms), CVE-2021-42574 (bidirectional control characters).
- NIST SP 800-63B, revision 4 (passwords).
- CloudEvents 1.0 (event envelope attributes).

## Verified by building and running (.NET 10 SDK 10.0.404)

| Fact | Where it is used |
|---|---|
| Built-in Minimal API validation returns CLR-name keys (`Child.Email`) | [http-requests.md](http-requests.md#verified-behavior) |
| Strict JSON failures return 400 without `errors`; route constraints return 404 | [http-requests.md](http-requests.md#verified-behavior) |
| `[ValidatableType]` fails the build with ASP0029 | [http-requests.md](http-requests.md#built-in-validation-in-minimal-apis-net-10) |
| `^abc$` matches `"abc\n"`; `\z` does not | [formats-and-standards.md](formats-and-standards.md#regular-expressions) |
| `EmailAddressAttribute` and `MailAddress.TryCreate` accept display names and spaces | [formats-and-standards.md](formats-and-standards.md#email-addresses) |
| FluentValidation 12: default codes, paths, scoped registration, async-on-sync exception | [fluentvalidation.md](fluentvalidation.md) |
| HybridCache: long keys bypass the cache, large payloads are not stored, `null` is cached, `DisableUnderlyingData` | [caching.md](caching.md#verified-behavior) |
| `ValidateOnStart` throws `OptionsValidationException` at startup | [other-boundaries.md](other-boundaries.md#configuration-options) |
| Abstract `[JsonPolymorphic]` bodies: unknown `$type` → 400; missing or misplaced `$type` → `NotSupportedException` and 500 | [http-requests.md](http-requests.md#polymorphic-json) |
| `ConfigureHttpJsonOptions` does not apply to MVC; `AddJsonOptions` strict settings produce `$.x` keys | [http-requests.md](http-requests.md#strict-json) |
| `IdnMapping` silently removes zero-width and soft-hyphen characters and maps full-width letters and ideographic dots | [formats-and-standards.md](formats-and-standards.md#email-addresses) |
| `Uri.TryCreate` accepts leading or trailing whitespace and line feeds | [formats-and-standards.md](formats-and-standards.md#urls) |
| Blazor `DataAnnotationsValidator` validates nested members only with `AddValidation()` and `[ValidatableType]` on the root model | [ui-requests.md](ui-requests.md#blazor) |
| `AddValidation()` from two call sites: CS8785 and validation silently disabled | [http-requests.md](http-requests.md#built-in-validation-in-minimal-apis-net-10) |
| Undefined numeric enum values bind with the default converter | [http-requests.md](http-requests.md#strict-json) |
| FluentValidation `Matches("^A$")` accepts `"A\n"` | [formats-and-standards.md](formats-and-standards.md#regular-expressions) |
| Every class in `assets/code` builds with the analyzers of `csharp-coding-standards` and warnings as errors; every test in `assets/tests` passes | [SKILL.md](../SKILL.md) |
