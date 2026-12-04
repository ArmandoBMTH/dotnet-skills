# Propagation into data stores and messages

## Contents
- [SQL Server](#sql-server)
- [PostgreSQL](#postgresql)
- [Entity Framework Core](#entity-framework-core)
- [Keep trace identifiers out of SQL text](#keep-trace-identifiers-out-of-sql-text)
- [Redis-compatible caches (Valkey)](#redis-compatible-caches-valkey)
- [Messages, queues and outbox rows](#messages-queues-and-outbox-rows)
- [Storing the trace in business records](#storing-the-trace-in-business-records)

## SQL Server

`OpenTelemetry.Instrumentation.SqlClient` 1.20.2 (stable, Apache-2.0) records a client span per command of
`Microsoft.Data.SqlClient`, the provider EF Core uses for SQL Server:

```csharp
builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSqlClientInstrumentation());
```

- Spans carry `db.system.name`, `db.namespace`, `server.address` and `db.query.text` with parameter **placeholders**, not
  values. `OTEL_DOTNET_EXPERIMENTAL_SQLCLIENT_ENABLE_TRACE_DB_QUERY_PARAMETERS` adds parameter values: keep it off
  (personal data).
- **Server-side correlation**: `OTEL_DOTNET_EXPERIMENTAL_SQLCLIENT_ENABLE_TRACE_CONTEXT_PROPAGATION=true` sends the
  `traceparent` with `SET CONTEXT_INFO`, visible in `sys.dm_exec_sessions` and Extended Events. It costs **one extra round
  trip for nearly every command**, applies only to `CommandType.Text`, and with MARS or stored procedures can attribute
  work to the wrong trace (documented by the package). Enable it only while diagnosing with a DBA, not permanently.

## PostgreSQL

Npgsql has built-in tracing; `Npgsql.OpenTelemetry` 10.0.4 (PostgreSQL License) registers its source:

```csharp
using Npgsql;   // AddNpgsql lives in this namespace

builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddNpgsql());
```

Spans per command (and per batch), with the SQL text. There is no server-side propagation; correlate slow statements in
`pg_stat_statements` with the client spans by query text and time.

## Entity Framework Core

- The provider-level spans above are what matters: they show every command EF Core sends, with duration.
- `OpenTelemetry.Instrumentation.EntityFrameworkCore` 1.20.2-beta.1 (pre-release) adds EF-level spans; optional, and only
  the 1.20.x betas are compatible with the pinned 1.20 line.
- `TagWith("Orders: list pending")` prefixes a **constant** comment to a query so DBAs can find where it comes from
  (the `entity-framework-core` skill, troubleshooting reference); the tag is the same for every execution.
- Publish events and notifications after `SaveChangesAsync` commits (with `EnableRetryOnFailure`, after the execution
  strategy completes), inside the request's span, so they belong to the same trace.

## Keep trace identifiers out of SQL text

Do not put the trace id in SQL comments (`/* traceparent='…' */`) or query tags. Both engines cache plans or prepared
statements by the exact text: a different comment per request turns every execution into a new plan in SQL Server and
defeats Npgsql's automatic preparation. Correlate with client spans instead, or with `CONTEXT_INFO` while diagnosing.

## Redis-compatible caches (Valkey)

Commands: `OpenTelemetry.Instrumentation.StackExchangeRedis` 1.20.1-beta.1 (pre-release, Apache-2.0) turns
StackExchange.Redis's profiler output into client spans:

```csharp
builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddRedisInstrumentation());
```

It resolves the `IConnectionMultiplexer` registered by `AddRedisPatterns` (`dotnet-redis-patterns`). Being a pre-release,
add it when cache and lock latency matter; the key names appear in spans, so keep keys free of personal data (as the
`dotnet-redis-patterns` key rules already require).

Data: Redis has no trace context of its own. Work that one process writes and another processes later on its behalf
(Streams jobs, Pub/Sub commands, queued jobs) carries `traceparent` as a field, below. Fan-out broadcasts are not traced
on purpose: the `dotnet-server-sent-events` backplane entries and the `dotnet-redis-patterns` cache invalidations each
reach many clients or instances, so linking them to one request adds cost without a useful trace.

## Messages, queues and outbox rows

`MessageTraceContext` (`assets/code/Messaging`) writes and reads the W3C fields:

```csharp
// Producer, inside the request's span:
Dictionary<string, string> fields = new() { ["type"] = "order-shipped", ["data"] = payload };
MessageTraceContext.Inject(fields);   // adds traceparent (and tracestate)
// Bounded by MAXLEN, no TTL, on the noeviction instance (dotnet-redis-patterns key rules).
await database.StreamAddAsync(streamKey, [.. fields.Select(field => new NameValueEntry(field.Key, field.Value))],
    maxLength: 10_000, useApproximateMaxLength: true);

// Consumer:
using Activity? activity = MessageTraceContext.StartConsumerActivity(Telemetry.Source, "process order-shipped", fields);
logger.LogShipmentProcessed(orderId);   // this log carries the producer's TraceId
```

| Case | `continueTrace` | Result |
|---|---|---|
| One message processed soon after the request (verified in the sample: the consumer span and its logs have the request's trace id) | `true` (default) | One trace from the browser to the consumer; the consumer follows the producer's sampling decision, also with `TrustRemoteSampling = false` |
| Batches, retries, messages processed hours later | `false` | Linked to the producer's span; a new trace when no activity is current, a child of the current batch span otherwise |

- Outbox rows store `traceparent` in a column (55 characters) next to the payload; the dispatcher starts each dispatch
  with `StartConsumerActivity(source, "dispatch " + row.Type, row.TraceParent, continueTrace: false)`, linked to the request
  (`csharp-design-patterns`, Outbox, has the `TraceParent` column).
- Broker libraries with OpenTelemetry support carry the context in message headers themselves; use their
  instrumentation where it exists and `MessageTraceContext` where it does not.
- Carried fields are untrusted on read: only valid W3C values are used; otherwise the consumer span has no producer
  parent (a new trace when no activity is current).
- Only the trace context travels, never baggage.

## Storing the trace in business records

Rows written by a request can store its trace id (`char(32)`) in an audit column ("which request created or changed
this?"). Store the trace id, not personal data, and index it only if support looks rows up by it.
