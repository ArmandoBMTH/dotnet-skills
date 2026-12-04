# Testing validation

## Contents
- [What to test](#what-to-test)
- [Validator tests](#validator-tests)
- [Boundary values](#boundary-values)
- [Endpoint tests](#endpoint-tests)
- [Consumer tests](#consumer-tests)
- [Cache key tests](#cache-key-tests)
- [Property-based tests](#property-based-tests)

## What to test

| Level | Proves | Example in `assets/tests` |
|---|---|---|
| Format checks | Each standard is implemented correctly, including disguised values | `InputFormatsTests`, `TextRulesTests` |
| Validator | Every rule, its code and its property path; all errors accumulated | `FluentValidationResultExtensionsTests` |
| HTTP boundary | Invalid input never reaches the handler; the 400 contract | `ValidationEndpointFilterTests` |
| Message boundary | Envelope, strict JSON and payload rules; codes for the dead-letter reason | `InboundMessageValidatorTests` |
| Cache | Keys cannot collide or carry raw input | `CacheKeyBuilderTests` |
| UI | Messages reach the right field, including server errors | `EditContextValidationTests` |

The tests use xUnit v3 (Apache-2.0), `Microsoft.AspNetCore.TestHost` and
`Microsoft.Extensions.TimeProvider.Testing` (both MIT). Names follow `Method_Scenario_ExpectedBehavior`.

## Validator tests

Assert codes and property paths, not message texts: messages change and get translated, codes are
the contract.

```csharp
[Fact]
public async Task ValidateToResultAsync_InvalidLine_ReturnsJsonPathAndCodeWithoutIndex()
{
    CreateOrderRequest request = new("REF-1", "EUR", [new OrderLineRequest("SKU-1", 2, 1m), new OrderLineRequest("SKU-2", 0, 1m)]);

    Result<CreateOrderRequest> result = await _validator.ValidateToResultAsync(request, cancellationToken: TestContext.Current.CancellationToken);

    Error error = Assert.Single(result.Errors);
    Assert.Equal("CreateOrderRequest.Lines.Quantity.InclusiveBetween", error.Code);
    Assert.Equal("lines[1].quantity", error.Property);
}
```

FluentValidation also ships `FluentValidation.TestHelper` (`TestValidate`,
`ShouldHaveValidationErrorFor`), which is convenient for rule-by-rule tests; testing through the
adapter additionally proves the codes and paths the clients see.

Always include:

- one fully valid input (proves the validator does not reject good data);
- one input with several invalid fields (proves accumulation);
- disguised values: trailing line feed, bidirectional override, zero-width space, soft hyphen,
  U+2028, full-width characters, ideographic dots in domains, lone
  surrogate, `Name <a@b.co>`;
- an assertion that the rejected value does not appear in the error description.

## Boundary values

For each range or length, test `min - 1`, `min`, `max` and `max + 1`:

```csharp
[Theory]
[InlineData(0, false)]
[InlineData(1, true)]
[InlineData(10_000, true)]
[InlineData(10_001, false)]
public void Validate_Quantity_ReturnsExpected(int quantity, bool expected)
{
    OrderLineRequest line = new("SKU-1", quantity, 1m);

    Assert.Equal(expected, new OrderLineRequestValidator().Validate(line).IsValid);
}
```

For text, test the column length exactly (`new string('a', DbFieldLengths.FullName)` and one more),
and one value with a surrogate pair (`"😀"` has `Length == 2`).

## Endpoint tests

Start the application in memory and assert the contract of the 400 response: status, `errors`
keys (JSON paths) and `errorCodes`. One test per endpoint group is enough when validators have
their own tests:

```csharp
HttpResponseMessage response = await client.PostAsJsonAsync("/contacts", new { email = "Name <user@example.com>" }, cancellationToken);

Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("email", out _));
```

Also test what the JSON options must reject: an unknown member, a duplicate member, `"5"` for a
number and a missing required member each return 400.

## Consumer tests

- Build `MessageEnvelope` values directly; use `FakeTimeProvider` for send times.
- Cover every envelope error, a malformed body, an unknown member (strict contracts), a number as
  a string, an unsupported version and a payload rule.
- Assert that the consumer dead-letters (does not throw, does not retry) on every validation
  failure, and that a transient exception in the handler propagates for retry.

## Cache key tests

- Segments containing the separator, spaces, line breaks or empty strings are rejected.
- Free text never appears in the key.
- Two different inputs never produce the same key (tenant included).
- The maximum length is enforced.

## Property-based tests

For format checks and normalization, property-based tests find inputs nobody thinks of. `CsCheck`
(Apache-2.0, targets `net10.0`) generates random strings; `Sample` is an extension method of the
`CsCheck` namespace:

```csharp
using CsCheck;

[Fact]
public void HasUnsafeCharacters_NormalizedText_NeverThrows()
{
    Gen.String.Sample(text =>
    {
        string? normalized = TextRules.NormalizeText(text);
        _ = TextRules.HasUnsafeCharacters(normalized ?? string.Empty);
    });
}
```

Typical properties: normalization is idempotent (`Normalize(Normalize(x)) == Normalize(x)`), a
validator never throws for any input, a value accepted by the format check round-trips through
the value object.
