# Part 2: .NET 8 Microservice Architecture

The HDC semantic engine is implemented as a standalone ASP.NET Core Minimal API. It is designed to act as a CPU-bound compute accelerator that offloads intense bitwise mathematics from SQL Server or the Node.js frontend.

## 1. Memory Layout: The `ulong` Array
To represent an 8,192-bit vector, the engine does not use an array of 8,192 `booleans` or `bytes`. 
It uses an array of 128 unsigned 64-bit integers (`ulong[]`).

```csharp
public const int Dimensions = 8192;
public const int UlongCount = Dimensions / 64; // 128 elements
ulong[] vector = new ulong[128];
```

**Why `ulong`?**
*   **SIMD and Cache Efficiency:** Modern 64-bit CPUs can process an entire `ulong` (64 bits) in a single CPU cycle using native XOR operations. Processing 8,192 bits requires only 128 loop iterations, fitting entirely within L1 CPU cache.
*   **Memory Footprint:** A single row representation consumes exactly 1,024 bytes (1 KB) of RAM. A batch of 100,000 vectors consumes only 100 MB of heap space.

## 2. Deterministic RNG and SHA256
When generating Base Vectors for n-grams or scalar bounds, the random generation must be perfectly deterministic. If the server restarts, hashing the word "Fire" must generate the exact same 8,192 bits, otherwise, newly ingested rows will be incompatible with historical rows in SQL.

```csharp
using var sha = SHA256.Create();
var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(token));
// Seed the Random number generator using the deterministic SHA256 prefix
var rng = new Random(BitConverter.ToInt32(hash, 0));
```

## 3. Multithreading & Concurrency

### The `ConcurrentDictionary` Backbone
The `TokenNormalizer` and `BinaryHdcEngine` maintain global vocabulary and cache lookup tables using `ConcurrentDictionary<string, ulong[]>`.
*   As vectors are computed, they are cached indefinitely. Over time, the latency of encoding drops to $O(1)$ dictionary lookups as the vocabulary warms up.
*   Thread-safe architecture allows thousands of simultaneous web requests to hit the cache concurrently without locking the thread pool.

### PLINQ Batching (`AsParallel`)
When exposing the `batch-encode` endpoints, we utilize Partitioned Language Integrated Query (PLINQ).

```csharp
var results = request.Texts.AsParallel().Select(t => engine.EncodeText(t)).ToList();
```

Instead of processing 10,000 rows sequentially (RBAR), `AsParallel()` dynamically fragments the incoming JSON array into chunks, dispatches them to all available logic cores (e.g., 24 threads on a modern CPU), and computes the XOR/Majority Rule logic concurrently. This leverages 100% of the host machine's CPU compute capacity to drastically reduce network request latency.

## 4. Endianness & SQL Server Formatting
SQL Server's `VARBINARY` natively parses Hex strings (`0xABCD...`). Converting 128 `ulong`s directly into a Byte Array (`Buffer.BlockCopy`) and then rendering via `Convert.ToHexString()` guarantees byte-alignment compatibility when inserted via `OPENJSON` or Entity Framework Core.
