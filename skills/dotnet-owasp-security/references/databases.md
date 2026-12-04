# SQL Server and PostgreSQL security

Engine hardening for .NET applications. The scripts are for reference: review them with
the DBA and apply them with the migration identity (for example, with `migrationBuilder.Sql`).

## Contents
- [Least privilege](#least-privilege)
- [Row-Level Security](#row-level-security)
- [Engine authentication](#engine-authentication)
- [Encryption in transit and at rest](#encryption-in-transit-and-at-rest)
- [Auditing](#auditing)
- [Other measures](#other-measures)

## Least privilege

Three separate identities: **owner/migrations** (DDL), **application** (DML only on
its schemas) and **read-only** (reports). The application is never `sa`/`db_owner`/`postgres` or
the owner of the tables.

**SQL Server**

```sql
-- Application identity (preferred: managed identity / Entra ID instead of a password).
-- Contained user: requires a contained database (or Azure SQL); otherwise, CREATE LOGIN + CREATE USER FOR LOGIN.
CREATE USER app_user WITH PASSWORD = '<from the secret store>';
GRANT SELECT, INSERT, UPDATE, DELETE, EXECUTE ON SCHEMA::sales TO app_user;
DENY ALTER, CONTROL, REFERENCES ON SCHEMA::sales TO app_user;

-- Migration identity (used only by the pipeline).
CREATE USER migrator WITH PASSWORD = '<from the secret store>';
ALTER ROLE db_ddladmin ADD MEMBER migrator;
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::sales TO migrator;
```

**PostgreSQL**

```sql
CREATE ROLE app_user LOGIN PASSWORD '<from the secret store>';   -- Stored as SCRAM-SHA-256.
GRANT CONNECT ON DATABASE myapp TO app_user;
GRANT USAGE ON SCHEMA sales TO app_user;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA sales TO app_user;
GRANT USAGE ON ALL SEQUENCES IN SCHEMA sales TO app_user;
ALTER DEFAULT PRIVILEGES FOR ROLE migrator IN SCHEMA sales
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app_user;

-- Only roles that need it may create objects in public (the default since PostgreSQL 15).
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
```

## Row-Level Security

RLS makes the engine filter by tenant even if the application forgets the filter or runs raw
SQL. The application sets the session's tenant when each connection is opened.

**SQL Server** (`SESSION_CONTEXT` + security policy):

```sql
CREATE SCHEMA security;
GO
CREATE FUNCTION security.fn_tenant_access(@TenantId uniqueidentifier)
RETURNS TABLE WITH SCHEMABINDING
AS RETURN SELECT 1 AS allowed
   WHERE @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS uniqueidentifier);
GO
CREATE SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON sales.Products,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON sales.Products AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON sales.Products AFTER UPDATE
    WITH (STATE = ON);
```

**PostgreSQL** (`current_setting` + policies):

```sql
ALTER TABLE sales.products ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.products FORCE ROW LEVEL SECURITY;   -- Also applies to the owner.
CREATE POLICY tenant_isolation ON sales.products
    USING (tenant_id = current_setting('app.tenant_id')::uuid)
    WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
```

With no tenant set, `SESSION_CONTEXT` returns `NULL` (no rows are visible) and `current_setting`
throws an error: both **fail closed**.

EF Core interceptor that sets the tenant on every connection (one per engine):

```csharp
public sealed class SqlServerTenantSessionInterceptor(ITenantContext tenant) : DbConnectionInterceptor
{
    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'TenantId', @value = @tenant, @read_only = 1;";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "@tenant";
        parameter.Value = tenant.TenantId;
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

public sealed class PostgreSqlTenantSessionInterceptor(ITenantContext tenant) : DbConnectionInterceptor
{
    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant, false);";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "tenant";
        parameter.Value = tenant.TenantId.ToString();
        command.Parameters.Add(parameter);
        await command.ExecuteScalarAsync(cancellationToken);
    }
}
```

- Registration: `options.AddInterceptors(serviceProvider.GetRequiredService<SqlServerTenantSessionInterceptor>())`
  with the interceptor registered as *scoped* (one tenant per request).
- With *pooling*, SQL Server clears `SESSION_CONTEXT` when the connection is reused and Npgsql
  resets the session state by default; the interceptor sets it again on every open.
- The application identity must not own the tables or have permission to
  disable the policies.

## Engine authentication

| | SQL Server | PostgreSQL |
|---|---|---|
| Preferred | Microsoft Entra ID / managed identities, or Windows authentication | Client certificates or a cloud identity provider |
| Passwords | Contained users with long passwords in a secrets vault | `password_encryption = scram-sha-256` (the default since PostgreSQL 14); never `md5`/`trust` |
| Network | Firewall open only to the application's subnets | `pg_hba.conf`: `hostssl … scram-sha-256` only from the application's networks |

## Encryption in transit and at rest

| | SQL Server | PostgreSQL |
|---|---|---|
| In transit | `Encrypt=True` (default) or `Encrypt=Strict` (TDS 8, SQL Server 2022+); no `TrustServerCertificate=True` | `SSL Mode=VerifyFull` + CA certificate; `ssl = on` on the server |
| At rest (whole database) | TDE (Transparent Data Encryption) | Volume/disk encryption or that of the managed service |
| Columns | Always Encrypted (the key never reaches the server; `Column Encryption Setting=Enabled`) | `pgcrypto` or application-level encryption |
| Backups | Encrypted backups | Encryption of the backup storage |

Always Encrypted limits queries (equality only with deterministic encryption); application-level
encryption ([data-access-efcore.md](data-access-efcore.md#sensitive-data)) is portable across engines.

## Auditing

| | SQL Server | PostgreSQL |
|---|---|---|
| Native | SQL Server Audit (logins, permission and schema changes, access to sensitive tables) | `pgaudit` extension (PostgreSQL license) + `log_connections`, `log_disconnections` |
| Data history | Temporal tables | Insert-only audit table or *triggers* |
| Destination | Outside the audited server (SIEM) | Same |

## Other measures

- **Dynamic Data Masking** (SQL Server) hides data in queries, but it is **not** a security
  boundary: a user with arbitrary queries can infer values.
- `SECURITY DEFINER` functions (PostgreSQL): set an explicit `search_path` in the function.
- Disable unused features: `xp_cmdshell`, CLR, OLE Automation (SQL Server);
  unnecessary extensions and `COPY ... PROGRAM` for application roles (PostgreSQL).
- Engine patches up to date and supported versions.
- Backups tested periodically (actual restores) and out of reach of the application
  identity (ransomware defense).
