# Declarations: variables, fields, properties, constructors and inheritance

Sources: *Common C# code conventions*, *.NET Runtime C# Coding Style*, the Framework Design
Guidelines (properties, fields, constructors, extensibility, sealing, protected members),
*Primary constructors* and the C# 14 `field` keyword.

## Contents
- [Local variables and var](#local-variables-and-var)
- [Object and collection creation](#object-and-collection-creation)
- [Modifiers](#modifiers)
- [Fields](#fields)
- [Constants and static values](#constants-and-static-values)
- [Properties](#properties)
- [The field keyword (C# 14)](#the-field-keyword-c-14)
- [Injected dependencies](#injected-dependencies)
- [Constructors and initialization](#constructors-and-initialization)
- [Classes, records and structs](#classes-records-and-structs)
- [Inheritance](#inheritance)
- [Nullability](#nullability)

## Local variables and var

Use `var` only when the type is apparent on the right-hand side: `new`, an explicit cast or a
literal. Otherwise write the type. Do not infer the type from the method name.

```csharp
// Apparent: new.
var lines = new List<OrderLine>();

// Apparent: cast.
var total = (decimal)rawTotal;

// Not apparent.
Order? order = await repository.FindAsync(id, cancellationToken);

// Built-in type: explicit.
int attempts = 0;
```

- Use `var` for LINQ query variables (projections and anonymous types) and for the control
  variable of a `for` loop.
- In `foreach`, write the element type: `foreach (OrderLine line in order.Lines)`.
  Careful: changing `var` to `IEnumerable<T>` on an `IQueryable` query changes where it runs.
- Do not use `var` instead of `dynamic`.
- One declaration per line; declare the variable close to its first use.
- Language keywords for types: `string`, `int`, `nint`, not `String`, `Int32` (in calls too:
  `int.Parse`, not `Int32.Parse`).
- `int` rather than unsigned types unless the domain requires them.

## Object and collection creation

- Target-typed `new()` when the type is written on the left: `Dictionary<string, Order> cache = new();`.
  Not in assignments where the type was declared on another line.
- Object initializers: `new OrderLine { Sku = sku, Quantity = quantity }`.
- Collection expressions to initialize any collection: `List<string> codes = [];`,
  `int[] primes = [2, 3, 5];`, `return [.. items.Select(Map)];`.

## Modifiers

- Always explicit accessibility, even when it is the default (`private int _count;`,
  `internal sealed class`), except for interface members (IDE0040 with
  `for_non_interface_members`).
- Order: accessibility first, then `static`, `extern`, `new`, `virtual`/`abstract`/`sealed`/
  `override`, `readonly`, `unsafe`, `required`, `volatile`, `async` (IDE0036):
  `public static readonly`, `protected abstract`, `private static async`.
- The smallest accessibility needed: `private` by default, `internal` for what only the assembly
  uses, `public` only for the project's API.
- `file` for helper types used by a single file (generators, local adapters).

## Fields

- At the top of the type, before constructors and properties.
- `readonly` whenever they are not reassigned outside the constructor (IDE0044).
- **No** `public` or `protected` instance fields: use properties (CA1051).
- **Do not** assign mutable instances to `public static readonly` fields (anyone could modify
  them): expose copies or immutable types (`FrozenSet<T>`, `ImmutableArray<T>`).
- `System.Threading.Lock` for synchronization (`private readonly Lock _gate = new();`), not
  `object` (IDE0330).

```csharp
public sealed class OrderNumberGenerator(TimeProvider timeProvider)
{
    private const string Prefix = "SO";

    private static readonly CompositeFormat s_numberFormat = CompositeFormat.Parse("{0}-{1:yyyyMMdd}-{2:D6}");

    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly Lock _gate = new();
    private DateOnly _currentDay;
    private int _sequence;
```

## Constants and static values

- `const` for values that never change (`MaxLines`, `Prefix`). In a public API that other
  assemblies compile against, a `const` is copied into the caller: if it can change between
  versions, use `public static readonly`.
- A `private`/`internal static readonly` that could be `const` → `const` (CA1802).
- Initialize static fields inline, not in static constructors.
- Prefer an `enum` to a group of related integer constants.
- Magic numbers: if the value has a business meaning, give it a name (`MaxDiscountRate`);
  `0`, `1` or `100` that are obvious from context can stay as literals.

## Properties

| Need | Declaration |
|---|---|
| Read-only, assigned in the constructor | `public decimal Total { get; }` |
| Computed | `public decimal Total => Quantity * UnitPrice;` |
| Settable only when the object is created | `public string Sku { get; init; }` |
| Required when the object is created | `public required string Sku { get; init; }` |
| Modifiable only inside the type | `public OrderStatus Status { get; private set; }` |
| Public read/write (DTOs, options, anemic entities) | `public string? Notes { get; set; }` |
| With validation or normalization | `field` (C# 14), see the next section |
| Exposed collection | `public IReadOnlyList<OrderLine> Lines => _lines;` |

Property design rules (Framework Design Guidelines):

- Get-only if the caller must not change the value. Never set-only properties or a `set` with
  broader accessibility than the `get`.
- Sensible defaults; properties can be set in any order.
- A `get` does not throw exceptions or do expensive work (I/O, queries): that is a method.
- If the `set` throws, keep the previous value.
- Collections: no public `set` (CA2227); never return `null`, return an empty collection. Do not
  return a new array on every `get`.
- `required` instead of constructors to force property initialization (C# documentation
  convention). Combine it with `init`.
- Expression body (`=>`) on one-line computed properties.

## The field keyword (C# 14)

`field` accesses the backing field generated by the compiler: add validation or normalization
without declaring the field by hand.

```csharp
public required int Quantity
{
    get;
    init => field = value > 0
        ? value
        : throw new ArgumentOutOfRangeException(nameof(value), value, "Quantity must be positive.");
}

public string? Notes
{
    get;
    set => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
```

- Use it instead of `private T _x;` + a full property when the field exists only for that property.
- If the type already has a member named `field`, the name becomes ambiguous: rename it (or use
  `@field` / `this.field`).
- IDE0360 suggests going back to `{ get; set; }` when the accessor only reads or assigns `field`.
- EF Core 10 maps it like any auto-implemented property (field `<Notes>k__BackingField`,
  verified with SQLite).

## Injected dependencies

Three valid forms; choose by the size of the class:

| Case | Form | Example |
|---|---|---|
| Small class (service, handler, typed HTTP client) | Primary constructor; use the parameters directly | `PlaceOrderHandler(IOrderRepository repository, ...)` |
| Large class, or a guarantee that it is not reassigned is needed | Primary constructor + `private readonly _camelCase` fields | `private readonly TimeProvider _timeProvider = timeProvider;` |
| The constructor validates or computes something with the dependencies | Classic constructor with `_camelCase` fields | `_options = options.Value;` after validating |

```csharp
// Small type: parameters are used directly.
public sealed class CarrierClient(HttpClient httpClient)
{
    public Task<string> PingAsync(CancellationToken cancellationToken) =>
        httpClient.GetStringAsync(new Uri("ping", UriKind.Relative), cancellationToken);
}

// Larger type: parameters are stored in readonly fields and not used anywhere else.
public sealed class DiscountCalculator(IDiscountPolicyProvider policyProvider, TimeProvider timeProvider)
{
    private readonly IDiscountPolicyProvider _policyProvider = policyProvider;
    private readonly TimeProvider _timeProvider = timeProvider;
}
```

- Primary constructor parameters are **parameters**: `camelCase`, no `_`, they can be
  reassigned and they are not members (`this.repository` does not exist).
- If you assign a parameter to a field **and** also use it in a method, the compiler creates two
  copies and warns with CS9124: use only one of the two.
- Null checks on dependencies: unnecessary with the DI container and `Nullable` enabled;
  required in public libraries (`ArgumentNullException.ThrowIfNull`).
- `ILogger<T>` with the type that logs; `TimeProvider` instead of `DateTime.UtcNow` so time can
  be tested.

## Constructors and initialization

- Simple constructors with minimal work; no I/O and no calls to virtual members.
- Throw exceptions from the constructor when the arguments are invalid
  (`ArgumentException.ThrowIfNullOrWhiteSpace(number)`); never from a static constructor.
- If construction is not a plain "create with these values", use a named static factory method
  (`Order.Create`, `Money.FromMinorUnits`).
- Parameters that only set a property have the same name as the property, in camelCase.
- Explicitly declare the public parameterless constructor if the class needs one; avoid it in structs.
- A `private` parameterless constructor for persistence frameworks carries a comment that
  explains it (it is a non-obvious why).

## Classes, records and structs

| Use | When |
|---|---|
| `sealed class` | By default in application code (CA1852 for internal types) |
| Unsealed `class` | Designed for inheritance, with documented `virtual`/`abstract` members |
| `record` / `sealed record` | Immutable data with value equality: DTOs, messages, value objects |
| `record struct` / `readonly struct` | Small (≤16 bytes), immutable, short-lived values |
| `static class` | Only static members: extensions, mappings, constants (CA1052) |
| `interface` | A contract with several implementations or a testing boundary |
| `abstract class` | Shares implementation between derived types and allows adding members without breaking them |

- Positional records: PascalCase parameters (they are public properties). Records with a body:
  `required`/`init` properties.
- Never a `record` for EF Core entities (value equality breaks change tracking).
- One top-level type per file; the file is named after the type (`Order.cs`,
  ``DocumentExporter`1`` → `DocumentExporter.cs`). A non-generic type and its generic counterpart with
  the same name may share the file ([layout-and-language.md](layout-and-language.md#files-and-namespaces)).

## Inheritance

- Do not seal a class of a **public library** without a reason (FDG); in **application code**,
  seal what was not designed for inheritance (rule 19 of the runtime style, CA1852).
- Do not declare `protected` or `virtual` members on sealed types.
- `protected` members = API for derived types: document them like public ones and name them in
  PascalCase. Share state through `protected` properties, not fields.
- Consider `sealed override` on members you override that must not change again.
- Call the base constructor from the primary constructor: `: DocumentExporter<OrderDto>()` or
  `: BankAccount(accountId, owner)`. Do not use parameters you already passed to the base constructor
  in the derived type (it would create copies of the state; the compiler warns).
- `base.Method()` only when the derived type extends the behavior; document whether derived
  types must call it.
- Template method: a non-virtual public method that calls `protected abstract`/`virtual` steps
  (see `DocumentExporter<TRow>` in the examples).
- Events on unsealed classes: `protected virtual void OnEventName(TEventArgs e)`.

## Nullability

- `<Nullable>enable</Nullable>` in every project; `T?` only where `null` is a valid, documented
  value ("or <see langword="null"/> if...").
- `is null` / `is not null`, not `== null` (`==` can be overloaded; IDE0041 covers `ReferenceEquals`).
- `ArgumentNullException.ThrowIfNull(x)` and `ArgumentException.ThrowIfNullOrWhiteSpace(s)`
  instead of `if (x == null) throw ...`.
- The `!` operator only with a comment that justifies why it cannot be null.
- `?.` and `??` for chaining; C# 14 allows null-conditional assignment: `customer?.Notes = text;`.
