# Libraries and versions

Dependency policy (mandatory): only permissive, royalty-free licenses valid for commercial software, checked per exact
version with `check-licenses.sh` of the `csharp-design-patterns` skill. `Microsoft.*` and `System.*` packages stay on
their **10.x** line; several already have 11.x versions that are not for `net10.0`.

Versions read from nuget.org, December 2026.

## Built in (no package)

| API | Where | Use |
|---|---|---|
| `TypedResults.ServerSentEvents`, `ServerSentEventsResult<T>` | ASP.NET Core 10 shared framework (`Microsoft.AspNetCore.App`) | Writing streams |
| `SseItem<T>`, `SseFormatter`, `SseParser`, `SseParser<T>` | `System.Net.ServerSentEvents`, part of the .NET 10 runtime (`Microsoft.NETCore.App`) | Items, formatting, parsing in any .NET 10 app |
| `System.Threading.Channels`, `System.Threading.Lock` | .NET 10 runtime | Bounded buffers, the hub lock |
| Rate limiting, request timeouts, metrics | ASP.NET Core 10 / .NET 10 | Connection limits and observability |

The `System.Net.ServerSentEvents` package (10.0.15, MIT) is needed only by projects that target older frameworks;
11.0.0 targets .NET 11.

## Packages

| Package | Version | License | Use |
|---|---|---|---|
| `StackExchange.Redis` | 3.5.0 | MIT | Valkey backplane (same version as `dotnet-redis-patterns`; `AddRedisPatterns` also needs `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.15 and `Microsoft.Extensions.Caching.Hybrid` 10.11.1) |
| `Microsoft.Extensions.Http.Resilience` | 10.11.1 | MIT | Optional, for the connect phase of .NET clients |
| `xunit.v3` | 4.0.3 | Apache-2.0 | Tests |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.15 | MIT | In-memory endpoint tests; brings `Microsoft.AspNetCore.TestHost` |
| `Microsoft.Extensions.TimeProvider.Testing` | 10.11.1 | MIT | `FakeTimeProvider` for heartbeats and lifetime |
| `Testcontainers.Redis` | 4.17.0 | MIT | Valkey in Docker for backplane tests (`valkey/valkey:9.2.1`) |

## Not needed or not allowed

| Package or tool | Reason |
|---|---|
| Third-party SSE libraries for ASP.NET Core | Predate .NET 10; the built-in result and parser cover them |
| SignalR for one-way updates | Allowed (MIT, built in) but adds a protocol and gives no replay; see [choosing-a-transport.md](choosing-a-transport.md) |
| Redis server 7.4+ / 8 as backplane | Not under a permissive license; use Valkey |
| Load-testing tools under AGPL or commercial licenses | Policy; write a small load client with `SseClient` instead |
| `Microsoft.*` 11.x packages | .NET 11 line |
