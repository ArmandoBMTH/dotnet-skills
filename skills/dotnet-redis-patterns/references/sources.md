# Sources

Documentation and articles consulted (December 2026), plus the behavior verified by running the
integration tests with the .NET 10 SDK (10.0.404). They were first run against an in-process
Redis-compatible server (Garnet 2.2.13); the tests now target Valkey 9.2.1 through Testcontainers.

## Servers and licenses

- [Redis licenses](https://redis.io/legal/licenses/) and [Redis 8 AGPLv3 announcement](https://redis.io/blog/agplv3/).
- [Valkey](https://github.com/valkey-io/valkey), [migration from Redis](https://valkey.io/topics/migration/), [DELIFEQ](https://valkey.io/commands/delifeq/).
- [Valkey Docker image](https://hub.docker.com/r/valkey/valkey), [Testcontainers for .NET: Redis module](https://dotnet.testcontainers.org/modules/redis/).
- [Azure Cache for Redis retirement FAQ](https://learn.microsoft.com/en-us/azure/azure-cache-for-redis/retirement-faq), [ElastiCache engine versions](https://docs.aws.amazon.com/AmazonElastiCache/latest/dg/engine-versions.html), [Memorystore for Valkey versions](https://docs.cloud.google.com/memorystore/docs/valkey/supported-versions).

## Locks and coordination

- [Redis: distributed locks](https://redis.io/docs/latest/develop/clients/patterns/distributed-locks/) — single-instance algorithm, Redlock, fencing recommendation.
- [Martin Kleppmann: How to do distributed locking](https://martin.kleppmann.com/2016/02/08/how-to-do-distributed-locking.html) and [antirez: Is Redlock safe?](http://antirez.com/news/101).
- [DistributedLock](https://github.com/madelson/DistributedLock) — Redis, PostgreSQL and SQL Server providers.
- [PostgreSQL explicit locking (advisory locks)](https://www.postgresql.org/docs/current/explicit-locking.html), [SELECT ... SKIP LOCKED](https://www.postgresql.org/docs/current/sql-select.html).
- [SQL Server sp_getapplock](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql), [table hints (READPAST, UPDLOCK)](https://learn.microsoft.com/en-us/sql/t-sql/queries/hints-transact-sql-table).
- [IETF draft: The Idempotency-Key HTTP Header Field](https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/).
- [Redis Streams](https://redis.io/docs/latest/develop/data-types/streams/) — consumer groups, pending entries, `XAUTOCLAIM`.

## Caching

- [HybridCache library in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid?view=aspnetcore-10.0) and [distributed caching](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/distributed?view=aspnetcore-10.0).
- [Azure Architecture Center: Cache-Aside pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/cache-aside).
- [Redis: cache-aside](https://redis.io/docs/latest/develop/use-cases/cache-aside/), [AWS caching best practices](https://aws.amazon.com/caching/best-practices/).
- [FusionCache backplane](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Backplane.md).

## Client and operations

- [StackExchange.Redis](https://github.com/StackExchange/StackExchange.Redis) — basics, configuration, timeouts, `KeysScan`, RESP3.
- [Redis keyspace](https://redis.io/docs/latest/develop/using-commands/keyspace/), [eviction](https://redis.io/docs/latest/develop/reference/eviction/), [security](https://redis.io/docs/latest/operate/oss_and_stack/management/security/), [ACL](https://redis.io/docs/latest/operate/oss_and_stack/management/security/acl/).

## Verified by running code

| Fact | Where it is used |
|---|---|
| `LockTakeAsync`/`LockExtendAsync`/`LockReleaseAsync` honor the owner token; `SET NX PX`, Lua compare-and-delete and `INCR` behave atomically | [distributed-locks.md](distributed-locks.md#the-single-instance-algorithm) |
| HybridCache `RemoveAsync`/`RemoveByTagAsync` do not clear other instances' memory (still stale after 31 seconds) | [caching.md](caching.md#verified-behavior) |
| `RedisCacheOptions.ConnectionMultiplexerFactory` made consumers receive different `HybridCache` instances | [connection-and-keys.md](connection-and-keys.md#one-shared-connection) |
| `RemoveByTagAsync` in one instance: another instance keeps accepting old tagged entries, also from Redis | [caching.md](caching.md#invalidation-across-instances) |
| The invalidation bus clears keys and tags in another instance and ignores wildcard or malformed messages; locks renew, report loss also when the server is unreachable, and set the fencing token atomically; claims and idempotency scripts are atomic and attempt-scoped | 28 integration tests in `assets/tests` |
| Every class in `assets/code` builds with the analyzers of `csharp-coding-standards` and warnings as errors | [SKILL.md](../SKILL.md) |
