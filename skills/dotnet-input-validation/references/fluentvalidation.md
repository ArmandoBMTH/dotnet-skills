# FluentValidation 12 on .NET 10

FluentValidation is licensed under Apache-2.0 (verified for 12.2.0). Version 12 targets
`net8.0` and runs on `net10.0`.

## Contents
- [Installation](#installation)
- [Writing validators](#writing-validators)
- [Error codes and messages](#error-codes-and-messages)
- [Collections and nested objects](#collections-and-nested-objects)
- [Conditional and cross-field rules](#conditional-and-cross-field-rules)
- [Asynchronous rules](#asynchronous-rules)
- [Adapter to Result](#adapter-to-result)
- [Registration and lifetimes](#registration-and-lifetimes)
- [Localization](#localization)
- [What not to use](#what-not-to-use)

## Installation

```xml
<ItemGroup>
  <PackageVersion Include="FluentValidation" Version="12.2.0" />
  <PackageVersion Include="FluentValidation.DependencyInjectionExtensions" Version="12.2.0" />
</ItemGroup>
```

Pin exact versions in Central Package Management and check the license of every new version
with the `check-licenses.sh` script of the `csharp-design-patterns` skill before upgrading.

## Writing validators

- **One validator per input type** (request, command, message, form model), named
  `<Input>Validator`, in the same library as the input type so that clients can share it.
- **Shape rules only**: required, length, range, format, closed sets, item counts, cross-field
  consistency. No database, no HTTP, no clock unless injected (`TimeProvider`).
- **Limits from one place**: `DbFieldLengths` (the `entity-framework-core` skill) or constants of
  the contract.
- Validators are stateless and safe to reuse; build rules in the constructor only.

```csharp
public sealed class RegisterCustomerRequestValidator : AbstractValidator<RegisterCustomerRequest>
{
    public RegisterCustomerRequestValidator(TimeProvider timeProvider)
    {
        RuleFor(request => request.FullName).SingleLineText(DbFieldLengths.FullName);
        RuleFor(request => request.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode("Customer.EmailRequired")
            .Email();
        RuleFor(request => request.Phone).E164PhoneNumber();
        RuleFor(request => request.Country).NotEmpty().IsoCountryCode(SupportedCountries.All);
        RuleFor(request => request.BirthDate)
            .Must(birthDate => birthDate <= DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime))
            .When(request => request.BirthDate is not null)
            .WithErrorCode("Customer.BirthDateInFuture")
            .WithMessage("The birth date cannot be in the future.");
    }
}
```

`Cascade(CascadeMode.Stop)` stops the rules of **one property** at the first failure ("required"
before "format"); the other properties are still validated, so the client gets every error.

## Error codes and messages

| Situation | Code produced by the adapter |
|---|---|
| `WithErrorCode("Customer.EmailRequired")` | `Customer.EmailRequired` (explicit codes must not end in `Validator`: that suffix marks FluentValidation's default codes) |
| Reusable rule of `RuleBuilderExtensions` | `Format.Email`, `Text.TooLong`, ... |
| Built-in rule without a code | `<Prefix>.<Path without indexes>.<Rule>`, for example `RegisterCustomerRequest.Email.NotEmpty` |

- The default codes of FluentValidation are validator names (`NotEmptyValidator`); the adapter
  replaces them with the generated form so that codes are unique and stable.
- Codes never contain collection indexes; the property path does (`lines[3].quantity`).
- Some default messages include the entered value (`InclusiveBetween`, `ExclusiveBetween` and
  `IsInEnum`
  end with "You entered 0.", and `IsInEnum` quotes the value; verified with 12.2.0); use `WithMessage` without `{PropertyValue}`
  for fields that may contain personal data.

## Collections and nested objects

```csharp
RuleFor(request => request.Lines)
    .NotEmpty().WithErrorCode("Order.LinesRequired")
    .Must(lines => lines.Count <= 200).WithErrorCode("Order.TooManyLines").WithMessage("An order accepts at most 200 lines.");
RuleForEach(request => request.Lines).SetValidator(new OrderLineRequestValidator());
RuleFor(request => request.ShippingAddress).SetValidator(new AddressValidator());
```

- Check the **count** before validating items: validating a million items is itself a denial of
  service.
- `SetValidator` reuses a child validator; `ChildRules` defines inline rules.
- Duplicates in a collection (same product twice) are a shape rule:
  `Must(lines => lines.DistinctBy(line => line.ProductCode).Count() == lines.Count)`.

## Conditional and cross-field rules

```csharp
RuleFor(request => request.EndDate)
    .GreaterThanOrEqualTo(request => request.StartDate)
    .WithErrorCode("Period.EndBeforeStart");

When(request => request.PaymentMethod == PaymentMethod.BankTransfer, () =>
{
    RuleFor(request => request.Iban).NotEmpty().Must(InputFormats.IsIban).WithErrorCode("Format.Iban");
});
```

`InputFormats` (in `assets/code`) holds the format checks shared by FluentValidation, DataAnnotations
attributes and view models; see [formats-and-standards.md](formats-and-standards.md).

## Asynchronous rules

- `MustAsync`, `CustomAsync` and `WhenAsync` make the validator asynchronous. Calling
  `Validate` (synchronous) on it throws `AsyncValidatorInvokedSynchronouslyException`
  (verified with 12.2.0).
- Blazor form validation is synchronous: shared validators used in forms must not have async rules.
- Prefer to keep validators synchronous and move I/O checks to the handler (state rules). If a
  rule really needs I/O (calling a partner to validate an account number), keep it in a separate
  server-only validator and always call `ValidateAsync`.

## Adapter to Result

`FluentValidationResultExtensions` in `assets/code`:

```csharp
// Validate and convert in one call: Result<T> with every error, JSON paths, stable codes.
Result<CreateOrderRequest> validated = await validator.ValidateToResultAsync(request, cancellationToken: cancellationToken);

// Or convert an existing ValidationResult.
ValidationResult validationResult = await validator.ValidateAsync(command, cancellationToken);
Result result = validationResult.ToResult(codePrefix: nameof(CreateOrderCommand));
```

From there, the error travels like any other `Error.Validation`: `ToValidationProblem` for HTTP,
dead-letter reason for messages, `ApplyServerErrors` for Blazor forms. The same validator produces
the same codes on every channel: the generated prefix is the name of the validated type.

Property paths:

- `ToResult(codePrefix)` writes camel-case JSON paths (`ID` → `id`, `IOStream` → `ioStream`), with
  the same conversion System.Text.Json uses.
- `ToResult(codePrefix, namingPolicy)` uses another policy (`JsonNamingPolicy.SnakeCaseLower`) or,
  with `null`, keeps the CLR names; the endpoint filter passes the policy of
  `ConfigureHttpJsonOptions` automatically.
- A member renamed with `[JsonPropertyName("customer_ref")]` is invisible to the validator: name it
  in the rule, `RuleFor(request => request.CustomerReference).NotEmpty().OverridePropertyName("customer_ref")`
  (`OverridePropertyName` follows a rule and renames the property for every rule of that `RuleFor`).
  The naming policy is applied to overridden names too: with camel case, an override must already
  start in lowercase (`customer_ref` stays, `SKU` becomes `sku`). For contracts whose JSON names keep
  uppercase letters, call `ToResult(codePrefix, namingPolicy: null)` and override every name.

## Registration and lifetimes

```csharp
builder.Services.AddValidatorsFromAssemblyContaining<CreateOrderRequestValidator>();
```

- The default lifetime is **scoped** (verified with 12.2.0); pass `ServiceLifetime.Singleton`
  only when no validator in the assembly depends on scoped services.
- Validators with dependencies (`TimeProvider`, options) receive them through the constructor.
- Name collisions: FluentValidation defines `FluentValidation.IValidator<T>`; if the application
  also defines its own `IValidator<T>` (the hand-written contract of the `csharp-result-pattern`
  skill), use one of them per solution, or alias the namespace.

## Localization

- FluentValidation ships translated default messages and selects them from
  `CultureInfo.CurrentUICulture`.
- For your own messages, use `WithMessage(_ => localizer["Customer.EmailRequired"])` with
  `IStringLocalizer`, keyed by the error code.
- Clients that translate on their side use `errorCodes`, not the message text.

## What not to use

| Item | Why | Instead |
|---|---|---|
| `FluentValidation.AspNetCore` automatic validation (`AddFluentValidationAutoValidation`) | Its authors no longer recommend it for new projects and no longer support the package (last version 11.3.1, up to `net6.0`) | `ValidationEndpointFilter<T>`, the command decorator or explicit calls |
| `ValidateAndThrow` / `ValidationException` for client input | Exceptions as control flow; a second error format | `ValidateToResultAsync` |
| Database queries in `MustAsync` | Race conditions, hidden I/O, untestable validators | State rules in the handler + unique index |
