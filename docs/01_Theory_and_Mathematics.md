# Part 1: Theory and Mathematics of HDC

Hyperdimensional Computing (HDC), particularly Binary Spatter Codes (BSC), replaces the traditional Neural Network approach of localized, floating-point weights with massive, randomized bit-strings. Information is distributed holographically across a very high-dimensional space (e.g., 8,192 dimensions).

## 1. The High-Dimensional Vector Space
In our .NET implementation, $D = 8192$. The total number of possible vectors is $2^{8192}$. This space is so incomprehensibly large that any two randomly generated vectors are mathematically guaranteed to be nearly orthogonal (i.e., their Hamming distance will be approximately $D/2 = 4096$). 

*   **Similarity Metric:** Hamming Distance. Two identical vectors have a distance of 0. Two random vectors have a distance of ~4096.
*   **Holographic Distribution:** Because every bit represents an equal fraction of the concept, vectors are immune to targeted corruption. If 500 random bits are flipped via database corruption, the vector still retains a 94% similarity to its original self, meaning similarity searches will still correctly identify it.

## 2. N-Gram Tokenization
To encode a string (e.g., "Dispatch"), we do not assign a single random vector to the entire word. Doing so would mean "Dispatch" and "Dispatched" would have a 0% similarity (orthogonal).

Instead, we use **N-Grams** (e.g., $n=3$):
1. `#di`, `dis`, `isp`, `spa`, `pat`, `atc`, `tch`, `ch#`
2. Each unique tri-gram is assigned a deterministic, pseudo-random 8192-bit base vector.
3. The base vectors for all tri-grams are **Bundled** (Majority Rule) into a single 8192-bit vector representing the word.
4. Because "Dispatch" and "Dispatched" share 70% of their tri-grams, their final bundled vectors will have a highly similar bit-pattern.

## 3. The Mathematical Primitives

### A. Binding (Multiplication)
Binding merges a `Key` vector and a `Value` vector into a *new* vector that represents the explicit pairing of the two concepts. It uses the bitwise `XOR` ($\oplus$) operator.

$$V_{bound} = V_{key} \oplus V_{value}$$

*   **Property 1: Orthogonal Result**. The bound vector is orthogonal to both the Key and the Value. It does not look like either of them independently.
*   **Property 2: Reversibility (Unbinding)**. XOR is self-inverse. If you XOR the bound vector with the Key, you get the Value back.
    $$V_{value} = V_{bound} \oplus V_{key}$$

### B. Bundling (Addition / Majority Rule)
Bundling merges multiple vectors into a "Set" or "Row", retaining the similarity of all constituents. Unlike Dense Embeddings (which average floats), Binary vectors use a **Majority Rule** gate across all columns.

$$V_{bundle}[i] = 1 \text{ if } \sum_{j=1}^{N} V_{j}[i] > (N/2) \text{ else } 0$$

*   **Robustness:** When bundling vectors $(V_A, V_B, V_C)$, the resulting bundle $V_{ABC}$ will have a high similarity score (low Hamming distance) when compared individually to $A$, $B$, or $C$. This is how we compress entire tabular rows into a single vector.

### C. Permutation (Rotation/Shift)
To embed structural order (e.g., Timeline Events or Sequence), we use cyclic bit-shifting.

$$V_{shifted}[i] = V[(i - \rho) \pmod D]$$

Where $\rho$ is the number of shifts. Permuting by $1$ creates a vector orthogonal to the original.
*   **Use Case:** `Bundle(Permute(V_Active, 1), Permute(V_Closed, 2))` retains the specific fact that Active happened *before* Closed.
