# Unit tests

## Contents
- [Framework](#framework)
- [Shape of a test](#shape-of-a-test)
- [Naming](#naming)
- [Assertions](#assertions)
- [Test doubles](#test-doubles)
- [Time](#time)
- [Async code](#async-code)
- [Test data](#test-data)
- [Parameterized tests](#parameterized-tests)
- [Property-based tests](#property-based-tests)
- [Testing the Result pattern](#testing-the-result-pattern)

## Framework

xUnit v3 (Apache-2.0) is the default of these skills: a new instance of the test class per test (no
shared state by accident), `TestContext.Current` with a cancellation token, assembly fixtures and,
since 4.0, Microsoft.Testing.Platform v2 by default. MSTest 4 (MIT) and TUnit (MIT) are permissive
alternatives; do not mix frameworks in one solution.

```xml
<PropertyGroup>
  <OutputType>Exe</OutputType>
  <IsPackable>false</IsPackable>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="xunit.v3" Version="4.0.3" />
  <Using Include="Xunit" />
</ItemGroup>
```

`Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` are needed only for tools that still run
tests through VSTest ([running-tests.md](running-tests.md)).

## Shape of a test

```csharp
[Fact]
public void EnsureCanCancel_AnotherUser_FailsWithNotOwner()
{
    // Arrange: only what this behavior needs.
    Booking booking = Booking.Create(s_roomId, "user-1", s_now.AddMinutes(45), s_now).ShouldBeSuccess();

    // Act: one call.
    Result result = booking.EnsureCanCancel("user-2", s_now);

    // Assert: the outcome.
    result.ShouldFailWith(BookingErrors.NotOwner);
}
```

- One behavior per test; several assertions are fine when they describe one outcome.
- No logic in tests (`if`, loops computing expected values): a bug there hides a bug in the code.
- Literal expected values (`Assert.Equal(118.00m, total)`), not a recomputation of the formula.
- Setup that every test of a class shares goes to the constructor or a private helper; setup that
  only some tests share stays in those tests. Readability beats deduplication in tests.

## Naming

`Method_Scenario_ExpectedBehavior`, in words a reader understands without opening the test:

| ❌ | ✅ |
|---|---|
| `Test1`, `CreateTest` | `Create_SlotNotOnTheHour_FailsWithSlotNotAligned` |
| `Cancel_Works` | `EnsureCanCancel_OwnerWhenTheSlotStarts_FailsWithAlreadyStarted` |
| `Should_Return_True` | `IsEligible_CustomerWithOverduePayment_ReturnsFalse` |

When a test fails in CI, its name alone should say which behavior broke.

## Assertions

- The built-in `Assert` of xUnit is enough: `Equal`, `Single(collection, predicate)`, `All`,
  `Contains`, `ThrowsAsync<T>`, `Equivalent` (structural comparison).
- Optional fluent libraries: **Shouldly** (BSD-3-Clause) or **AwesomeAssertions** (Apache-2.0, the
  community fork of FluentAssertions 7). **FluentAssertions 8+ is commercial**: do not add it.
- Assert what matters: the error code, not the message; the fields the behavior sets, not the whole
  object graph.
- `Assert.NotNull(x)` as the only assertion proves almost nothing; assert the value.

## Test doubles

Prefer, in order:

1. **The real object** (domain classes, value objects, validators, pure functions).
2. **A fake you own**: a small working implementation (an in-memory repository behind your own
   interface, `FakeTimeProvider`, `FakeLogger`).
3. **A stub**: returns canned answers (`StubHttpMessageHandler`, `Substitute.For<IExchangeRates>()`
   with `.Returns(...)`).
4. **A mock that verifies calls**: only when the call itself is the observable behavior and has no
   other outcome to assert (an e-mail sent to an external gateway, an event published).

| Replace | Do not replace |
|---|---|
| Time (`TimeProvider`), randomness, GUID generation when values matter | Domain objects, value objects, DTOs |
| Other teams' services and third-party APIs (behind your interface or at the `HttpMessageHandler`) | `DbContext`, `DbSet`, `IQueryable` (use the real database in an integration test) |
| The e-mail or SMS gateway, the payment provider | `HttpClient` itself (stub its handler instead) |
| File system, when the test is about logic and not files | Your own classes in the same feature, to "isolate" them |

**NSubstitute** (BSD-3-Clause) when a stub or mock is needed:

```csharp
IExchangeRates rates = Substitute.For<IExchangeRates>();
rates.GetRateAsync("EUR", "USD", Arg.Any<CancellationToken>()).Returns(1.08m);

Money converted = await new PriceConverter(rates).ConvertAsync(new Money(100m, "EUR"), "USD", TestContext.Current.CancellationToken);

Assert.Equal(new Money(108.00m, "USD"), converted);
```

- More than three substitutes in a test class signals a class with too many responsibilities, or a
  behavior that belongs in an integration test.
- Add `NSubstitute.Analyzers.CSharp` (MIT) to catch substitutes of non-virtual members.
- Moq is BSD-3-Clause, but version 4.20.0 shipped SponsorLink, which read developers' e-mail addresses at build time (removed in a later 4.20.x patch); new code uses NSubstitute.

## Time

Code under test takes time from `TimeProvider` (injected) or an explicit `now` parameter, never
`DateTime.Now`/`UtcNow`/`DateTimeOffset.UtcNow`.

```csharp
FakeTimeProvider clock = new(new DateTimeOffset(2030, 1, 7, 9, 0, 0, TimeSpan.Zero));
SessionPolicy policy = new(clock);
Session session = policy.Start("user-1");

clock.Advance(TimeSpan.FromMinutes(31));

Assert.True(policy.IsExpired(session));
```

- `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`, MIT) also drives timers and
  `Task.Delay(TimeSpan, TimeProvider)`: they fire only when the test advances the clock.
- For pure functions, an explicit `now` parameter is simpler than a provider (the sample's
  `Booking.Create(..., now)`).
- Test the instants that break date code: the boundary itself, midnight, month and year ends,
  February 29, daylight-saving transitions when local time is involved.

## Async code

- Test methods return `Task`/`ValueTask`; never `async void`, never `.Result` or `.Wait()`.
- Pass `TestContext.Current.CancellationToken` to the code under test (analyzer rule xUnit1051), so
  a cancelled or timed-out run stops promptly.
- Concurrency tests: start the operations with `Task.WhenAll` and assert the invariant (one winner,
  no lost update); run them against the real store when the store provides the guarantee.

## Test data

- Inline values are the most readable for short setups.
- A **builder** with defaults is worth it when many tests need a valid object and vary one field:

```csharp
public sealed class OrderBuilder
{
    private string _currency = "EUR";
    private readonly List<OrderLine> _lines = [new("SKU-1", 1, 10m)];

    public OrderBuilder WithCurrency(string currency) { _currency = currency; return this; }
    public OrderBuilder WithLine(string sku, int quantity, decimal price) { _lines.Add(new(sku, quantity, price)); return this; }
    public Order Build() => Order.Create(_currency, _lines).ShouldBeSuccess();
}
```

- Random data generators (Bogus, MIT; AutoFixture, MIT) are fine for **irrelevant** fields in
  integration tests; never for the values the assertion depends on. Seed them (`Randomizer.Seed`)
  so a failure can be reproduced.

## Parameterized tests

`[Theory]` with `[InlineData]` for simple values, `TheoryData<...>` for typed rows:

```csharp
public static TheoryData<decimal, decimal> DiscountByAmount => new()
{
    { 99.99m, 0m },     // just below the threshold
    { 100.00m, 5m },    // at the threshold
    { 1_000.00m, 50m }, // at the cap
    { 5_000.00m, 50m }, // above the cap
};

[Theory]
[MemberData(nameof(DiscountByAmount))]
public void Discount_ByOrderAmount_FollowsTheThresholds(decimal amount, decimal expected) =>
    Assert.Equal(expected, DiscountPolicy.For(amount));
```

Each row must exercise a different equivalence class or boundary; rows that test the same thing add
time and no protection.

## Property-based tests

For parsers, serializers, encoders and calculations with algebraic properties (round trips,
ordering, idempotency), a property test checks hundreds of generated inputs:

```csharp
// FsCheck.Xunit.v3 (BSD-3-Clause) or CsCheck (Apache-2.0).
[Property]
public bool Serialize_ThenParse_ReturnsTheSameValue(decimal amount) =>
    Money.Parse(new Money(amount, "EUR").ToString()) == new Money(amount, "EUR");
```

Use them where a property is easy to state; they replace long lists of hand-picked rows, not
ordinary example tests.

## Testing the Result pattern

The `csharp-result-pattern` skill ships assertions (`MyApp.Results.Testing`):

```csharp
Booking booking = Booking.Create(...).ShouldBeSuccess();          // returns the value
result.ShouldFailWith(BookingErrors.SlotTooFarAhead);              // a specific error
result.ShouldFailWithType(ErrorType.Validation);                   // any error of a type
result.ToResult().ShouldFailWithCodes("Booking.RoomRequired", "Booking.SlotNotAligned"); // accumulated errors
```
