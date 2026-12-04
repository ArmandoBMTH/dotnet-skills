// Starts a W3C trace in the browser, so the trace identifier is known before the request is sent: it can be shown to the
// user and quoted in a support ticket even if the request never gets an answer. With the OpenTelemetry JavaScript SDK,
// its fetch instrumentation does this instead.
(() => {
  'use strict';

  const result = document.getElementById('result');

  function randomHex(bytes) {
    const values = crypto.getRandomValues(new Uint8Array(bytes));
    return Array.from(values, (value) => value.toString(16).padStart(2, '0')).join('');
  }

  function newTraceContext() {
    let traceId;
    do {
      traceId = randomHex(16);
    } while (/^0+$/.test(traceId)); // An all-zero identifier is invalid.

    let spanId;
    do {
      spanId = randomHex(8);
    } while (/^0+$/.test(spanId));

    // Flag 01 asks for the trace to be recorded; the sample's API ignores it (TrustRemoteSampling = false) and samples
    // remote parents at random with its own ratio.
    return { traceId, traceparent: `00-${traceId}-${spanId}-01` };
  }

  async function ship() {
    const orderId = document.getElementById('order').value.trim();
    const { traceId, traceparent } = newTraceContext();
    result.textContent = `Sending… (trace ${traceId})`;
    try {
      const response = await fetch(`/api/orders/${encodeURIComponent(orderId)}/shipments`, {
        method: 'POST',
        headers: { traceparent, Accept: 'application/json, application/problem+json' },
      });

      if (response.ok) {
        const body = await response.json();
        result.textContent = `Shipment accepted. Trace ${body.traceId}.`;
        return;
      }

      // Problem Details carry the server's traceparent in traceId; its second part is the same trace identifier.
      const problem = await response.json().catch(() => null);
      result.textContent = `${problem?.title ?? 'The request failed'} (${response.status}). Quote trace ${traceId} to support.`;
    } catch {
      result.textContent = `The server could not be reached. Quote trace ${traceId} to support.`;
    }
  }

  document.getElementById('ship').addEventListener('click', ship);
})();
