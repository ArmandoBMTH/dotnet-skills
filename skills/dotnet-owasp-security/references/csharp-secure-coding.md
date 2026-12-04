# Secure coding in C# 14 / .NET 10

Language- and BCL-level controls, independent of the web framework.

## Contents
- [Input validation](#input-validation)
- [Injection](#injection)
- [Regular expressions (ReDoS)](#regular-expressions-redos)
- [Deserialization](#deserialization)
- [XML](#xml)
- [Files and paths](#files-and-paths)
- [SSRF](#ssrf)
- [Randomness and comparisons](#randomness-and-comparisons)
- [Secrets in memory](#secrets-in-memory)
- [Arithmetic and resources](#arithmetic-and-resources)
- [Unsafe code and dynamic loading](#unsafe-code-and-dynamic-loading)

## Input validation

- **Allowlist** (what is valid), never a denylist; validate syntax (format) and
  semantics (range, membership, business rules).
- Validate at the trust boundary (API, messages, files, third-party responses) and
  **reject** the whole request; do not "clean it up" and continue.
- Strong types instead of `string`: `Guid`, `DateOnly`, enums, value objects with a factory
  that validates (see the **csharp-design-patterns** skill).
- Normalize before validating (Unicode `string.Normalize(NormalizationForm.FormKC)`, trimming,
  lowercase for comparison) and compare with `StringComparison.Ordinal`/`OrdinalIgnoreCase`.
- Reject CR, LF and NUL in values that will go into HTTP headers or logs.
- How to validate each channel (HTTP, UI, messages, cache), with reusable code: the
  **dotnet-input-validation** skill.

```csharp
public static class InputRules
{
    public static bool IsSafeHeaderValue(string value) =>
        !value.AsSpan().ContainsAny('\r', '\n', '\0');

    public static bool IsAllowedSortField(string field) =>
        // Closed list, without echoing the received value.
        field is "name" or "createdAt" or "price";
}
```

## Injection

| Context | Control |
|---|---|
| SQL | Always parameters ([data-access-efcore.md](data-access-efcore.md#sql-injection)) |
| System commands (CWE-78/77) | `ProcessStartInfo.ArgumentList`, no shell (`cmd /c`, `sh -c`), absolute path to the executable, allowlist of arguments |
| HTML (CWE-79) | Razor encodes by default; `HtmlEncoder.Default.Encode` outside Razor; user HTML only after `HtmlSanitizer` (MIT) |
| JavaScript / URL | `JavaScriptEncoder`, `UrlEncoder` / `Uri.EscapeDataString` |
| LDAP / XPath | Escape with the target's rules or use parameterized APIs |
| Templates / code (CWE-94) | Never compile or evaluate user text (Roslyn scripting, dynamic `Expression`) |
| Logs | Structured logging (templates with parameters), never concatenate input into the message |

```csharp
public static class SafeProcess
{
    // The file goes as a separate argument: there is no shell to interpret ; | & $().
    public static ProcessStartInfo ConvertDocument(string inputPath, string outputPath)
    {
        var startInfo = new ProcessStartInfo("/usr/bin/pandoc")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add(inputPath);
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(outputPath);
        return startInfo;
    }
}

public static class SafeHtml
{
    private static readonly Ganss.Xss.HtmlSanitizer s_sanitizer = new();

    // Only when the business requires rich HTML from the user.
    public static string SanitizeUserHtml(string html) => s_sanitizer.Sanitize(html);
}
```

## Regular expressions (ReDoS)

Patterns with exponential backtracking lock up the CPU with malicious inputs (CWE-1333, A10).

```csharp
public static partial class Patterns
{
    // Generated at compile time and with a timeout.
    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9-]{2,49}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    public static partial Regex Sku();

    // No backtracking: guaranteed linear time.
    public static readonly Regex Email = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    public static bool IsValidSku(string value)
    {
        try
        {
            return Sku().IsMatch(value);
        }
        catch (RegexMatchTimeoutException)
        {
            // A timeout means the input is not a valid SKU.
            return false;
        }
    }
}
```

## Deserialization

- `BinaryFormatter` throws an exception since .NET 9 ("it cannot be made secure"); do not use
  `SoapFormatter`, `NetDataContractSerializer`, `LosFormatter` or `ObjectStateFormatter` either (SYSLIB0011, CA2300+).
- `System.Text.Json` into **your own types** (DTOs). Never data-controlled polymorphism
  without a closed list: use `[JsonDerivedType]` with the allowed types.
- Newtonsoft.Json: `TypeNameHandling.None` (CA2326/CA2327 detect other values).
- Limit size and depth (`MaxDepth`) before deserializing.

```csharp
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(CardPayment), "card")]
[JsonDerivedType(typeof(TransferPayment), "transfer")]
public abstract record PaymentRequest(decimal Amount);

public sealed record CardPayment(decimal Amount, string Token) : PaymentRequest(Amount);
public sealed record TransferPayment(decimal Amount, string Iban) : PaymentRequest(Amount);
```

Only the declared types can be materialized; an unknown discriminator fails with a 400. A
**missing** discriminator, or one that is not the first property, throws `NotSupportedException`
and Minimal APIs answer 500: set `AllowOutOfOrderMetadataProperties = true` and see the polymorphic
JSON section of the HTTP reference of the `dotnet-input-validation` skill before accepting such
bodies.

## XML

In .NET, `XmlReader` prohibits DTDs by default. Do not re-enable them (XXE, CWE-611):

```csharp
public static class SafeXml
{
    public static XmlReader CreateReader(Stream input) => XmlReader.Create(input, new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = 10_000_000,
    });
}
```

## Files and paths

- The on-disk name is generated by the server; the original name is just data.
- Resolve the path and verify that it stays inside the base folder (CWE-22).
- An allowlist of extensions **and** verification of the content signature; maximum size;
  folder outside `wwwroot`; downloads with `Content-Disposition: attachment` and `nosniff`.
- Implementation: [../assets/code/SafeFileStorage.cs](../assets/code/SafeFileStorage.cs).
- Compressed files: validate each entry (`ZipArchiveEntry.FullName`) with the same path
  rule and limit the total decompressed size (zip bombs).

## SSRF

Outbound requests to URLs influenced by the user (webhooks, "import from URL"):

1. An allowlist of hosts/schemes when possible (`https` only).
2. Validate the **real IP** of the connection (prevents DNS rebinding) and block private, loopback,
   link-local (`169.254.169.254`, cloud metadata) and reserved addresses.
3. No automatic redirects, with a timeout and a limited response size.

Implementation: [../assets/code/SsrfProtection.cs](../assets/code/SsrfProtection.cs), registered like this:

```csharp
public static class OutboundHttp
{
    public static IServiceCollection AddSafeWebhookClient(this IServiceCollection services)
    {
        services.AddHttpClient("webhooks", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.MaxResponseContentBufferSize = 1 * 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(SsrfProtection.CreateHandler);
        return services;
    }
}
```

## Randomness and comparisons

| Need | API |
|---|---|
| Tokens, keys, nonces, verification codes | `RandomNumberGenerator.GetBytes`, `RandomNumberGenerator.GetInt32`, `RandomNumberGenerator.GetHexString` |
| Simulations, games, sampling, retry jitter | `Random.Shared` is not cryptographic: the baseline turns CA5394 into an error, so use `RandomNumberGenerator.GetInt32` (cheap enough for jitter) or a scoped `#pragma warning disable CA5394` with the reason (seeded benchmark data) |
| Comparing secrets (HMAC, tokens) | `CryptographicOperations.FixedTimeEquals` (constant time) |

```csharp
public static class Tokens
{
    public static string NewUrlSafeToken(int bytes = 32) =>
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(bytes));

    public static string NewNumericCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    public static bool TokensEqual(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual) =>
        CryptographicOperations.FixedTimeEquals(expected, actual);
}
```

## Secrets in memory

- `string` is immutable and can remain in memory and in dumps: for key material use
  `byte[]`/`Span<byte>` and wipe it with `CryptographicOperations.ZeroMemory` when you are done.
- `SecureString` is not recommended for new code (it does not protect on every platform).
- Do not log, serialize or include secrets in exceptions; the `ToString()` of objects with
  secrets must hide them (`record` types include every property in `ToString()`).

## Arithmetic and resources

- Quantities and amounts that grow with external input: `checked` or `Math.*` with range
  validation (silent `int` overflow, CWE-190).
- Allocation proportional to the input (CWE-770): limit collections, buffer sizes and
  recursion; use bounded stream reads.
- `CancellationToken` on all I/O and timeouts (`HttpClient.Timeout`, `CommandTimeout`).

## Unsafe code and dynamic loading

- Avoid `unsafe`, pointers, `Unsafe.*` and `stackalloc` with external lengths: in .NET they are the main source
  of CWE-787/125/120/121/122 (overflows), which are in the CWE Top 25.
- Do not load assemblies or types by a received name (`Assembly.Load`, `Type.GetType` +
  `Activator.CreateInstance`, CWE-470): use a closed dictionary of allowed types.
- Native interop: validate lengths and use `SafeHandle`.
