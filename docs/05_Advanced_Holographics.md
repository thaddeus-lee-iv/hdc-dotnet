# Part 5: Advanced Holographics API

These endpoints expose weighted bundling, thermometer scalar coding, sequence permutation, algebraic unbinding, and combined context packets.

**Host:** `http://localhost:5055`

---

## 1. `/encode-scalar` (Thermometer Coding)
**Purpose:** Map numeric values onto a linear bit interpolation so close numbers produce similar vectors.
*   Uses two fixed anchor vectors derived from `_SCALAR_MIN_SYS_` and `_SCALAR_MAX_SYS_`.
*   Clamps `Value` to `[Min, Max]` and deterministically selects bits from the min or max anchor based on the normalized percentage.
*   For example, `12` in `[10, 20]` shares ~80% of its bits with `10` and ~20% with `20`, enabling range proximity checks via `BIT_COUNT` similarity.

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
**Purpose:** Encode ordered event lists so sequence position affects the final vector.
*   Item `0` is cyclically shifted by 1 bit, item `1` by 2 bits, and so on (`Permute(vec, i + 1)`).
*   The shifted vectors are bundled together.
*   Because shifting produces orthogonal vectors per position, `["A", "B"]` produces a different vector than `["B", "A"]`.

**Request:**
```json
{
  "Events": ["Pending", "Dispatched", "OnScene"]
}
```

---

## 3. `/encode-row-weighted` & `/batch-encode-row-weighted` (Prioritized Binding)
**Purpose:** Works like `/encode-row`, with integer weights per field during majority-rule bundling. Setting `Weight: 10` counts that field's bound vector 10 times toward the majority threshold, pulling the combined vector closer to high-weight fields. Blank or null field values are skipped on all row and context-packet endpoints, and `/batch-encode-row-weighted` processes an array of weighted dictionaries in parallel while preserving input order.

**Request:**
```json
{
  "CallCategory": {
    "Value": "Emergency",
    "Weight": 10
  },
  "DispatcherName": {
    "Value": "Alex",
    "Weight": 1
  }
}
```

---

## 4. `/unbind-query` (Algebraic Concept Extraction)
**Purpose:** Recover an approximate value vector from a bound or bundled record using the self-inverse property of XOR.
*   Given `R = Bundle(K1 ^ V1, K2 ^ V2)`, XORing `R` with `K1` cancels `K1` and leaves a noisy approximation of `V1`.
*   If `ExpectedValue` is provided, the endpoint returns the Hamming similarity between the extracted vector and `EncodeText(ExpectedValue)`.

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
*Note: In 8,192-bit space, random unrelated vectors sit near `0.50`, so similarity well above `0.65` indicates the expected value is present in the bundle.*

---

## 5. `/encode-context-packet` (Hierarchical Metadata)
**Purpose:** Combine weighted metadata fields and an ordered path sequence into one hypervector. Requires at least one field or non-empty sequence path.
*   Weighted fields: bound and weighted the same way as `/encode-row-weighted` (blank values skipped).
*   Sequence path: each non-blank item in `SequencePath` is permuted by position (`i + 1`), bundled into a path vector, and bound to the key `"HierarchyPath"`.
*   Final bundle: merges all weighted field vectors and the bound path vector (weighted by `SequenceWeight`).

**Request:**
```json
{
  "Fields": {
    "Priority": { "Value": "Critical", "Weight": 10 },
    "System": { "Value": "Mainframe", "Weight": 2 }
  },
  "SequencePath": ["Global", "NorthAmerica", "Production"],
  "SequenceWeight": 5
}
```
