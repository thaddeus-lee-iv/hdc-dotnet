# Part 3: SQL Server 2025 Integration

The primary reason for selecting an 8,192-bit (1024-byte) Binary HDC implementation is the native, accelerated support within SQL Server 2025 for extremely fast bit-level arithmetic.

## 1. Storage Schema
An 8,192-bit vector is 1,024 bytes. In SQL Server, this is stored using the `VARBINARY` datatype.

```sql
CREATE TABLE Dispatches (
    Id INT IDENTITY(1,1) PRIMARY KEY CLUSTERED,
    DispatchDate DATETIME2 NOT NULL,
    JsonData NVARCHAR(MAX),
    -- The 1024-byte Binary Holographic Hypervector
    HdcVector VARBINARY(1024) NOT NULL
);
```

*   **Size Efficiency:** Storing a 1,024-byte vector is intensely efficient. 100 Million rows translates to exactly 102.4 GB of uncompressed data space—easily manageable entirely within the Buffer Pool RAM of an Enterprise SQL node.
*   **Indexing:** To optimize table scans, wrap the table (or column) in a **Clustered Columnstore Index (CCI)**. Vector data compresses extremely well horizontally across a columnstore.

## 2. Similarity Search using `BIT_COUNT`
In Dense Vector databases (e.g., pgvector), similarity search requires calculating Cosine Similarity ($\frac{A \cdot B}{||A|| ||B||}$) involving heavy floating-point arithmetic.

Because our HDC implementation uses Binary Vectors, similarity is simply the inverse of the **Hamming Distance**.
Hamming distance implies: "How many bits are different?"
1. `A ^ B` (`XOR`) flips all matching bits to `0` and mismatched bits to `1`.
2. `BIT_COUNT()` natively counts the `1`s.

```sql
DECLARE @InputVector VARBINARY(1024) = 0x8844DCA...; -- From .NET API

SELECT TOP 10 
    Id, 
    JsonData,
    -- 8192 is the total dimensions. 
    -- 1.0 - (MismatchedBits / TotalBits) = Percentage Similarity
    ((8192.0 - BIT_COUNT(HdcVector ^ @InputVector)) / 8192.0) AS SemanticSimilarity
FROM Dispatches
ORDER BY SemanticSimilarity DESC;
```

**Hardware Acceleration:** Modern SQL Server engines recognize `BIT_COUNT` and push the operation to the CPU's native `POPCNT` AVX instruction. This allows SQL to scan millions of rows per second natively.

## 3. The "Master Hack" (Compatibility Level Bypassing)
Your underlying UDF application (`udf-refactor`) forces some databases to target SQL Server 2008 compatibility mode (Level 100), which completely disables functions like `BIT_COUNT` and `STRING_AGG` within that context.

**The Solution:**
To perform HDC semantic searches alongside legacy data, do not execute the query within the context of the legacy Database (`USE LegacyDB`).
Instead, connect to the `master` database (or a newly generated semantic sidecar database) that runs at Compatibility Level 150/160, and execute the query by fully qualifying the legacy table name.

```sql
USE master; -- High Compatibility Mode Context

SELECT TOP 10 
    h.DispatchId,
    ((8192.0 - BIT_COUNT(h.HdcVector ^ 0xABCD...)) / 8192.0) AS Similarity,
    l.LegacyDataField
FROM 
    SemanticSidecar_DB.dbo.HdcVectors h
INNER JOIN 
    Legacy_DB.dbo.UDF_Data l ON h.DispatchId = l.DispatchId
ORDER BY 
    Similarity DESC;
```
This forces the modern Query Optimizer and execution engine to handle the vector math before joining to the legacy structures.
