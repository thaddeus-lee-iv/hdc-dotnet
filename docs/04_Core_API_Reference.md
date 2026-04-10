# Part 4: Core API Reference

The foundational endpoints manage encoding raw tokens and dictionaries into basic HDC vectors and batching them for bulk data ingest.

**Host:** `http://localhost:5055`

---

## 1. `/encode` (Text Hashing and N-Gram Bundling)
**Purpose:** Generate a semantic representation for an unpredictable block of string text.
*   The text is sanitized (CamelCase splitting, punctuation stripped).
*   It is shattered into Tri-Grams (`n=3`).
*   All mapped Tri-Gram seeds are Majority-Rule Bundled together.

**Request:**
```json
{ "Text": "Ambulance Dispatched" }
```

**Response:**
```json
{ "hex": "0xABCDEF..." } // 1024-byte hex string
```

---

## 2. `/batch-encode` (Bulk PLINQ Texts)
**Purpose:** Accelerates the `/encode` operation by accepting thousands of strings at once, utilizing `.AsParallel()` to multi-thread the calculations before dropping them into database mapping structures.

**Request:**
```json
{ "Texts": [ "Text 1", "Text 2", "Text 3", ... ] } 
```

**Response:**
```json
{ "hexVectors": [ "0x12..", "0x24..", "0x36.." ] }
```

---

## 3. `/encode-row` (Dictionary Holo-Binding)
**Purpose:** Combine highly disparate columns into a singular representation via XOR Binding.
*   **Step A (Bind):** The API reads `"Status": "Active"`, gets the Base vector for `"Status"`, gets the Base vector for `"Active"`, and `XOR`s them together to create a Bound Vector.
*   **Step B (Bundle):** The API executes Step A for every column in the JSON dictionary, and then performs a Majority Rule bundle on all of the Bound Vectors.
*   This single `"hex"` result now mathematically represents the *entire tabular row record*.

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

## 4. `/batch-encode-row` (Bulk Set-Based Insertion)
**Purpose:** Avoiding RBAR (Row-By-Row) in SQL by sending the entire Table array to C# Memory.
The array of dictionaries is broken across the parallel thread pool. Thousands of dictionaries are fully bound and bundled simultaneously.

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
