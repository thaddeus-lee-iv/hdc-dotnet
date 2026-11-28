# Part 1: Theory and Mathematics of HDC

Hyperdimensional Computing (HDC), specifically Binary Spatter Codes (BSC), replaces floating-point neural weights with wide, randomized bitstrings. Information is distributed across a high-dimensional space (8,192 dimensions in this service).

## 1. The High-Dimensional Vector Space
In this .NET implementation, $D = 8192$, giving $2^{8192}$ possible binary vectors. In a space this wide, any two randomly generated vectors are nearly orthogonal, with an expected Hamming distance of $D/2 = 4096$.

*   Similarity metric: Hamming distance. Two identical vectors have a distance of 0; two random vectors have a distance near 4096.
*   Holographic distribution: Because every bit carries an equal share of the representation, flipping 500 random bits out of 8,192 leaves ~93.9% of the vector intact, so similarity queries still match the original concept.

## 2. N-Gram Tokenization
To encode a string (such as "Dispatch"), we do not assign a single random vector to the whole word, because "Dispatch" and "Dispatched" would then be 0% similar (orthogonal).

Instead, we split the normalized string into overlapping n-grams (default $n=3$):
1. `dis`, `isp`, `spa`, `pat`, `atc`, `tch`
2. Each unique tri-gram receives a deterministic pseudo-random 8,192-bit base vector.
3. All tri-gram vectors are bundled via majority rule into a single 8,192-bit vector.
4. Because "Dispatch" and "Dispatched" share most of their tri-grams, their bundled vectors have high bit overlap.

## 3. Hybrid Semantic Signals (BPE + N-Grams)
When Tiktoken is configured, the engine combines word-scoped character n-grams with BPE subwords and stems:
1. Spelling signal (n-grams): splits cleaned words (after stopword filtering and per-word repetition capping) into overlapping 3-grams to capture prefixes, suffixes, and minor typos.
2. Subword signal (stems + BPE): adds a 4-character stem (`_STEM_...`) or short-word marker (`_W_...`) alongside space-prefixed Tiktoken `o200k_base` subword tokens (`_TK_<id>`) for position-invariant encoding.
3. Pooled signal fusion: every individual n-gram vector (weight `NgramWeight`, default `1`) and every subword/stem vector (weight `SubwordWeight`, default `2`) are pooled into a single weighted majority-rule `Bundle(...)` call rather than pre-bundling each signal separately.
4. Deterministic tie-breaking: when a bit position splits evenly (`sum * 2 == totalWeight`), `Bundle(...)` resolves the tie using a fixed deterministic bit pattern (`_HDC_TIE_BREAKER_SYS_`) rather than defaulting all ties to `0`.

## 4. The Mathematical Primitives

### A. Binding (Multiplication)
Binding merges a `Key` vector and a `Value` vector into a new vector representing their pairing via bitwise `XOR` ($\oplus$):

$$V_{bound} = V_{key} \oplus V_{value}$$

*   Orthogonality: the bound vector is orthogonal to both the Key and the Value on their own.
*   Reversibility (Unbinding): XOR is self-inverse. XORing the bound vector with the Key recovers the Value:
    $$V_{value} = V_{bound} \oplus V_{key}$$

### B. Bundling (Addition / Majority Rule)
Bundling merges multiple vectors into a set or row while retaining similarity to each constituent. Rather than averaging floats, binary vectors apply a majority-rule threshold across each bit position:

$$V_{bundle}[i] = 1 \text{ if } \sum_{j=1}^{N} V_{j}[i] > (N/2) \text{ else } 0$$

When bundling $(V_A, V_B, V_C)$, the result $V_{ABC}$ maintains a positive similarity above the ~0.50 random baseline when compared individually to $A$, $B$, or $C$. This lets multiple bound column-value pairs compress into one row vector.

### C. Permutation (Rotation/Shift)
To encode sequence order (such as timelines or paths), the engine applies cyclic bit-shifting:

$$V_{shifted}[i] = V[(i - \rho) \pmod D]$$

Where $\rho$ is the shift count. Shifting a vector by 1 bit produces a vector orthogonal to the original, so `Bundle(Permute(V_Active, 1), Permute(V_Closed, 2))` distinguishes `Active -> Closed` from `Closed -> Active`.
