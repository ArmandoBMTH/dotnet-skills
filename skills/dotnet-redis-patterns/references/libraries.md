# Libraries and servers

Dependency policy (mandatory): only permissive, royalty-free licenses valid for commercial software
(MIT, Apache-2.0, BSD or another license in the permissive allow-list of the
`csharp-design-patterns` skill), checked per exact version with its `check-licenses.sh` script.
`Microsoft.*` and `System.*` packages stay on their **10.x** line: several of them already have 11.x
versions that are not for `net10.0`.

## Packages

Versions and licenses read from the nuget.org `.nuspec` of each version, December 2026:

| Package | Version | License | Use |
|---|---|---|---|
| `StackExchange.Redis` | 3.5.0 | MIT | Client: connection, commands, `Lock*` methods, Lua, Pub/Sub |
| `Microsoft.Extensions.Caching.StackExchangeRedis` | 10.0.15 | MIT | `IDistributedCache` on Redis (HybridCache L2); 11.0.0 exists, do not use it on .NET 10 |
| `Microsoft.Extensions.Caching.Hybrid` | 10.11.1 | MIT | `HybridCache`; 11.0.x exists, do not use it on .NET 10 |
| `ZiggyCreatures.FusionCache` + `.Backplane.StackExchangeRedis` | 2.10.0 | MIT | Alternative cache with a Redis backplane, fail-safe and `HybridCache` adapter |
| `DistributedLock.Redis` | 1.1.1 | MIT | Locks with automatic extension, RedLock variant, reader-writer locks, semaphores |
| `DistributedLock.Postgres` | 1.3.2 | MIT | PostgreSQL advisory locks, transaction-scoped variant |
| `DistributedLock.SqlServer` | 1.0.7 | MIT | `sp_getapplock` locks, semaphores |
| `Testcontainers.Redis` | 4.17.0 | MIT | Starts the `valkey/valkey:9.2.1` container for integration tests (needs Docker); its dependencies are MIT and use `Microsoft.Extensions.Logging.Abstractions` 8.x |

`Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.15 declares `StackExchange.Redis` 2.7.27 or
later; referencing 3.5.0 explicitly works (verified by the integration tests of this skill).

## Servers

| Server | License | Allowed |
|---|---|---|
| Valkey 7.2 to 9.2, self-hosted | BSD-3-Clause | ✅ The only server |
| ElastiCache for Valkey, Memorystore for Valkey | Provider terms, Valkey engine | ✅ |
| Redis 7.2.x and earlier | BSD-3-Clause | ❌ Replace with Valkey |
| Redis 7.4.x | RSALv2 / SSPLv1 | ❌ Source-available |
| Redis 8.x | RSALv2 / SSPLv1 / AGPLv3 | ❌ Copyleft or source-available |
| Azure Managed Redis, Azure Cache for Redis | Provider terms, Redis engine | ❌ Use Valkey on AKS or virtual machines |
| Other Redis-compatible servers | Varies | ❌ One engine everywhere |

## Discouraged

| Item | Reason | Instead |
|---|---|---|
| `RedLock.net` 2.3.2 | MIT but without releases since April 2022 | `DistributedLock.Redis` or `RedisDistributedLock` (`assets/code`) |
| Hand-written `SETNX` + `DEL` locks | Not atomic, no expiry, unsafe release | `LockTakeAsync` / `LockReleaseAsync` |
| `BinaryFormatter` or type-embedding serializers for cached values | Insecure deserialization (`dotnet-owasp-security`) | `System.Text.Json` (HybridCache default) |
