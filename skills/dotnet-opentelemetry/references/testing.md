# Testing

Apply the value criteria of the `dotnet-testing` skill: test that correlation and propagation work (they break silently
when someone changes the setup), not that the SDK formats spans.

## Contents
- [What to test](#what-to-test)
- [Capturing spans and logs](#capturing-spans-and-logs)
- [Listeners are process-wide](#listeners-are-process-wide)
- [Propagation over real HTTP](#propagation-over-real-http)
- [Manual checks](#manual-checks)

## What to test

| Worth a test | How |
|---|---|
| An incoming `traceparent` is continued in spans and logs | In-memory exporter and fake logger |
| Outgoing calls carry the trace | A second service on a Kestrel port records the header |
| Messages carry the trace to the consumer, whose logs have the request's trace id | Sample consumer, polling with a deadline |
| Internet-facing sampling cannot be forced by the client's flag or chosen trace ids | Unit test of the sampler (`ShouldSample`), deterministic |
| A trusted caller's sampled trace is recorded | Ratio 0, flag `01`, wait for the span |
| Requests succeed and logs are written when the collector refuses connections | Endpoint `http://127.0.0.1:1` |
| Client `tracestate` and `baggage` are not forwarded with `TrustRemoteBaggage = false` | The downstream stub records the headers |

Not worth a test: the JSON layout of the console formatter, the OTLP wire format, or that a counter increments.

## Capturing spans and logs

```csharp
builder.ConfigureTestServices(services =>
{
    services.AddLogging(logging => logging.AddFakeLogging());                                   // Microsoft.Extensions.Diagnostics.Testing
    services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(Spans)); // OpenTelemetry.Exporter.InMemory
});
```

`FakeLogRecord.Scopes` contains the `TraceId` scope; the in-memory exporter exports each span when it ends, from server
threads, so its target is a thread-safe collection (`ExportedSpanCollection` in `assets/tests`).

The response can reach the client **before** the server span ends: verified, an assertion right after the response
failed 2 times in 27 runs. Wait for spans with a deadline, and test "not recorded" decisions at the sampler level,
where they are deterministic, instead of asserting the absence of a span after a request.

## Listeners are process-wide

`ActivitySource` listeners are global to the process. Verified in these tests:

- every `TracerProvider` alive in the test process (one per `WebApplicationFactory`, plus any test server) receives the
  spans of **all** of them: a test that counts "the server span" finds others from parallel tests;
- sampling is the combined decision of all listeners: a provider with ratio 1 in a parallel test records spans that a
  provider with ratio 0 should have dropped.

So each test sends its own random `traceparent` and filters the exported spans by that trace id, and sampling and
propagator tests (`TrustRemoteBaggage` replaces a process-wide propagator) run in a collection with
`DisableParallelization = true`, after the parallel ones (verified: without it, a broken sampler failed the trusted
sampling test in only 2 of 5 runs).

The waits in these tests are short polling loops with a deadline and an assertion message, kept inside the test files so
the kit's tests have no dependency on the `dotnet-testing` kit; with that kit installed, `Eventually.AssertAsync` does the
same.

## Propagation over real HTTP

`TestServer`'s client does not go through `SocketsHttpHandler`, where `traceparent` is added to outgoing requests. The
sample's tests run the downstream service (`InventoryStub`) on a real Kestrel port and point the sample's typed client at
it, so the header is sent exactly as in production.

## Manual checks

- `curl -H "traceparent: 00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01" http://localhost:5080/...` and look
  for that trace id in the console.
- Start the Aspire dashboard ([setup.md](setup.md#local-development)), set the endpoint, and follow one request across
  services.
- Point `OTEL_EXPORTER_OTLP_ENDPOINT` at a closed port: the service must keep serving and logging, and print one
  warning per minute about the exporter.
