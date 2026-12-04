# Schema proposal: <entity or module>

**Engine(s)**: <SQL Server | PostgreSQL> · **Approach**: <Code First | Database First>

## Context
- What it represents: <description>
- Business identifier: <SKU, series+number, email…>
- Expected volume: <current rows / yearly growth>
- Frequent queries:
  1. <filter + order>
  2. <lookup by …>

## Columns

| Column | Category | .NET | SQL Server | PostgreSQL | Null | Limit / precision | Source of the limit |
|---|---|---|---|---|---|---|---|
| Email | Contact | `string` | `varchar(254)` | `varchar(254)` | No | 254 | RFC 5321 / RFC 3696 |
| | | | | | | | |

## Relationships

| Relationship | Cardinality | Mandatory FK | OnDelete | Reason |
|---|---|---|---|---|
| | | | | |

## Constraints

| Type | Definition | Business rule |
|---|---|---|
| UNIQUE | (TenantId, Email) WHERE not deleted | One email per company |
| CHECK | Total >= 0 | Non-negative amounts |

## Indexes

| Index | Columns (order) | Included | Filter | Query it serves |
|---|---|---|---|---|
| | | | | |

## Verification
- [ ] Generated SQL reviewed on each engine (`dotnet ef dbcontext script`)
- [ ] `review-schema.sh` without errors (warnings justified below)
- [ ] Lengths shared with the API validation (`DbFieldLengths`)
- [ ] Existing data does not exceed the new limits (if it is a change)

## Justified exceptions
- <unbounded column / extra index>: <reason>
