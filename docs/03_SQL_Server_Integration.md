# Part 3: SQL Server 2022+ & 2025 Integration

The 8,192-bit (1,024-byte) binary vector format maps to `VARBINARY(1024)` and the built-in `BIT_COUNT` function introduced in SQL Server 2022 (compatibility level 160+, including SQL Server 2025).

## 1. Storage Schema
An 8,192-bit vector fits in a fixed `VARBINARY(1024)` column:

```sql
CREATE TABLE Dispatches (
    Id INT IDENTITY(1,1) PRIMARY KEY CLUSTERED,
    DispatchDate DATETIME2 NOT NULL,
    JsonData NVARCHAR(MAX),
    -- 1024-byte Binary Holographic Hypervector
    HdcVector VARBINARY(1024) NOT NULL
);
```

*   Storage footprint: each vector takes 1,024 bytes (100 million rows equal 102.4 GB of uncompressed vector column data).
*   Indexing: a Clustered Columnstore Index (CCI) can compress and scan large tables of `VARBINARY` columns.

## 2. Similarity Search using `BIT_COUNT`
Dense vector databases (such as pgvector) compute floating-point cosine similarity ($\frac{A \cdot B}{||A|| ||B||}$). With binary vectors, similarity is derived directly from Hamming distance (the number of differing bit positions):
1. `A ^ B` (`XOR`) sets matching bits to `0` and differing bits to `1`.
2. `BIT_COUNT()` counts the `1` bits.

Because T-SQL's `^` operator does not accept two `VARBINARY` operands directly (`Msg 402`), slice each 1,024-byte vector into 128 8-byte `BIGINT` words with `GENERATE_SERIES(0, 127)` (compatibility level 160+) and `SUBSTRING`:

```sql
DECLARE @InputVector VARBINARY(1024) = 0x8844DCA...; -- From .NET API

SELECT TOP 10
    d.Id,
    d.JsonData,
    -- 8192 is the total bit count; 1.0 - (MismatchedBits / 8192.0) = Normalized similarity
    ((8192.0 - hd.MismatchedBits) / 8192.0) AS SemanticSimilarity
FROM Dispatches AS d
CROSS APPLY (
    SELECT SUM(
        BIT_COUNT(
            CAST(SUBSTRING(d.HdcVector, g.value * 8 + 1, 8) AS BIGINT)
            ^ CAST(SUBSTRING(@InputVector, g.value * 8 + 1, 8) AS BIGINT)
        )
    ) AS MismatchedBits
    FROM GENERATE_SERIES(0, 127) AS g
) AS hd
ORDER BY SemanticSimilarity DESC;
```

SQL Server compiles `BIT_COUNT` to hardware `POPCNT` instructions where supported by the CPU. For candidate sets already loaded in application memory, you can also score batches in parallel via `POST /batch-similarity`.

## 3. Cross-Database Querying for Legacy Compatibility Levels
Databases running in older compatibility modes (such as SQL Server 2008 Level 100) cannot call `BIT_COUNT` or `GENERATE_SERIES` when that database is the active execution context. Both functions require compatibility level 160+ (SQL Server 2022 or newer).

**Workaround:**
Execute the query from `master` or a sidecar database running at Compatibility Level 160+, and reference the legacy table with a three-part name:

```sql
USE master; -- Compatibility Level 160+ Context

DECLARE @InputVector VARBINARY(1024) = 0xABCD...;

SELECT TOP 10
    h.DispatchId,
    ((8192.0 - hd.MismatchedBits) / 8192.0) AS Similarity,
    l.LegacyDataField
FROM
    SemanticSidecar_DB.dbo.HdcVectors AS h
INNER JOIN
    Legacy_DB.dbo.LegacyRecords AS l ON h.DispatchId = l.DispatchId
CROSS APPLY (
    SELECT SUM(
        BIT_COUNT(
            CAST(SUBSTRING(h.HdcVector, g.value * 8 + 1, 8) AS BIGINT)
            ^ CAST(SUBSTRING(@InputVector, g.value * 8 + 1, 8) AS BIGINT)
        )
    ) AS MismatchedBits
    FROM GENERATE_SERIES(0, 127) AS g
) AS hd
ORDER BY
    Similarity DESC;
```

This keeps vector bitwise evaluation inside the modern compatibility context before joining to the legacy table.
