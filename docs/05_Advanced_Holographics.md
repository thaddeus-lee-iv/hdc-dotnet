# Part 5: Advanced Holographics API

Hyperdimensional Vectors are capable of calculations that neural dense embeddings cannot easily replicate, including data extraction, timeline sequence embedding, and true analog scaling.

**Host:** `http://localhost:5055`

---

## 1. `/encode-scalar` (Thermometer Coding)
**Purpose:** Ensure that numbers that are close contextually generate binary vectors that are highly similar mathematically.
*   The engine utilizes fixed `SYS_MAX` and `SYS_MIN` bounds.
*   By mapping a scalar value onto a scale between the Min and Max vectors, deterministic flipping of the 8,192 bits occurs.
*   If `Value` is `12`, and `Min` and `Max` are `10` and `20`, the resulting vector will share 80% of its bits with `10`, and 20% of its bits with `20`, providing native SQL `<` and `>` capability strictly through `BIT_COUNT` similarity scores without needing numerical indexes.

**Request:**
```json
{
  "Value": 45.0,
  "Min": 0.0,
  "Max": 100.0
}
```

---

## 2. `/encode-sequence` (Permutation / Timelines)
**Purpose:** Embed sequential order directly into the Vector space.
*   Arrays are passed to the engine. The list is encoded.
*   Position `0` is cyclic shifted by 1. Position `1` is cyclic shifted by 2, etc.
*   The resulting vectors are then Bundled.
*   Because the vectors were shifted before they were bundled, the bundle *physically retains the order*. `A -> B` produces a significantly different hex than `B -> A`.

**Request:**
```json
{
  "Events": ["Pending", "Dispatched", "OnScene"]
}
```

---

## 3. `/encode-row-weighted` (Prioritized Binding)
**Purpose:** Same operation as `/encode-row`, but allows specific columns to carry more "gravity" during the Majority Rule check. If you apply `Weight: 5` to a certain data field, its bits are counted 5 times towards the threshold, heavily pulling the final vector closer to its semantic meaning.

**Request:**
```json
{
  "CallCategory": {
    "Value": "Emergency",
    "Weight": 10
  },
  "DispatcherName": {
    "Value": "Thad",
    "Weight": 1
  }
}
```

---

## 4. `/unbind-query` (Concept Extraction)
**Purpose:** Cryptographically extract a concept from an already compressed row using the self-reversing nature of XOR logic.
*   If you have a row's master vector `R = (K1 ^ V1) + (K2 ^ V2)`, and you XOR that row heavily with `K1`, the math naturally cancels out the $K1$ presence and isolates $V1$.
*   By passing an `ExpectedValue`, the API unbinds the raw bytes, and compares the extracted "fuzzy" vector to the ideal `ExpectedValue` vector, returning a definitive `%` match validating if that value existed in the record.

**Request:**
```json
{
  "BoundHex": "0xABCDEF1234...",
  "Key": "Status",
  "ExpectedValue": "Active"
}
```

**Response:**
```json
{ 
  "extractedHex": "0x112233...", 
  "similarityToExpected": 0.9412 
}
```
*Note: Any Similarity `> 0.65` strongly implies the concept exists in the bundle due to the extreme dimensionality.*
