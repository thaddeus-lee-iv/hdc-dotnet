using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace BinaryHdcService
{
    /// <summary>
    /// Core engine for Hyperdimensional Computing (HDC) operations using Binary Spatter Codes.
    /// This engine represents data as 8,192-bit binary vectors and provides primitives for 
    /// binding, bundling, permutation, and similarity measurement.
    /// </summary>
    public class BinaryHdcEngine
    {
        /// <summary>
        /// The dimensionality of the hypervectors (8,192 bits).
        /// </summary>
        public const int Dimensions = 8192;

        /// <summary>
        /// The number of 64-bit unsigned integers required to represent the hypervector.
        /// </summary>
        public const int UlongCount = Dimensions / 64; // 128 elements

        private readonly TokenNormalizer _normalizer;
        private readonly ConcurrentDictionary<string, ulong[]> _vocab = new();
        private readonly ConcurrentDictionary<string, ulong[]> _cache = new();

        /// <summary>
        /// Weight applied to the character n-gram signal during hybrid bundling.
        /// Higher values give more influence to spelling-level similarity.
        /// </summary>
        public int NgramWeight { get; set; } = 1;

        /// <summary>
        /// Weight applied to the BPE subword signal during hybrid bundling.
        /// Higher values give more influence to semantic-level similarity.
        /// </summary>
        public int SubwordWeight { get; set; } = 1;

        /// <summary>
        /// Controls whether hybrid encoding (n-grams + subwords) is active.
        /// When false, only n-grams are used (original behavior).
        /// </summary>
        public bool HybridEnabled => _normalizer.HasTiktoken;

        /// <summary>
        /// Initializes a new instance of the <see cref="BinaryHdcEngine"/> class.
        /// </summary>
        /// <param name="normalizer">The token normalizer used for text preprocessing.</param>
        /// <param name="ngramWeight">Weight for the character n-gram signal (default 1).</param>
        /// <param name="subwordWeight">Weight for the BPE subword signal (default 1).</param>
        public BinaryHdcEngine(TokenNormalizer normalizer, int ngramWeight = 1, int subwordWeight = 1)
        {
            _normalizer = normalizer;
            NgramWeight = ngramWeight > 0 ? ngramWeight : 1;
            SubwordWeight = subwordWeight > 0 ? subwordWeight : 1;
        }

        /// <summary>
        /// Generates or retrieves a deterministic random bit vector for a given string token.
        /// </summary>
        /// <param name="token">The string token (e.g., word or n-gram) to vectorize.</param>
        /// <returns>An 8,192-bit hypervector represented as an array of ulongs.</returns>
        private ulong[] GetTokenVector(string token)
        {
            return _vocab.GetOrAdd(token, t =>
            {
                using var sha = SHA256.Create();
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(t));
                var rng = new Random(BitConverter.ToInt32(hash, 0));
                var vec = new ulong[UlongCount];
                var buffer = new byte[8];
                for (int i = 0; i < UlongCount; i++)
                {
                    rng.NextBytes(buffer);
                    vec[i] = BitConverter.ToUInt64(buffer, 0);
                }
                return vec;
            });
        }

        /// <summary>
        /// Encodes a block of text into a single 8,192-bit hypervector.
        /// When Tiktoken is configured, produces a hybrid vector by bundling both
        /// the character n-gram signal and the BPE subword signal with adjustable weights.
        /// </summary>
        /// <param name="text">The raw text to encode.</param>
        /// <returns>A holographic representation of the input text.</returns>
        public ulong[] EncodeText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new ulong[UlongCount];

            return _cache.GetOrAdd(text, t =>
            {
                // 1. Character n-gram signal (spelling-level)
                var ngrams = _normalizer.GetNGrams(t);
                var ngramVec = ngrams.Count > 0
                    ? Bundle(ngrams.Select(GetTokenVector).ToList())
                    : new ulong[UlongCount];

                // 2. If Tiktoken is not available, return the n-gram vector (original behavior)
                if (!HybridEnabled)
                    return ngramVec;

                // 3. BPE subword signal (semantic-level)
                var subwords = _normalizer.GetSubwordTokens(t);
                var subwordVec = subwords.Count > 0
                    ? Bundle(subwords.Select(GetTokenVector).ToList())
                    : new ulong[UlongCount];

                // 4. Hybrid bundle with adjustable weighting
                return Bundle(
                    new List<ulong[]> { ngramVec, subwordVec },
                    new List<int> { NgramWeight, SubwordWeight }
                );
            });
        }

        /// <summary>
        /// Combines multiple hypervectors into a single vector using the Majority Rule (Bundling).
        /// This creates a set-like representation where the result is similar to all its components.
        /// </summary>
        /// <param name="vectors">The list of hypervectors to bundle.</param>
        /// <param name="weights">Optional weights for each vector to prioritize certain information.</param>
        /// <returns>The bundled hypervector.</returns>
        public ulong[] Bundle(IReadOnlyList<ulong[]> vectors, IReadOnlyList<int>? weights = null)
        {
            if (vectors == null || vectors.Count == 0) return new ulong[UlongCount];
            var result = new ulong[UlongCount];
            
            int totalWeight = weights?.Sum() ?? vectors.Count;
            int threshold = totalWeight / 2;

            for (int block = 0; block < UlongCount; block++)
            {
                ulong blockResult = 0;
                for (int bit = 0; bit < 64; bit++)
                {
                    ulong mask = 1UL << bit;
                    int sum = 0;
                    for (int v = 0; v < vectors.Count; v++) 
                    {
                        if ((vectors[v][block] & mask) != 0) 
                        {
                            sum += weights != null ? weights[v] : 1;
                        }
                    }

                    if (sum > threshold)
                    {
                        blockResult |= mask;
                    }
                }
                result[block] = blockResult;
            }
            return result;
        }

        /// <summary>
        /// Binds two hypervectors using the XOR operation.
        /// Binding is used to associate a key with a value or create compositional structures.
        /// The result is orthogonal to both inputs (dissimilar).
        /// </summary>
        /// <param name="a">The first hypervector.</param>
        /// <param name="b">The second hypervector.</param>
        /// <returns>The bound hypervector.</returns>
        public ulong[] Bind(ulong[] a, ulong[] b)
        {
            var result = new ulong[UlongCount];
            for (int i = 0; i < UlongCount; i++) result[i] = a[i] ^ b[i];
            return result;
        }
        
        /// <summary>
        /// Unbinds a hypervector from a bound pair.
        /// In Binary Spatter Codes, Unbind is mathematically identical to <see cref="Bind"/>.
        /// </summary>
        /// <param name="bound">The result of a previous Bind operation.</param>
        /// <param name="key">The key to unbind.</param>
        /// <returns>The approximate original value hypervector.</returns>
        public ulong[] Unbind(ulong[] bound, ulong[] key) => Bind(bound, key);

        /// <summary>
        /// Calculates the cosine similarity (which corresponds to normalized Hamming distance in binary space) 
        /// between two hypervectors.
        /// </summary>
        /// <param name="a">First hypervector.</param>
        /// <param name="b">Second hypervector.</param>
        /// <returns>A value between 0.0 and 1.0, where 1.0 is identical.</returns>
        public double Similarity(ulong[] a, ulong[] b)
        {
            int distance = 0;
            for (int i = 0; i < UlongCount; i++)
            {
                distance += BitOperations.PopCount(a[i] ^ b[i]);
            }
            return 1.0 - ((double)distance / Dimensions);
        }

        /// <summary>
        /// Cyclically shifts (permutes) a hypervector.
        /// Displacement is used to represent sequences, order, or structural positions.
        /// </summary>
        /// <param name="vector">The hypervector to permute.</param>
        /// <param name="shifts">The number of bits to shift.</param>
        /// <returns>The permuted hypervector.</returns>
        public ulong[] Permute(ulong[] vector, int shifts)
        {
            var result = new ulong[UlongCount];
            int blockShift = shifts / 64;
            int bitShift = shifts % 64;

            for (int i = 0; i < UlongCount; i++)
            {
                int srcIdx = (i - blockShift) % UlongCount;
                if (srcIdx < 0) srcIdx += UlongCount;
                
                int prevIdx = (srcIdx - 1) % UlongCount;
                if (prevIdx < 0) prevIdx += UlongCount;

                if (bitShift == 0)
                {
                    result[i] = vector[srcIdx];
                }
                else
                {
                    ulong current = vector[srcIdx] << bitShift;
                    ulong carry = vector[prevIdx] >> (64 - bitShift);
                    result[i] = current | carry;
                }
            }
            return result;
        }

        /// <summary>
        /// Encodes a numerical scalar into a hypervector using Thermometer Codes.
        /// This representation preserves absolute magnitude, where close values result in similar vectors.
        /// </summary>
        /// <param name="value">The scalar value to encode.</param>
        /// <param name="min">The minimum expected value in the range.</param>
        /// <param name="max">The maximum expected value in the range.</param>
        /// <returns>A hypervector representing the scalar value.</returns>
        public ulong[] EncodeScalar(double value, double min, double max)
        {
            double percentage = Math.Max(0.0, Math.Min(1.0, (value - min) / (max - min)));
            var vecZero = GetTokenVector("_SCALAR_MIN_SYS_");
            var vecMax = GetTokenVector("_SCALAR_MAX_SYS_");
            
            ulong[] result = new ulong[UlongCount];
            for (int i = 0; i < UlongCount; i++)
            {
                ulong blockZero = vecZero[i];
                ulong blockMax = vecMax[i];
                ulong finalBlock = 0;

                for (int bit=0; bit<64; bit++)
                {
                    int bitIndex = i * 64 + bit;
                    // Deterministic scatter for smooth interpolation
                    double bitThreshold = (BitConverter.ToUInt32(SHA256.HashData(BitConverter.GetBytes(bitIndex)), 0) % 100000) / 100000.0;
                    
                    ulong bitMask = 1UL << bit;
                    if (percentage > bitThreshold) finalBlock |= (blockMax & bitMask);
                    else finalBlock |= (blockZero & bitMask);
                }
                result[i] = finalBlock;
            }
            return result;
        }

        /// <summary>
        /// Converts the ulong array hypervector into a raw byte array.
        /// Useful for SQL VARBINARY storage.
        /// </summary>
        /// <param name="vector">The hypervector to convert.</param>
        /// <returns>A 1024-byte array (8,192 bits).</returns>
        public byte[] ToByteArray(ulong[] vector)
        {
            var bytes = new byte[Dimensions / 8];
            Buffer.BlockCopy(vector, 0, bytes, 0, bytes.Length);
            return bytes;
        }
        
        /// <summary>
        /// Loads a hypervector from a raw byte array.
        /// </summary>
        /// <param name="bytes">The byte array (must be 1024 bytes).</param>
        /// <returns>The restored hypervector.</returns>
        public ulong[] FromByteArray(byte[] bytes)
        {
            var vector = new ulong[UlongCount];
            Buffer.BlockCopy(bytes, 0, vector, 0, bytes.Length);
            return vector;
        }
    }
}
