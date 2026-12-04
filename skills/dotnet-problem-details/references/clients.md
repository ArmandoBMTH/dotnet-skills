# Consuming problem details from other APIs

A problem from another API is **untrusted input** (OWASP API10): read it defensively, decide with
its status, type and codes, and turn it into your own `Error`.

## Contents
- [Reading the response](#reading-the-response)
- [Mapping to your own errors](#mapping-to-your-own-errors)
- [Rules](#rules)

## Reading the response

`ProblemResponseReader.ReadProblemAsync` (in `assets/code/Client`):

- reads only `application/problem+json` (other media types return `null`);
- bounds what it reads (64 KiB by default) and the JSON depth. The `HttpClient` buffers the whole
  response before returning unless the request uses `HttpCompletionOption.ResponseHeadersRead` (or
  `HttpClient.MaxResponseContentBufferSize` is set): do one of the two so the limit protects memory
  (verified: a 50 MB error body was otherwise fully buffered);
- rejects bodies with duplicate members and tolerates a UTF-8 byte order mark;
- ignores members with the wrong JSON type, as RFC 9457 requires, and keeps unknown members in
  `Extensions` without interpreting them;
- resolves a relative `type` against the request URI (keeps it as it is without one); an absent
  `type` is `about:blank`;
- takes the status from the HTTP response, which is authoritative over the advisory `status` member;
- returns `null` for malformed JSON instead of throwing.

## Mapping to your own errors

```csharp
public sealed class PaymentGatewayClient(HttpClient httpClient)
{
    public static readonly Error Declined = Error.Failure("Payment.Declined", "The payment was declined.");
    public static readonly Error InvalidRequest = Error.Unexpected("Payment.InvalidRequest", "The payment request was rejected.");

    // Only for callers that degrade on it. Otherwise throw (or let the pipeline's exception propagate) so the global
    // handler answers 503 with Retry-After (dotnet-resilience); an Unexpected error becomes a 500.
    public static readonly Error Unavailable = Error.Unexpected("Payment.Unavailable", "The payment service is unavailable.");

    public async Task<Result<PaymentReceipt>> ChargeAsync(ChargeRequest request, CancellationToken cancellationToken)
    {
        // ResponseHeadersRead: the body is read on demand, so the size limit of ReadProblemAsync protects memory.
        using HttpRequestMessage message = new(HttpMethod.Post, "charges") { Content = JsonContent.Create(request) };
        using HttpResponseMessage response = await httpClient.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            PaymentReceipt? receipt = await response.Content.ReadFromJsonAsync<PaymentReceipt>(cancellationToken);
            return receipt.ToResult(Unavailable);
        }

        ProblemResponse? problem = await response.ReadProblemAsync(cancellationToken: cancellationToken);
        return (problem?.Status, problem?.Type) switch
        {
            (422, "https://payments.example/problems/card-declined") => Declined,

            // A 400 means our request was wrong: a bug on our side, not a user error.
            (400, _) => InvalidRequest,
            _ => Unavailable,
        };
    }
}
```

- Match on `Status` and `Type` (or `ErrorCodes` when the other API documents them), never on
  `Title` or `Detail`.
- The partner's 400 is **your** bug (you built the request): log the problem and return an
  `Unexpected` error, not a validation error for your user.
- Log the partner's `type`, `status`, `instance` and trace identifier extension for support; log
  `detail` only at debug level and never forward it.

## Rules

- Never show the other API's `title` or `detail` to your users, and never copy them into your
  `Error.Description`: they can contain internal data of the other system or text an attacker
  controls.
- Never dereference the `type` URI at runtime.
- Treat `about:blank` (or a missing body) as "the status code says everything".
- A response that is not a problem (HTML from a proxy, plain text, empty) is handled by status
  code alone.
- Retries and circuit breakers belong to the `HttpClient` pipeline
  (`Microsoft.Extensions.Http.Resilience`); `Retry-After` on 429/503 is honored there, not by
  parsing the problem (`dotnet-resilience`: `AddResilientHttpClient` returns a response whose
  `Retry-After` exceeds its maximum delay instead of waiting).
