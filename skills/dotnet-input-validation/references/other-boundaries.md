# Other boundaries: configuration, third-party responses and file imports

## Contents
- [Configuration (options)](#configuration-options)
- [Third-party API responses](#third-party-api-responses)
- [File imports](#file-imports)
- [Command-line arguments and scheduled jobs](#command-line-arguments-and-scheduled-jobs)

## Configuration (options)

A wrong setting must stop the application at startup, not fail at the first request at 3 a.m.

```csharp
public sealed class PaymentGatewayOptions
{
    public const string SectionName = "PaymentGateway";

    [Required]
    [Url]
    public required string BaseUrl { get; init; }

    [Range(1, 120)]
    public int TimeoutSeconds { get; init; } = 30;

    [Required]
    [MinLength(1)]
    public required string[] AllowedCurrencies { get; init; }
}

[OptionsValidator]
public sealed partial class PaymentGatewayOptionsValidator : IValidateOptions<PaymentGatewayOptions>;

builder.Services.AddOptions<PaymentGatewayOptions>()
    .BindConfiguration(PaymentGatewayOptions.SectionName)
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<PaymentGatewayOptions>, PaymentGatewayOptionsValidator>();
```

- `[OptionsValidator]` generates the DataAnnotations validation at compile time (no reflection,
  trimming and Native AOT friendly). `ValidateDataAnnotations()` is the reflection-based
  alternative.
- `ValidateOnStart()` runs every registered validator when the host starts and throws
  `OptionsValidationException` with every failure (verified on .NET 10).
- Cross-field rules: `.Validate(options => ..., "message")` or a hand-written
  `IValidateOptions<T>`; HTTPS-only URLs, consistent timeouts, non-empty allow-lists.
- Never log the options object: it may contain secrets.

## Third-party API responses

OWASP API10 (Unsafe Consumption of APIs): a partner response is input.

- Limit the response size (`HttpClient.MaxResponseContentBufferSize`, streaming with a limit) and
  the time (`Microsoft.Extensions.Http.Resilience` timeouts).
- Deserialize into **your own** DTO with strict options; map it to domain types in an adapter
  (anti-corruption layer) and validate it with a validator before it enters the domain.
- Validate what you use: identifiers, amounts and currencies, URLs you will follow (SSRF rules of
  the `dotnet-owasp-security` skill), enumerations (unknown values are a failure, not a default).
- Translate an invalid response into an `Error` of your own (`Error.Unexpected("Partner.InvalidResponse", ...)`),
  log the partner, endpoint and validation codes, and never show the partner text to your users.

```csharp
public async Task<Result<ShippingQuote>> GetQuoteAsync(QuoteRequest request, CancellationToken cancellationToken)
{
    using HttpResponseMessage response = await _httpClient.PostAsJsonAsync("quotes", request, cancellationToken);
    if (!response.IsSuccessStatusCode)
    {
        return CarrierErrors.Unavailable;
    }

    CarrierQuoteResponse? body = await response.Content.ReadFromJsonAsync<CarrierQuoteResponse>(s_strictJson, cancellationToken);
    if (body is null)
    {
        return CarrierErrors.InvalidResponse;
    }

    Result<CarrierQuoteResponse> validated = await _responseValidator.ValidateToResultAsync(body, cancellationToken: cancellationToken);
    return validated.IsSuccess ? body.ToQuote() : CarrierErrors.InvalidResponse;
}
```

Catch `JsonException` around the read in the same method and return `CarrierErrors.InvalidResponse`;
a malformed partner response is an expected failure of the integration.

## File imports

Imports (CSV, spreadsheets, JSON or XML batches) are many inputs in one request:

1. **File level** first: size, count, extension and real content type, file name (the
   `SafeFileStorage` and file rules of the `dotnet-owasp-security` skill).
2. **Structure**: expected columns or schema, maximum rows, maximum cell length, encoding (UTF-8),
   no formulas (a cell starting with `=`, `+`, `-`, `@`, tab or carriage return is a CSV injection
   risk when the file is opened again in a spreadsheet; reject or neutralize those values when
   you export, as OWASP recommends).
3. **Row level**: map each row to the same input DTO the API uses and run the same validator;
   collect the errors with the row number (`rows[42].email`).
4. **Decide the policy**: all-or-nothing (one transaction, report every error) or partial (import
   the valid rows, return a report of the rejected ones). State it in the contract.
5. **Stream** large files instead of loading them in memory, and stop after a maximum number of
   errors (for example 1,000) to bound the report.

Libraries with permissive licenses: `ClosedXML` (MIT) and `MiniExcel` (Apache-2.0) for
spreadsheets, `CsvHelper` (MS-PL or Apache-2.0, dual licensed; choose Apache-2.0) for CSV.

## Command-line arguments and scheduled jobs

- `System.CommandLine` (MIT; the 2.0.x line released with .NET 10) validates types and arity;
  add validators for ranges and formats.
- A scheduled job that reads parameters from a database or a queue validates them like any other
  message; it is not exempt because "the system wrote it".
