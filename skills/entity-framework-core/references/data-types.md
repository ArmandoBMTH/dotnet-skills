# Data types and limits by use

Every column must have a type and a limit that reflect **what the data represents**, not the
maximum the engine allows. A 1 GB name or an amount stored as `float` are design errors.

## Contents
- [Principles](#principles)
- [How it maps in EF Core](#how-it-maps-in-ef-core)
- [General text catalog](#general-text-catalog)
- [Data regulated by an official specification](#data-regulated-by-an-official-specification)
- [Numbers](#numbers)
- [Dates and times](#dates-and-times)
- [Other types](#other-types)
- [Differences between SQL Server and PostgreSQL](#differences-between-sql-server-and-postgresql)

## Principles

1. **Limit by meaning**: the length comes from a standard (Internet RFC, ISO, ITU, the official
   domain specification) or from a documented business convention. Never "just in case".
2. **No unbounded text by default**: `nvarchar(max)` / `text` only for truly free and long content
   (documents, long notes), and never as an index column.
3. **Exactness for money**: `decimal` with explicit precision and scale; never `float`/`double`
   or the `money` type.
4. **Unicode only where needed**: names and free text in Unicode; ASCII codes (ISO, SKU, technical
   identifiers) without Unicode in SQL Server (`varchar`, half the space).
5. **Fixed length only if the data is fixed**: `char(n)` for constant-length values (currency
   code, country code).
6. **Deliberate nullability**: `NOT NULL` by default; `NULL` only if "not applicable / unknown" is a
   valid business state.
7. **The limit is validated in two places**: the database (integrity) and the API (clear
   messages). Use the same constants ([../assets/code-first/DbFieldLengths.cs](../assets/code-first/DbFieldLengths.cs)).

## How it maps in EF Core

| Intent | Configuration (Fluent API) | SQL Server | PostgreSQL |
|---|---|---|---|
| Unicode text with a limit | `HasMaxLength(200)` | `nvarchar(200)` | `character varying(200)` |
| ASCII text with a limit | `HasMaxLength(50).IsUnicode(false)` | `varchar(50)` | `character varying(50)` (`IsUnicode` does not apply) |
| Fixed-length text | `HasMaxLength(3).IsFixedLength()` | `nchar(3)` (`char(3)` with `IsUnicode(false)`) | `character(3)` |
| Exact decimal | `HasPrecision(19, 4)` | `decimal(19,4)` | `numeric(19,4)` |
| Date and time with precision | `HasPrecision(3)` on `DateTime`/`DateTimeOffset` | `datetime2(3)` / `datetimeoffset(3)` | `timestamp(3) with time zone` |
| Required | Non-nullable property or `IsRequired()` | `NOT NULL` | `NOT NULL` |

Global conventions to avoid repetition (in the `DbContext`):

```csharp
public static class ModelConventions
{
    // Call from DbContext.ConfigureConventions(configurationBuilder).
    public static void Apply(ModelConfigurationBuilder configurationBuilder)
    {
        // No string is left unbounded by omission; special cases are configured explicitly.
        configurationBuilder.Properties<string>().HaveMaxLength(DbFieldLengths.Title);
        configurationBuilder.Properties<decimal>().HavePrecision(19, 4);
        configurationBuilder.Properties<DateTime>().HavePrecision(3);
        configurationBuilder.Properties<DateTimeOffset>().HavePrecision(3);
    }
}
```

The convention is a safety net; each important property declares its own limit.

## General text catalog

| Data | Length | Unicode | Fixed | Source |
|---|---|---|---|---|
| Given name(s) / one family name | 100 | Yes | No | Convention |
| Full name of a person | 200 | Yes | No | Convention |
| Legal or registered name | 300 | Yes | No | Convention |
| Email | 254 | No | No | Standard: RFC 5321 (256-octet path with `<>`) and RFC 3696, erratum 1690 |
| Normalized phone number | 16 (`+` and up to 15 digits) | No | No | Standard ITU-T E.164 |
| URL | 2048 | No | No | Practical convention (there is no normative limit) |
| User name / login | 64 | Yes | No | Convention |
| Account or registration number | 30 | No | No | Convention: take the length from the format of whoever assigns it |
| Country | 2 or 3 | No | Yes | Standard ISO 3166-1 alpha-2 / alpha-3 |
| Currency | 3 | No | Yes | Standard ISO 4217 |
| Language / culture | 35 | No | No | Standard BCP 47 (RFC 5646) |
| IBAN / BIC | 34 / 11 | No | No | Standards ISO 13616 / ISO 9362 |
| Address line / city / region | 200 / 100 / 100 | Yes | No | Convention |
| Postal code | 20 | No | No | Convention (formats differ by country) |
| Internal code, SKU | 50 | No | No | Convention |
| Document number or series | 40 | Yes | No | Convention |
| Title, product name | 200 | Yes | No | Convention |
| Description | 1000 | Yes | No | Convention |
| Notes / comments | 4000 | Yes | No | Convention (the maximum `nvarchar(n)` without `max`) |
| Enum stored as text | 30 | No | No | Convention |
| IP address (text) | 45 | No | No | Standard: longest textual form of IPv6 (use `inet` in PostgreSQL) |
| UUID as text | 36 | No | Yes | Standard RFC 9562 (better as a `Guid`: 16 bytes) |
| SHA-256 hash (hex) | 64 | No | Yes | Standard: 32 bytes in hexadecimal (better `binary(32)` / `bytea`) |
| MIME type | 255 | No | No | Standard RFC 6838 (type and subtype of up to 127 each) |
| File name | 255 | Yes | No | Convention (the usual file system limit) |

**Email**: store it normalized (trimmed, lowercase) or with case-insensitive comparison: in SQL
Server the default collation (`*_CI_*`) already is; in PostgreSQL use `citext` or a unique index
on `lower(email)` (see [postgresql.md](postgresql.md#case-sensitivity-and-searches)).

## Data regulated by an official specification

When the domain exchanges data with an official standard (payments, foreign trade,
healthcare, regulatory reports), **the specification rules**: the lengths, decimals and code lists
in the database must match it, or the system will accept data that is later rejected.

1. Get the current official schema (XSD, JSON Schema or OpenAPI) from the agency's source.
2. Extract its restrictions. For XSD:

   ```bash
   bash ${CLAUDE_SKILL_DIR}/scripts/extract-xsd-limits.sh official-schema.xsd
   ```

   It turns each `maxLength`, `length`, `totalDigits`, `fractionDigits` and code list
   (`enumeration`) into a suggested SQL type: `length=5` → `char(5)`, `maxLength=40` →
   `varchar/nvarchar(40)`, a decimal with 6 decimal places → `decimal(p,6)`, a list of
   3-character codes → `char(3)`.
   For JSON Schema or OpenAPI, take `maxLength`, `minLength`, `pattern`, `multipleOf` and `enum`.
3. Record those limits as constants in `DbFieldLengths` with a reference to the specification field.
4. Large code lists from the specification (thousands of keys): a catalog table with the code as
   the natural key (`char(n)`), loaded from the official source, and FKs from the tables that use it.
5. If the schema defines no limit for a text, apply a convention and document it.
6. Review the specification with every new version: a length change is a migration.

## Numbers

| Data | Type | SQL Server | PostgreSQL | Reason |
|---|---|---|---|---|
| General monetary amounts | `decimal` | `decimal(19,4)` | `numeric(19,4)` | 15 integer digits and 4 decimals for intermediate rounding; 9 bytes in SQL Server |
| Unit price or amount with more decimals (regulatory rules, currencies) | `decimal` | `decimal(19,6)` | `numeric(19,6)` | When the specification requires 6 decimals |
| Fractional quantity (weight, volume) | `decimal` | `decimal(18,6)` | `numeric(18,6)` | Units with decimals |
| Exchange rate | `decimal` | `decimal(18,6)` | `numeric(18,6)` | The usual 6-decimal convention |
| Discount or commission rate (0.075000) | `decimal` | `decimal(9,6)` | `numeric(9,6)` | A fraction with 6 decimals |
| Percentage 0–100 with 2 decimals | `decimal` | `decimal(5,2)` | `numeric(5,2)` | Convention + `CHECK` constraint |
| Counters, whole-unit stock | `int` | `int` | `integer` | `long`/`bigint` only if it can exceed 2,147,483,647 |
| Numeric keys of large tables | `long` | `bigint` | `bigint` | Identity |
| Age, day, month, priority | `short`/`byte` | `smallint`/`tinyint` | `smallint` | Bounded range |

`decimal` storage in SQL Server: precision 1–9 → 5 bytes, 10–19 → 9, 20–28 → 13, 29–38 → 17.
Choosing 19 instead of 20 saves 4 bytes per value. PostgreSQL `numeric` takes variable space
according to the actual digits.

Never: `float`/`real`/`double` for money (binary rounding) or `money` (SQL Server: fixed scale of
4 decimals; PostgreSQL: depends on `lc_monetary`).

## Dates and times

| Data | .NET | SQL Server | PostgreSQL | Rule |
|---|---|---|---|---|
| Instant (when something happened) | `DateTimeOffset` or UTC `DateTime` | `datetimeoffset(3)` / `datetime2(3)` | `timestamp(3) with time zone` | Store in UTC; mandatory in PostgreSQL |
| Date without time (due date, birth date) | `DateOnly` | `date` | `date` | No time zone |
| Time of day (schedules) | `TimeOnly` | `time(0)` | `time(0) without time zone` | |
| Local date/time with legal value (the one printed on a document) | `DateTime` (Kind Unspecified) | `datetime2(0)` | `timestamp(0) without time zone` (requires `HasColumnType`) | When a standard defines the document's local time, without a zone |
| Auditing (`CreatedAt`, `UpdatedAt`) | `DateTimeOffset` | `datetimeoffset(3)` | `timestamptz(3)` | Instants in UTC |

- In PostgreSQL, **every** `DateTime` maps to `timestamp with time zone` (verified, even with
  `HasPrecision`); for a local time without a zone declare
  `HasColumnType("timestamp(0) without time zone")` in that engine's configuration.
- Use `datetime2`/`datetimeoffset`, not `datetime` (smaller range and ~3 ms precision).
- Precision matters: `datetime2(0)` takes 6 bytes; `datetime2(7)` (the default) takes 8.
- A legal date in local time is different data from the technical UTC instant: store both if you
  need them.

## Other types

| Data | Recommendation |
|---|---|
| Boolean | `bool` → `bit` / `boolean`, `NOT NULL` with an explicit default value |
| Enum | Text (`HasConversion<string>()` + `HasMaxLength(30)`), readable and stable when reordered; or `smallint`; in PostgreSQL, a native enum (see [postgresql.md](postgresql.md#enums)) |
| Identifiers | `int`/`long` identity or a `Guid` generated by EF ([sqlserver.md](sqlserver.md#keys-and-value-generation)) |
| Semi-structured document | A complex type with `ToJson()` → `json`/`nvarchar(max)` in SQL Server, `jsonb` in PostgreSQL |
| Files | Outside the database (object storage); in the database: path, MIME type, size (`bigint`) and hash |
| Hash / signature | `byte[]` → `binary(32)` / `bytea` (half the space of hexadecimal) |
| Coordinates | `decimal(9,6)` latitude/longitude, or spatial types (NetTopologySuite) if there are geographic queries |

## Differences between SQL Server and PostgreSQL

| Topic | SQL Server | PostgreSQL |
|---|---|---|
| Performance by declared length | `varchar(n)` up to 8000 bytes and `nvarchar(n)` up to 4000 byte pairs; `(max)` is stored off-row when large and **cannot be an index key** | "There is no performance difference" between `text`, `varchar(n)` and `char(n)` (except `char` padding): the limit is about integrity, not speed |
| Unicode | `nvarchar` (2 bytes per character) vs `varchar`; since SQL Server 2019, UTF-8 collations allow Unicode in `varchar` | All text is Unicode according to the database encoding (UTF-8) |
| Index key limit | 900 bytes (clustered) / 1700 bytes (nonclustered); 32 key columns | B-tree entry up to ~1/3 of a page (~2.7 KB); 32 columns including `INCLUDE` |
| Rows | 8,060 bytes per row; each non-null `(max)` column reserves 24 bytes | Large values are compressed and moved to TOAST automatically |
| Text comparison | Case-insensitive with the default collation | Case-sensitive: `citext`, `ILIKE` or ICU collations |

Practical implication in SQL Server: an index key with `nvarchar(500)` + `nvarchar(500)` (2000
bytes) exceeds the possible 1700 bytes: sizing columns properly avoids indexes that fail when long
data is inserted. The [../scripts/review-schema.sh](../scripts/review-schema.sh) script estimates
that size.
