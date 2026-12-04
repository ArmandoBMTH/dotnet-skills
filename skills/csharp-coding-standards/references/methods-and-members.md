# Methods and other members

Sources: Framework Design Guidelines (member names, parameter design, overloading, events,
extension methods), *Task-based Asynchronous Pattern*, *Common C# code conventions* and the
C# 14 extension members documentation.

## Contents
- [Names and responsibility](#names-and-responsibility)
- [Asynchronous methods](#asynchronous-methods)
- [Try and OrDefault patterns](#try-and-ordefault-patterns)
- [Parameters](#parameters)
- [Overloads](#overloads)
- [Expression bodies and short methods](#expression-bodies-and-short-methods)
- [Local functions and lambdas](#local-functions-and-lambdas)
- [Extension members (C# 14)](#extension-members-c-14)
- [Events and delegates](#events-and-delegates)
- [Exceptions in signatures](#exceptions-in-signatures)
- [Static members](#static-members)

## Names and responsibility

- A PascalCase verb or verb phrase that states the effect: `AddLine`, `CalculateDiscount`,
  `SendConfirmationAsync`. `Get` for cheap reads, `Find` when the item may not exist, `Load`/`Fetch`
  for I/O, `Create`/`Build` to construct, `To` for conversions (`ToDto`), `Is`/`Can`/`Has` for
  predicates.
- A method does one thing at one level of abstraction; if the name needs "And"
  (`ValidateAndSave`), it is two methods.
- Private helper methods follow the same style; no prefixes or underscores.
- `static` when it does not use instance state (CA1822): it makes clear that it has no effect on
  the object.

## Asynchronous methods

- `Async` suffix on every method that returns `Task`, `Task<T>`, `ValueTask` or `ValueTask<T>`, and on methods that
  return `IAsyncEnumerable<T>` (`ReadAllAsync`), except wrappers that only decorate another stream (`Apply`).
- `async`/`await` for I/O. No `.Result`, `.Wait()` or `GetAwaiter().GetResult()` in asynchronous code.
- `CancellationToken cancellationToken` as the last parameter, with `= default` in public APIs,
  and pass it to every call.
- Return the `Task` directly (without `async`) only in one-line wrappers with no surrounding
  `using` or `try` (the `await` is needed for those blocks to work).
- `ConfigureAwait(false)` in reusable libraries; unnecessary in ASP.NET Core.
- `async void` only in UI event handlers.
- `ValueTask` only when the result is usually available synchronously and it was measured.
- Exempt from the suffix: task combinators (`WhenAll`, extensions on `Task<T>`), `Main`, test
  methods and members whose name is fixed by an external interface.

## Try and OrDefault patterns

```csharp
public bool TryPlace()
public static bool TryParse(string? text, [NotNullWhen(true)] out Money? money)
public Order? FindOrDefault(Guid id)
```

- `Try...` returns `bool` and does not throw for the expected case; the value goes in an `out`
  parameter with nullability attributes.
- If the failure needs to explain why, use the Result pattern (skill `csharp-result-pattern`).

## Parameters

- The most general type you need as input (`IEnumerable<T>`, `IReadOnlyCollection<T>` if you
  need `Count`), the most specific useful type as output.
- Order: main parameters first, options after, `CancellationToken` last.
- More than 3 or 4 related parameters → a parameter object (`record`) or an options object.
- An `enum` instead of a `bool` when the meaning is not obvious at the call site
  (`Export(format: ExportFormat.Csv)` is better than `Export(true)`); if you use a `bool`, call it
  with a named argument (`AddLine(sku, quantity: 2, unitPrice: 10m)`).
- Default values only if they are stable constants; changing them does not recompile callers.
- Validate public API arguments at the start with the framework `ThrowIf*` methods:
  `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrWhiteSpace`,
  `ArgumentOutOfRangeException.ThrowIfNegativeOrZero`.
- `out`/`ref` only for *Try* patterns or measured performance; `in`/`ref readonly` for large structs.
- Unused parameters: remove them (IDE0060) or discard them with `_` if an interface imposes the signature.

## Overloads

- The same parameter names in every overload, in the same order.
- The longest overload does the work; the short ones call it.
- Do not mix overloads and optional parameters for the same purpose.
- If only one overload is `virtual`, make it the most complete one.

## Expression bodies and short methods

- `=>` on methods, properties and operators that fit on a reasonable line and are a single
  expression. If you need several statements, use a block with braces.
- Braces always on `if`/`else`/`for`/`foreach`/`while`, even when the body is one line
  (IDE0011); never the statement on the same line as the `if` (IDE2001).
- `switch` expressions instead of `if`/`else` chains that return values:

```csharp
public decimal ShippingRate => Zone switch
{
    ShippingZone.Local => 0.05m,
    ShippingZone.National => 0.10m,
    _ => 0.20m,
};
```

## Local functions and lambdas

- Local functions in PascalCase, at the end of the method, `static` when they capture no state
  (IDE0062).
- `static` lambdas when they capture nothing (`Select(static line => line.Total)`, IDE0320).
- `Func<>`/`Action<>` instead of declaring custom delegates.
- Event handlers that are not removed later: a lambda.

## Extension members (C# 14)

`extension` blocks inside a non-nested, non-generic static class:

```csharp
public static class OrderMappings
{
    extension(Order order)
    {
        public OrderDto ToDto() => new(order.Id, order.Number, order.Status.ToString(), order.Total,
            [.. order.Lines.Select(ToLineDto)]);

        public bool IsEditable => order.Status == OrderStatus.Draft;
    }

    private static OrderLineDto ToLineDto(OrderLine line) => new(line.Sku, line.Quantity, line.UnitPrice);
}
```

- Container class: `<Concept>Extensions` or a feature name (`OrderMappings`,
  `RoutingExtensions`); avoid generic `Extensions` namespaces.
- The receiver is named like a parameter (`order`); the members, like regular members.
- Use them sparingly, on types you do not control or for mappings; do not extend `object`.
- Do not put extensions in the namespace of the extended type unless they are for an interface
  and must always be available.
- **Verified on SDK 10.0.404**: two non-generic `extension` blocks for different receivers in the
  same class (`extension(string)` and `extension(int)`) trigger a CA1708 false positive
  ("Members ... should differ by more than case"); generic blocks such as `extension<T>(Result<T>)`
  next to `extension(Result)` do not. When it fires, use one block per container class or private
  helper methods as in the example.
- Classic extension methods (`this T value`) are still valid and do not need to be migrated.

## Events and delegates

```csharp
public event EventHandler<DocumentExportedEventArgs>? Exported;

protected virtual void OnExported(DocumentExportedEventArgs e) => Exported?.Invoke(this, e);
```

- `EventHandler<TEventArgs>`; `TEventArgs : EventArgs`, with the `EventArgs` suffix.
- A protected `On<Event>` method that receives only the arguments (`private` in sealed types).
- `sender` is `this` for instance events and `null` for static events; the arguments are never
  `null` (use `EventArgs.Empty`).
- Before/after with present and past tenses (`Exporting`/`Exported`); cancelable "before" events
  with `CancelEventArgs`.

## Exceptions in signatures

- Throw the most specific framework type (`ArgumentException`, `InvalidOperationException`,
  `ArgumentOutOfRangeException`); do not throw `Exception`, `SystemException` or
  `NullReferenceException`.
- Document every expected exception with `<exception cref="...">`.
- Messages in English, a complete sentence ending with a period, with the offending value if it
  is not sensitive (`$"Lines can only be added to draft orders; the order is {Status}."`).
- `nameof(parameter)` instead of string literals with parameter names.
- Catch only what you can handle; `catch (Exception)` only at the boundary with a `when` filter
  and logging (more in `dotnet-owasp-security` and `csharp-result-pattern`).
- `throw;` to rethrow, never `throw ex;`.

## Static members

- Call static members through the class that declares them (`Order.Create`, not
  `SpecialOrder.Create` if it inherits from `Order`).
- Classes with only static members: `static class`.
- Static factories on the type itself (`Order.Create`) when they express the intent better than
  a constructor.
