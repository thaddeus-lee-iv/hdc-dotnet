# Part 2: .NET 8 Microservice Architecture

The HDC semantic engine runs as a standalone ASP.NET Core Minimal API that handles CPU-bound bitwise vector encoding outside SQL Server or upstream callers. Endpoint routing and middleware live in `Program.cs`, while request/response DTOs and Swagger examples live in `OpenApiContracts.cs`.

## 1. Memory Layout: The `ulong` Array
Rather than storing 8,192 booleans or bytes, each vector uses an array of 128 unsigned 64-bit integers (`ulong[]`):

```csharp
public const int Dimensions = 8192;
public const int UlongCount = Dimensions / 64; // 128 elements
ulong[] vector = new ulong[128];
```

*   64-bit word operations: XOR and `BitOperations.PopCount` execute across 64 bits per instruction, requiring 128 loop iterations per 8,192-bit vector.
*   Memory footprint: each vector occupies 1,024 bytes (1 KB) of element data (100,000 vectors require ~100 MB of vector payload memory).

## 2. Deterministic RNG and SHA256
Base vectors for n-grams, subword tokens, and scalar bounds must be deterministic across server restarts so newly encoded rows remain comparable to stored vectors in SQL:

```csharp
using var sha = SHA256.Create();
var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(token));
var rng = new Random(BitConverter.ToInt32(hash, 0));
```

## 3. Multithreading & Concurrency

### The `ConcurrentDictionary` Cache
`BinaryHdcEngine` maintains thread-safe token vocabulary (`_vocab`) and encoded-text (`_cache`) lookup tables using `ConcurrentDictionary<string, ulong[]>`.
*   Repeated strings hit `_cache` in $O(1)$ lookup time without recomputing tokenization or bundling.
*   Concurrent web requests read and populate both dictionaries without explicit lock contention.

### PLINQ Batching (`AsParallel`)
The batch endpoints (`/batch-encode`, `/batch-encode-row`, `/batch-encode-row-weighted`, and `/batch-similarity`) use PLINQ:

```csharp
var results = request.Texts.AsParallel().AsOrdered().Select(t => engine.EncodeText(t)).ToList();
```

`AsParallel()` partitions the input collection across worker threads so multi-item requests run across available CPU cores. `.AsOrdered()` preserves the caller's input ordering on `/batch-encode`, `/batch-encode-row`, and `/batch-encode-row-weighted`, while `/batch-similarity` sorts results by descending similarity.

## 4. Endianness & SQL Server Formatting
SQL Server `VARBINARY` parses hex strings (`0xABCD...`). Copying 128 `ulong` values with `Buffer.BlockCopy` and formatting with `Convert.ToHexString()` produces a 1,024-byte hex representation compatible with `OPENJSON` or Entity Framework Core.
