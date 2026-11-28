# Part 3: SQL Server 2025 Integration

The 8,192-bit (1,024-byte) binary vector format maps directly to SQL Server 2025 `VARBINARY` and the built-in `BIT_COUNT` function.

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

```sql
DECLARE @InputVector VARBINARY(1024) = 0x8844DCA...; -- From .NET API

SELECT TOP 10 
    Id, 
    JsonData,
    -- 8192 is the total bit count; 1.0 - (MismatchedBits / 8192.0) = Normalized similarity
    ((8192.0 - BIT_COUNT(HdcVector ^ @InputVector)) / 8192.0) AS SemanticSimilarity
FROM Dispatches
ORDER BY SemanticSimilarity DESC;
```

SQL Server compiles `BIT_COUNT` to hardware `POPCNT` instructions where supported by the CPU.

## 3. Cross-Database Querying for Legacy Compatibility Levels
Databases running in SQL Server 2008 compatibility mode (Level 100) cannot call newer functions like `BIT_COUNT` or `STRING_AGG` when that database is the active execution context.

**Workaround:**
Execute the query from `master` or a sidecar database running at Compatibility Level 150 or 160, and reference the legacy table with a three-part name:

```sql
USE master; -- High Compatibility Mode Context

SELECT TOP 10 
    h.DispatchId,
    ((8192.0 - BIT_COUNT(h.HdcVector ^ 0xABCD...)) / 8192.0) AS Similarity,
    l.LegacyDataField
FROM 
    SemanticSidecar_DB.dbo.HdcVectors h
INNER JOIN 
    Legacy_DB.dbo.LegacyRecords l ON h.DispatchId = l.DispatchId
ORDER BY 
    Similarity DESC;
```

This keeps vector bitwise evaluation inside the modern compatibility context before joining to the legacy table.
