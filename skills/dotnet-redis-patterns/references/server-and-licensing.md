# Servers, licenses and managed services

The dependency policy of these skills allows only permissive licenses (MIT, Apache-2.0, BSD and the
allow-list of the `csharp-design-patterns` skill). It applies to the server you run as much as to
the libraries you reference. **Valkey is the only server used**, self-hosted or managed, so
production, development and tests run the same engine. Data checked in December 2026.

## Contents
- [Server options](#server-options)
- [Redis license history](#redis-license-history)
- [Compatibility](#compatibility)
- [Managed services](#managed-services)
- [Choosing](#choosing)

## Server options

| Server | License | Latest (Dec 2026) | Used |
|---|---|---|---|
| Valkey | BSD-3-Clause, Linux Foundation | 9.2.1 | ✅ The only server. Fork of Redis 7.2.4; RESP2/RESP3; Lua with the `redis` namespace; Functions; Streams; `DELIFEQ` (9.0+) for atomic lock release |
| Redis 7.2.x and earlier | BSD-3-Clause | 7.2.17 (October 2026) | ❌ Permissive, but only patch releases; migrate to Valkey |
| Redis 7.4.x ("Community Edition") | RSALv2 or SSPLv1 | — | ❌ Source-available: not permissive |
| Redis Open Source 8.x | RSALv2, SSPLv1 or AGPLv3 | 8.12.0 | ❌ AGPLv3 is copyleft; RSAL/SSPL are source-available |
| Other Redis-compatible servers | Varies | — | ❌ Command coverage differs (for example, no Streams); one engine everywhere |

## Redis license history

- March 2024: Redis moved from BSD-3-Clause to dual RSALv2/SSPLv1 starting with 7.4.
- May 2025: Redis 8 added AGPLv3 as a third option (tri-license).
- Valkey was forked from Redis 7.2.4 under the Linux Foundation and stays BSD-3-Clause.

The client libraries (StackExchange.Redis, MIT) work with all of them; the license question is
about the server you deploy or the service you buy.

## Compatibility

- Valkey is compatible with Redis OSS 7.2 and earlier: existing clients and Lua scripts work without
  changes, so migrating from Redis 7.2 is a replacement of the server. Data files from Redis 7.4+
  are not compatible.
- Commands added after 7.2 differ between Redis and Valkey (for example `DELEX` in Redis 8.4,
  `DELIFEQ` in Valkey 9.0). The code of this skill uses the portable forms (Lua compare-and-delete,
  StackExchange.Redis `LockReleaseAsync`), so it also runs on managed Valkey versions older than 9.0.
- Commands, clients and documentation still say "Redis": the protocol and command names are shared.

## Managed services

| Provider | Offering | Used |
|---|---|---|
| AWS | ElastiCache for Valkey (up to 9.1); MemoryDB for Valkey for durable data | ✅ Choose the Valkey engine, not Redis OSS (stops at 7.1) |
| Google Cloud | Memorystore for Valkey (7.2 to 9.1) | ✅ Valkey 9.1 is the default |
| Azure | No managed Valkey service | Run Valkey on AKS or virtual machines. ❌ Azure Managed Redis and Azure Cache for Redis run Redis (Basic/Standard/Premium retire 30 September 2028, Enterprise tiers 31 March 2027) |

With a managed service, check the provider's terms and the engine version (commands available,
eviction defaults, cluster mode).

## Choosing

| Situation | Choice |
|---|---|
| Self-hosted production | Valkey (official `valkey/valkey` image or distribution packages) |
| AWS or Google Cloud | ElastiCache for Valkey or Memorystore for Valkey |
| Azure | Valkey on AKS or virtual machines |
| Local development and integration tests | Valkey in Docker; tests through Testcontainers (`Testcontainers.Redis`, MIT) |
| Already running Redis | Replace it with Valkey (drop-in for Redis 7.2 and earlier) |

Use separate instances for cache data and for coordination data (locks, claims, idempotency): the
eviction policy is per instance, and the one that suits a cache destroys locks (see
[connection-and-keys.md](connection-and-keys.md#eviction)).
