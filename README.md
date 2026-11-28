# HDC Semantic Engine (.NET)

[![Status](https://img.shields.io/badge/status-active-success.svg)]()
[![Platform](https://img.shields.io/badge/platform-.NET%208-blue.svg)]()
[![License](https://img.shields.io/badge/license-MIT-green.svg)]()

A CPU-only semantic search and encoding microservice built on **.NET 8**. It implements Hyperdimensional Computing (HDC), specifically Binary Spatter Codes, to encode raw text, scalars, and sequences into 8,192-bit binary vectors.

### Key Features
*   Parallel batch endpoints use ordered PLINQ (`AsParallel().AsOrdered()`) to encode rows across CPU cores while preserving input order.
*   Bitwise vector math runs directly on 64-bit `ulong` primitives via `BitOperations.PopCount` and XOR.
*   Hybrid tokenization pools word-scoped character n-grams (spelling) with 4-char stems and Tiktoken BPE subwords (subword meaning) into a single weighted bundle.
*   Requires no GPU, no neural model weights, and no external vector database (runs on .NET 8 with `Microsoft.ML.Tokenizers` for BPE subwords).
*   Outputs 1,024-byte hex strings compatible with `VARBINARY(1024)` and `BIT_COUNT` in SQL Server 2025.

These binary vectors work directly with SQL Server 2025 `BIT_COUNT` queries, allowing Hamming similarity searches inside SQL without a separate vector database.

---

## Quick Start

* **Prerequisites**: .NET 8 SDK
* **Run**:
  ```bash
  dotnet run --project BinaryHdcService.csproj
  ```
* **Test**:
  ```bash
  dotnet test hdc-dotnet.sln
  ```
* **Swagger UI**: `http://localhost:5055/swagger`
* **Configuration**: Hybrid weights default to `Hdc:NgramWeight = 1` and `Hdc:SubwordWeight = 2`. Override them in `appsettings.json` or via environment variables (`Hdc__NgramWeight`, `Hdc__SubwordWeight`).

---

## Documentation

* [Part 1: Theory and Mathematics of HDC](docs/01_Theory_and_Mathematics.md)
* [Part 2: .NET 8 Microservice Architecture](docs/02_Architecture_DotNet.md)
* [Part 3: SQL Server 2022+ & 2025 Integration](docs/03_SQL_Server_Integration.md)
* [Part 4: Core API Reference](docs/04_Core_API_Reference.md)
* [Part 5: Advanced Holographics API](docs/05_Advanced_Holographics.md)

---

## Part 1: The Underlying Technology

### What is Hyperdimensional Computing?
Neural embedding models use dense vectors of floating-point numbers (often hundreds or thousands of decimals) to represent text. HDC represents concepts as long binary bitstrings (`1`s and `0`s), here **8,192 bits**.

Information is distributed across the entire bitstring as a holographic representation. If some bits are corrupted or dropped, the overall bit pattern still resembles the original vector.

### The Four Mathematical Primitives

HDC relies on four bitwise operations:

1. **Generation (Hashing)**: Each token (such as a word, n-gram, or subword ID) gets a deterministic pseudo-random 8,192-bit vector seeded from its SHA-256 hash. In 8,192-bit space ($2^{8192}$ possibilities), any two random vectors are ~50% similar (orthogonal), so unrelated tokens do not collide accidentally.
2. **Binding (XOR `^`)**: Associates a Key and a Value:
   * `Vector(Status) ^ Vector(Active) = BoundVector`
   * Binding yields a vector orthogonal to both inputs that represents the combined pair.
3. **Bundling (Majority Rule)**: Merges multiple concepts into a set or row:
   * At each bit position `0..8191`, if more input vectors have `1` than `0` (weighted if weights are supplied), the output bit is `1`.
   * Multiple bound column vectors can be bundled into a single 8,192-bit row vector that retains similarity to each constituent pair.
4. **Permutation (Cyclic Bit Shift)**: Encodes sequence or order:
   * Shifting a vector by `N` positions makes it orthogonal to the unshifted vector, so `A -> B` produces a different bundled vector than `B -> A`.

---

## Part 2: System Architecture

* **Framework**: .NET 8 Minimal Web API
* **Data Structure**: `ulong[128]`. At 64 bits per `ulong`, 128 elements equal 8,192 bits (1,024 bytes).
* **Concurrency**:
  * In-memory token and text caches in `BinaryHdcEngine` use `ConcurrentDictionary`.
  * Batch encoding uses `AsParallel().AsOrdered().Select(...)` (PLINQ) to distribute work across available CPU cores while preserving input order.
* **SQL Output**: Endpoints return `0x`-prefixed hex strings mapping directly to SQL Server `VARBINARY(1024)`.

---

## Part 3: API Reference

By default, the service listens on `http://localhost:5055` (with Swagger UI at `/swagger`). All endpoints accept and return JSON.

### 1. Standard Token & Batch Encoding
Generates base vectors for raw text using hybrid character n-grams and Tiktoken BPE subwords so spelling variants (e.g., "Fire" and "Fires") share high similarity.

*   **`POST /encode`**
    *   **Body**: `{ "text": "Medical Emergency" }`
    *   **Returns**: `{ "hex": "0x4A2B..." }`

*   **`POST /batch-encode`** (bulk SQL ingestion)
    *   **Body**: `{ "texts": ["String 1", "String 2", "String 3"] }`
    *   **Returns**: `{ "hexVectors": ["0x...", "0x...", "0x..."] }`

*   **`POST /bind`** (XOR key-value binding)
    *   **Body**: `{ "key": "Status", "value": "Active" }`
    *   **Returns**: `{ "hex": "0x..." }`

*   **`POST /similarity`** (Hamming similarity)
    *   **Body**: `{ "textA": "Cloud Engineer", "textB": "Systems Architect" }`
    *   **Returns**: `{ "similarity": 0.7124 }`

### 2. Tabular Row Building (Set-Based SQL Integration)
Combines multiple column/value pairs into a single row vector using XOR binding and majority-rule bundling.

*   **`POST /encode-row`**
    *   **Body**: `{ "Status": "Active", "Type": "Medical" }`
    *   **Returns**: `{ "hex": "0x..." }`

*   **`POST /batch-encode-row`** (set-based batch alternative to row-by-row calls)
    *   **Body**: `[ { "Status": "Active" }, { "Status": "Closed" } ]`
    *   **Returns**: `{ "hexVectors": ["0x...", "0x..."] }`

### 3. Advanced Holographic Operations

*   **`POST /encode-row-weighted`**
    *   Applies integer weights so priority columns exert greater influence in majority-rule bundling.
    *   **Body**: `{ "Type": { "Value": "Medical", "Weight": 3 }, "Notes": { "Value": "Messy text", "Weight": 1 } }`

*   **`POST /batch-encode-row-weighted`**
    *   Ordered parallel batch version of `/encode-row-weighted`.
    *   **Body**: `[ { "Type": { "Value": "Medical", "Weight": 3 } }, { "Type": { "Value": "Fire", "Weight": 2 } } ]`
    *   **Returns**: `{ "hexVectors": ["0x...", "0x..."] }`

*   **`POST /encode-scalar`** (Thermometer Codes)
    *   Encodes numeric ranges (such as age, cost, or time) by interpolating bits between min and max anchor vectors.
    *   **Body**: `{ "Value": 45.0, "Min": 0.0, "Max": 100.0 }`

*   **`POST /encode-sequence`** (Timeline Permutation)
    *   Encodes event order via cyclic bit shifting.
    *   **Body**: `{ "Events": ["Pending", "Dispatched", "OnScene"] }`

*   **`POST /unbind-query`** (Algebraic Extraction)
    *   XORs a bound row vector with a key vector to recover the associated value vector, and optionally scores it against an expected value.
    *   **Body**: `{ "BoundHex": "0xABCD...", "Key": "Status", "ExpectedValue": "Active" }`
    *   **Returns**: `{ "extractedHex": "...", "similarityToExpected": 0.981 }`

*   **`POST /encode-context-packet`**
    *   Combines weighted metadata fields with a permuted hierarchical path bound to `HierarchyPath`.
    *   **Body**: `{ "Fields": { "Role": { "Value": "Admin", "Weight": 5 } }, "SequencePath": ["US", "West"] }`

*   **`POST /batch-similarity`**
    *   Compares a query vector against a batch of target vectors in parallel.
    *   **Returns**: Ranked list of `{ "Id": "...", "Similarity": 0.95 }`.

### 4. Diagnostics

*   **`GET /health`**: Liveness check returning service status, .NET runtime version, and uptime in seconds.
*   **`GET /metrics`**: Process-level CPU, memory, GC, thread, and encode request counters.

---

## Part 4: SQL Server 2022+ & 2025 Integration Example

`BIT_COUNT` and `GENERATE_SERIES` require SQL Server 2022+ (compatibility level 160+, including SQL Server 2025). Because T-SQL's `^` (XOR) operator requires integer operands rather than `VARBINARY`, slice each 1,024-byte `VARBINARY(1024)` vector into 128 8-byte `BIGINT` words for exact in-SQL Hamming scoring (or send candidate hex vectors to `POST /batch-similarity` for parallel API-side scoring):

```sql
DECLARE @TargetHex VARBINARY(1024) = 0xABCD...; -- 8,192-bit (1,024-byte) hex value from the .NET API

SELECT TOP 10
    d.Id,
    d.DispatchMetadata,
    ((8192.0 - hd.MismatchedBits) / 8192.0) AS SimilarityScore
FROM Dispatches AS d
CROSS APPLY (
    SELECT SUM(
        BIT_COUNT(
            CAST(SUBSTRING(d.HdcVector, g.value * 8 + 1, 8) AS BIGINT)
            ^ CAST(SUBSTRING(@TargetHex, g.value * 8 + 1, 8) AS BIGINT)
        )
    ) AS MismatchedBits
    FROM GENERATE_SERIES(0, 127) AS g
) AS hd
WHERE hd.MismatchedBits < 1600 -- Optional filter for > ~80.5% similarity
ORDER BY SimilarityScore DESC;
```
