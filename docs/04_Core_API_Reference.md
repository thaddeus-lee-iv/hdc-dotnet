# Part 4: Core API Reference

These endpoints encode raw strings and key-value dictionaries into 8,192-bit hypervectors, perform primitive vector operations, and run batch comparisons.

**Host:** `http://localhost:5055`

---

## 1. `/encode` (Text Hashing and Hybrid Bundling)
**Purpose:** Encode a text string into an 8,192-bit binary vector.
*   Normalizes the string (camelCase splitting, optional synonym expansion, lowercasing, and collapsing 4+ digit sequences to `0000` while preserving 2-3 character alphanumeric codes like `B1`/`B2`).
*   Filters common stopwords and tokens shorter than 2 characters, and caps repeated occurrences per word (`maxRepeatPerWord = 2`), falling back to raw tokens if every word is a stopword.
*   Extracts word-scoped character 3-grams (`n=3`) per cleaned word.
*   When Tiktoken (`o200k_base`) is enabled, emits a 4-character stem (`_STEM_...`) or short-word token (`_W_...`) plus space-prefixed BPE subword tokens (`_TK_<id>`), and pools all n-gram and subword vectors into one weighted majority-rule bundle.

**Request:**
```json
{ "Text": "Ambulance Dispatched" }
```

**Response:**
```json
{ "hex": "0xABCDEF..." }
```

---

## 2. `/batch-encode` (Bulk PLINQ Texts)
**Purpose:** Encodes a list of strings across available CPU cores using `.AsParallel()`.

**Request:**
```json
{ "Texts": [ "Text 1", "Text 2", "Text 3" ] }
```

**Response:**
```json
{ "hexVectors": [ "0x12..", "0x24..", "0x36.." ] }
```

---

## 3. `/encode-row` (Dictionary Binding and Bundling)
**Purpose:** Combines multiple columns into one row vector via XOR binding and majority-rule bundling.
*   **Bind:** For each entry such as `"Status": "Active"`, encodes `"Status"` and `"Active"` and XORs them into a bound vector.
*   **Bundle:** Applies majority rule across all bound column vectors to produce one `"hex"` vector representing the record.

**Request:**
```json
{
  "Department": "Fire",
  "Priority": "Critical",
  "Notes": "Structure fire reported."
}
```

**Response:**
```json
{ "hex": "0xABCDEF..." }
```

---

## 4. `/batch-encode-row` (Bulk Set-Based Encoding)
**Purpose:** Encodes an array of row dictionaries in parallel across CPU cores to avoid row-by-row API calls.

**Request:**
```json
[
  { "Department": "Fire", "Priority": "Critical" },
  { "Department": "Medical", "Priority": "Low" }
]
```

**Response:**
```json
{ "hexVectors": [ "0x12..", "0x24.." ] }
```

---

## 5. `/bind` & `/similarity` (Primitive Operations)
**Purpose:** Direct access to binary hypervector primitives.
*   **`/bind`**: Accepts `Key` and `Value` strings and returns their XOR-bound vector.
*   **`/similarity`**: Accepts `TextA` and `TextB` strings and returns their normalized Hamming similarity (`0.0` to `1.0`).

---

## 6. `/batch-similarity` (Parallel Similarity Ranking)
**Purpose:** Compares a query hex vector against a list of target hex vectors in parallel using PLINQ and returns results sorted by descending similarity.

**Request:**
```json
{
  "QueryHex": "0xABC...",
  "Targets": [
    { "Id": "Record_1", "Hex": "0xDEF..." },
    { "Id": "Record_2", "Hex": "0xGHI..." }
  ]
}
```

**Response:**
```json
[
  { "Id": "Record_1", "Similarity": 0.985 },
  { "Id": "Record_2", "Similarity": 0.492 }
]
```

---

## 7. `/health` & `/metrics` (Diagnostics)
*   **`GET /health`**: Returns `{ "status": "ok", "service": "BinaryHdcService", "framework": "...", "uptimeSec": ... }`.
*   **`GET /metrics`**: Returns live process CPU times, working set/GC heap memory, thread counts, GC collection counts, and total encode request counts alongside configured weights.
