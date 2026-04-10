# 🌌 HDC Semantic Engine (.NET)

[![Status](https://img.shields.io/badge/status-active-success.svg)]()
[![Platform](https://img.shields.io/badge/platform-.NET%208-blue.svg)]()
[![License](https://img.shields.io/badge/license-MIT-green.svg)]()

A high-performance, GPU-less Semantic Search and Encoding microservice built on **.NET 8**. It implements **Hyperdimensional Computing (HDC)**—specifically Binary Spatter Codes—to encode raw text, scalars, and sequences into massively wide 8,192-bit binary vectors.

### 🌟 Key Features
*   **Massively Parallel**: Fully asynchronous and utilizes PLINQ for multi-core batch encoding.
*   **Hardware Accelerated**: Leveraging .NET bitwise primitives for ultra-fast vector math.
*   **Zero Dependencies**: Pure C# implementation with no heavy ML weights or external vector DB requirements.
*   **SQL Native**: Designed to work flawlessly with `VARBINARY` and `BIT_COUNT` in modern SQL Server.

These binary vectors are natively compatible with **SQL Server 2025** using hardware-accelerated `BIT_COUNT` operations, allowing for real-time similarity search across tens of millions of rows without the need for specialized vector databases.

---

## 🧠 Part 1: The Underlying Technology

### What is Hyperdimensional Computing?
Traditional AI models (like OpenAI's embeddings) use Dense Vectors—arrays of floating-point numbers (e.g., thousands of decimal values) to represent semantic meaning. HDC takes a radically different, biologically inspired approach.

Instead of floating-point numbers, HDC represents everything as massive strings of `1`s and `0`s (in our case, **8,192 bits**). 
Information is distributed across the entire bitwise string, creating a **Holographic Representation**. If the vector is slightly corrupted or missing data, the overall "shape" remains perfectly intact.

### The Four Mathematical Primitives

HDC derives its power from simple, ultra-fast bitwise math operations:

1. **Generation (Hashing)**: A token (e.g., a word or n-gram) is assigned a completely random, deterministic 8,192-bit vector. Because the space is so incomprehensibly massive (2^8192 possibilities), any two randomly generated vectors are mathematically guaranteed to be ~50% similar (orthogonal). This means nothing accidentally matches.
2. **Binding (XOR `^`)**: Used to link a Key and a Value. 
   * *Math*: `Vector(Status) ^ Vector(Active) = BoundVector`
   * Binding creates a completely new vector that represents the combined concept.
3. **Bundling (Majority Rule)**: Used to merge multiple concepts into a set or "Row".
   * *Math*: If you have 5 vectors, you look at bit #1 across all 5. If there are more `1`s than `0`s, the final bound bit is `1` (Majority wins).
   * Bundling "smears" multiple concepts together. You can bundle 10 columns into a single 8,192-bit row vector, and it retains the semantic signature of *every* column.
4. **Permutation (Bit Shift `<<`)**: Used to represent sequence or order.
   * *Math*: Shifting a vector by `N` positions changes it entirely, meaning `A -> B` creates a different combined vector than `B -> A`.

---

## 🏗️ Part 2: System Architecture

* **Framework**: .NET 8 Web API
* **Data Structure**: `ulong[128]`. Because a `ulong` is 64 bits, exactly 128 `ulong` blocks equal 8,192 bits. This provides massive cache efficiency.
* **Concurrency**: 
  * In-memory vocabularies are stored in `ConcurrentDictionary`.
  * Batch processing uses `AsParallel().Select(...)` (PLINQ) to automatically distribute thousands of row encodings across all available CPU cores.
* **SQL Output**: Endpoints return `0xABCD...` Hex string formats, mapping perfectly to SQL Server's `VARBINARY(1024)`.

---

## 🚀 Part 3: API Reference

The service runs on `http://localhost:5055`. All endpoints accept and return JSON.

### 1. Standard Token & Batch Encoding
Generate base vectors for raw text. Uses N-Gram rolling windows to provide fuzzy-matching capabilities (e.g., "Fire" and "Fires" will generate highly similar vectors).

*   **`POST /encode`**
    *   **Body**: `{ "text": "Medical Emergency" }`
    *   **Returns**: `{ "hex": "0x4A2B..." }`

*   **`POST /batch-encode`** (🔥 Use for Bulk SQL Data ingestion)
    *   **Body**: `{ "texts": ["String 1", "String 2", "String 3"] }`
    *   **Returns**: `{ "hexVectors": ["0x...", "0x...", "0x..."] }`

### 2. Tabular Row Building (Set-Based SQL Integration)
Combines multiple Columns/Values into a single compressed row vector using XOR Binding and Majority Rule Bundling.

*   **`POST /encode-row`**
    *   **Body**: `{ "Status": "Active", "Type": "Medical" }`
    *   **Returns**: `{ "hex": "0x..." }`

*   **`POST /batch-encode-row`** (🔥 Use to avoid RBAR in SQL)
    *   **Body**: `[ { "Status": "Active" }, { "Status": "Closed" } ]`
    *   **Returns**: `{ "hexVectors": ["0x...", "0x..."] }`

### 3. Advanced Holographic Properties

*   **`POST /encode-row-weighted`** (Prioritize Data)
    *   Give specific columns heavier "gravity" in the final calculation.
    *   **Body**: `{ "Type": { "Value": "Medical", "Weight": 3 }, "Notes": { "Value": "Messy text", "Weight": 1 } }`

*   **`POST /encode-scalar`** (Thermometer Codes)
    *   For mathematical analog ranges (Age, Cost, Time). Progressively flips bits based on where the value sits between Min and Max.
    *   **Body**: `{ "Value": 45.0, "Min": 0.0, "Max": 100.0 }`

*   **`POST /encode-sequence`** (Timeline Permutation)
    *   Encodes the *order* of events via cyclic bit shifting.
    *   **Body**: `{ "Events": ["Pending", "Dispatched", "OnScene"] }`

*   **`POST /unbind-query`** (Cryptographic Extraction)
    *   Take a compressed Row Vector and extract a specific value out of it without destroying the vector. Computes an immediate Similarity Check if an expected value is passed.
    *   **Body**: `{ "BoundHex": "0xABCD...", "Key": "Status", "ExpectedValue": "Active" }`
    *   **Returns**: `{ "extractedHex": "...", "similarityToExpected": 0.981 }`

---

## 🛠️ Part 4: SQL Server 2025 Integration Example

To perform a semantic similarity search in SQL Server 2025 across 10 million rows in milliseconds:

```sql
DECLARE @TargetHex VARBINARY(1024) = 0xABCD...; -- The Hex string from the .NET API

SELECT TOP 5 
    Id, 
    DispatchMetadata,
    -- BIT_COUNT calculates the hamming distance instantly
    -- 8192 bits minus the mismatched bits gives total shared bits.
    ((8192.0 - BIT_COUNT(HdcVector ^ @TargetHex)) / 8192.0) AS SimilarityScore
FROM Dispatches
ORDER BY SimilarityScore DESC;
```
