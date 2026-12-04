# Naming

Sources: *C# identifier naming rules and conventions*, *.NET Runtime C# Coding Style* and the
*Framework Design Guidelines* (capitalization, general conventions, names of types, members,
parameters, namespaces and resources). Links in [sources.md](sources.md).

## Contents
- [General principles](#general-principles)
- [Capitalization and acronyms](#capitalization-and-acronyms)
- [Compound words](#compound-words)
- [Namespaces and assemblies](#namespaces-and-assemblies)
- [Types](#types)
- [Fields by accessibility and use](#fields-by-accessibility-and-use)
- [Properties](#properties)
- [Methods](#methods)
- [Parameters and local variables](#parameters-and-local-variables)
- [Events](#events)
- [Enums](#enums)
- [Collections](#collections)
- [Generics](#generics)
- [Tests](#tests)
- [Resources and user-facing text](#resources-and-user-facing-text)
- [What each rule detects](#what-each-rule-detects)

## General principles

- **Always English.** Identifiers in English, with ASCII letters; no accented letters and no
  mixed-language names such as `GetCliente`. Choose the name by its meaning in the
  domain, in English.
- **Clarity over brevity**: `customerRepository`, not `custRepo`; `index` in a long loop, `i`
  only in short, obvious loops.
- **No abbreviations or contractions** except universal ones (`Id`, `Url`, `Html`, `Xml`,
  `IO`, `Utc`). No `Calc`, `Mgr`, `Svc`, `Qty`, `Desc`, `Tmp`.
- **No Hungarian notation** (`strName`, `iCount`, `bIsValid`, `objOrder`) and no `m_` prefix:
  the compiler already knows the type. The name states the meaning, not the type
  (`iterations`, not `inputInt`).
- **No underscores to separate words** outside the field prefixes (`_`, `s_`, `t_`) and test
  names. Never two consecutive underscores (reserved for the compiler).
- **Do not make names differ only by case** (`Order` and `order` as members of the same type):
  other .NET languages are case-insensitive (CA1708).
- **Avoid keywords of other languages** as public names (`Error`, `Next`, `Shared`, `Step`):
  CA1716. If it is the correct domain name, suppress with a justification.
- **New versions of an API**: a numeric suffix or a new meaningful name; never `Ex`, `New` or
  `2` without a reason (`ParseV2` only if `V2` is the name of the standard).

## Capitalization and acronyms

| Case | Rule | Correct | Incorrect |
|---|---|---|---|
| Two-letter acronym | Both uppercase in PascalCase; both lowercase at the start of camelCase | `IOStream`, `ioStream`, `UIElement`, `IPAddress` | `IoStream`, `iOStream`, `IpAddress` |
| Acronym of 3+ letters | Like a word | `HtmlParser`, `XmlReader`, `JsonOptions`, `htmlParser` | `HTMLParser`, `XMLReader` |
| `Id`, `Ok` | Not two-letter acronyms: written as words | `CustomerId`, `Ok` | `CustomerID`, `OK` |
| Brand with its own casing | Respect the brand in namespaces only | `MyApp.iOS` | — |

## Compound words

A closed-form compound word in English is treated as a single word:

| Use | Do not use |
|---|---|
| `Callback`, `Endpoint`, `Metadata`, `Namespace`, `Placeholder`, `Hashtable`, `Email`, `Gridline` | `CallBack`, `EndPoint`, `MetaData`, `NameSpace`, `PlaceHolder`, `HashTable`, `EMail` |
| `FileName`, `UserName`, `WhiteSpace`, `SignIn`, `SignOut`, `LogOn`, `LogOff` | `Filename`, `Username`, `Whitespace`, `SignOn`, `LogIn`, `LogOut` |
| `Canceled`, `Indexes`, `Writable` | `Cancelled`, `Indices`, `Writeable` |

## Namespaces and assemblies

- Format `<Company>.<Product>[.<Area>][.<Subarea>]` in PascalCase: `MyApp.Sales.Application`.
- Organize by technology or feature, not by the org chart.
- Plural when it groups several types of the same concept (`MyApp.Sales.Orders`), except brands
  and acronyms.
- **Do not** use the same name for a namespace and a type inside it (`Order` inside
  `MyApp.Sales.Order`).
- **Do not** create types with generic names that clash with the framework (`Task`, `Action`,
  `Thread`, `Monitor`, `Element`, `Node`, `Log`, `Message`).
- The namespace matches the folder (IDE0130, `dotnet_style_namespace_match_folder`).
- Assembly name = root namespace of the project: `MyApp.Sales.Infrastructure.dll`.

## Types

| Type | Rule | Example |
|---|---|---|
| Class, struct, record | Noun or noun phrase; no `C` prefix | `Order`, `ShippingQuote`, `DiscountCalculator` |
| Interface | Adjective or noun with an `I` prefix; an interface/class pair differs only by the `I` | `IComparable`, `IOrderRepository` → `OrderRepository` |
| Derived class | Consider ending with the base class name | `OrderCsvDocumentExporter : DocumentExporter<T>` |
| Attribute | `Attribute` suffix | `AuditedAttribute` (used as `[Audited]`) |
| Exception | `Exception` suffix | `OrderNotFoundException` |
| Event data | `EventArgs` suffix | `DocumentExportedEventArgs` |
| Event delegate | `EventHandler` suffix (better: use `EventHandler<T>`) | — |
| Other delegate | `Callback` suffix; better `Func<>`/`Action<>` | `RetryCallback` |
| Custom collection | `Collection` suffix (`Dictionary` for dictionaries) | `OrderLineCollection` |
| Stream | `Stream` suffix | `EncryptedStream` |
| Static extensions class | `<Concept>Extensions` or a feature name (`OrderMappings`) | `StringExtensions` |
| DTO / read model | Role suffix, consistent across the solution | `OrderDto`, `CreateOrderRequest`, `OrderResponse` |
| Options (Options pattern) | `Options` suffix | `SmtpOptions` |

Forbidden suffixes: `Enum`, `Flag`, `Flags`, `Delegate`, `Impl`, `Ex`, and `Base` on types that
are not the public base of a hierarchy (CA1711). `Manager`, `Helper` and `Util` usually hide
mixed responsibilities: name by what it does (`PriceCalculator`, not `PriceHelper`).

## Fields by accessibility and use

| Field | Style | Example |
|---|---|---|
| `private`/`internal` instance | `_camelCase` | `private int _sequence;` |
| `private readonly` with an injected dependency | `_camelCase` | `private readonly IOrderRepository _repository;` |
| `private`/`internal` `static` or `static readonly` | `s_camelCase` | `private static readonly CompositeFormat s_numberFormat` |
| `[ThreadStatic]` | `t_camelCase` | `[ThreadStatic] private static StringBuilder? t_buffer;` |
| `const` (any accessibility) | PascalCase | `private const int MaxRetries = 3;` |
| `public static readonly` (predefined instances) | PascalCase | `public static readonly Money Zero` |
| `protected` instance | Avoid it: use a `protected` property | `protected IClock Clock { get; }` |
| `public` instance | Forbidden except in interop structs (CA1051) | — |

- The `s_`/`t_` convention is the one used by the .NET runtime and documentation; it is not the
  Visual Studio default, which is why the `.editorconfig` declares it explicitly.
- `t_` cannot be expressed in `.editorconfig` (it cannot detect `[ThreadStatic]`): IDE1006 will
  ask for `s_`. Suppress it on that field with a justification:

```csharp
#pragma warning disable IDE1006 // Thread-static fields use the t_ prefix (.NET runtime convention).
[ThreadStatic]
private static StringBuilder? t_buffer;
#pragma warning restore IDE1006
```

- Primary constructor parameters do **not** take `_`: they are parameters (`camelCase`).
- A field used by a derived class is not renamed: if the derived class needs it, the base class
  exposes a `protected` property (PascalCase), not the field.

## Properties

- Noun, noun phrase or adjective: `Total`, `ShippingAddress`, `IsActive`.
- Booleans phrased affirmatively, with `Is`/`Can`/`Has` only when it adds value: `CanSeek`,
  `IsEnabled`, `HasLines`; never negative (`IsNotValid`, `CantSeek`).
- Collections in plural: `Lines`, not `LineList` or `LineCollection`.
- It can have the same name as its type: `public OrderStatus Status` or `public Color Color`.
- Do not create a property with the same name as a `Get` method (`Total` and `GetTotal()`): CA1721.

## Methods

- Verb or verb phrase: `Calculate`, `AddLine`, `SendConfirmationAsync`, `TryPlace`.
- `Async` at the end of every method that returns an awaitable type (`Task`, `Task<T>`,
  `ValueTask`, `ValueTask<T>`), whether or not it is `async`. Exceptions: task combinators
  (`WhenAll`, extensions on `Task<T>`), entry points (`Main`), test methods and
  overrides/implementations whose name is fixed by the framework.
- If the class already has an `XxxAsync` method from the event-based pattern, the new
  task-based method is named `XxxTaskAsync`.
- A method that starts an operation without returning it: `Start`, `Begin`, `Queue` (`StartPolling`).
- *Try* pattern: `bool TryXxx(..., out T result)`; *OrDefault* pattern: `FindOrDefault`.
- More method design rules in [methods-and-members.md](methods-and-members.md).

## Parameters and local variables

- `camelCase`, descriptive, named by meaning and not by type: `customerId`, not `guid1`.
- `value`, `item` or `left`/`right` only when there is no meaning beyond the type.
- When overriding or implementing, use the same parameter names as the base declaration
  (CA1725): named arguments depend on it.
- `cancellationToken` always with that name and as the last parameter.
- LINQ query variables with meaningful names (`activeCustomers`); anonymous type properties in
  PascalCase with aliases (`new { CustomerName = c.Name }`).
- Local constants in PascalCase: `const int MaxAttempts = 3;`.

## Events

- Verb or verb phrase in the present tense for "before" and in the past tense for "after":
  `Closing`/`Closed`, `Exporting`/`Exported`. Never `Before`/`After` prefixes.
- `EventHandler<TEventArgs>` type; arguments `object? sender, TEventArgs e`.
- The method that raises it: `protected virtual void OnExported(DocumentExportedEventArgs e)` in
  unsealed classes. Say "raise", not "fire"/"trigger", in comments too.

## Enums

- Singular for simple enums (`OrderStatus`), plural for `[Flags]` (`ShippingOptions`).
- No `Enum`/`Flags` suffixes and no prefixes on values (`Status.Active`, not
  `Status.StatusActive`: CA1712).
- A meaningful zero value: in simple enums, the default state (`Draft = 0`); in `[Flags]`,
  `None = 0` and powers of two for the rest.
- Assign values explicitly when they are persisted or serialized.

## Collections

- Property: plural of the item (`Lines`). Custom type: `<Item>Collection`.
- `ReadOnly` prefix on a read-only collection when a writable version exists.
- Never implementation suffixes (`OrderLinkedList`, `OrderHashtable`).

## Generics

- `T` when there is a single, self-explanatory parameter (`List<T>`).
- Descriptive names with a `T` prefix when there are several or the role is not obvious:
  `Dictionary<TKey, TValue>`, `IRepository<TEntity>`, `Result<TValue>`.
- You can reflect the constraint: `where TSession : ISession`.

## Tests

Convention from Microsoft's *Unit testing best practices*: three parts separated by
underscores, `MethodUnderTest_Scenario_ExpectedBehavior`:

```csharp
public void TryPlace_WithoutLines_ReturnsFalse()
public void AddLine_NonPositiveQuantity_ThrowsArgumentOutOfRangeException(int quantity)
```

- Test class: `<ClassUnderTest>Tests` (`OrderTests`); project: `<Project>.Tests`.
- `Directory.Build.targets` disables CA1707 and CS1591 in test projects only.
- `// Arrange`, `// Act`, `// Assert` sections are optional; omit them when the test is obvious.

## Resources and user-facing text

- Resource keys in PascalCase, descriptive, only letters, digits and `_`:
  `OrderNotFound`, `Validation_QuantityMustBePositive`.
- Exception messages for developers: English, a complete sentence ending with a period, no
  sensitive data. Text for end users: a localizable `.resx` resource.

## What each rule detects

| Rule | Detects |
|---|---|
| IDE1006 | Naming styles from `.editorconfig` (prefixes, casing) |
| CA1707 | Underscores in public identifiers |
| CA1708 | Names that differ only by case |
| CA1711 | `Enum`, `Flags`, `Ex`, `Impl`, `Delegate`... suffixes |
| CA1712 | Enum values prefixed with the type name |
| CA1714 / CA1717 | Plural for `[Flags]` / singular for simple enums |
| CA1715 | Interfaces without `I`, type parameters without `T` |
| CA1716 | Keywords of other languages |
| CA1721 | A property with the same name as a `Get` method |
| CA1725 | Parameter names different from the base declaration |
| STD003 / STD007 / STD008 | Non-ASCII identifiers, missing `Async`, Hungarian notation (skill script) |
