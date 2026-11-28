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
    /// Binary Spatter Code engine operating on 8,192-bit (1,024-byte) hypervectors.
    /// </summary>
    public class BinaryHdcEngine
    {
        /// <summary>Hypervector width in bits (8,192).</summary>
        public const int Dimensions = 8192;

        /// <summary>Number of 64-bit blocks per hypervector (128).</summary>
        public const int UlongCount = Dimensions / 64;

        private readonly TokenNormalizer _normalizer;
        private readonly ConcurrentDictionary<string, ulong[]> _vocab = new();
        private readonly ConcurrentDictionary<string, ulong[]> _cache = new();
        private readonly ulong[] _tieBreaker;

        /// <summary>Weight applied to the character n-gram signal during hybrid bundling.</summary>
        public int NgramWeight { get; set; } = 1;

        /// <summary>Weight applied to the BPE subword signal during hybrid bundling.</summary>
        public int SubwordWeight { get; set; } = 1;

        /// <summary>True when Tiktoken is configured; otherwise encoding uses character n-grams only.</summary>
        public bool HybridEnabled => _normalizer.HasTiktoken;

        /// <summary>Creates an engine instance with optional hybrid signal weights (non-positive values default to 1).</summary>
        public BinaryHdcEngine(TokenNormalizer normalizer, int ngramWeight = 1, int subwordWeight = 1)
        {
            _normalizer = normalizer;
            NgramWeight = ngramWeight > 0 ? ngramWeight : 1;
            SubwordWeight = subwordWeight > 0 ? subwordWeight : 1;
            _tieBreaker = GetTokenVector("_HDC_TIE_BREAKER_SYS_");
        }

        /// <summary>Derives and caches a deterministic 8,192-bit base vector from the token's SHA-256 hash.</summary>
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
        /// Encodes text into a cached 8,192-bit hypervector.
        /// Pools character n-gram vectors and BPE subword vectors into a single weighted bundle when Tiktoken is configured, or falls back to n-grams alone.
        /// </summary>
        public ulong[] EncodeText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new ulong[UlongCount];

            return _cache.GetOrAdd(text, t =>
            {
                var ngrams = _normalizer.GetNGrams(t);
                if (!HybridEnabled)
                {
                    return ngrams.Count > 0
                        ? Bundle(ngrams.Select(GetTokenVector).ToList())
                        : new ulong[UlongCount];
                }

                var subwords = _normalizer.GetSubwordTokens(t);
                var pooledVectors = new List<ulong[]>(ngrams.Count + subwords.Count);
                var pooledWeights = new List<int>(ngrams.Count + subwords.Count);

                foreach (var ng in ngrams)
                {
                    pooledVectors.Add(GetTokenVector(ng));
                    pooledWeights.Add(NgramWeight);
                }

                foreach (var sw in subwords)
                {
                    pooledVectors.Add(GetTokenVector(sw));
                    pooledWeights.Add(SubwordWeight);
                }

                return pooledVectors.Count > 0
                    ? Bundle(pooledVectors, pooledWeights)
                    : new ulong[UlongCount];
            });
        }

        /// <summary>Combines vectors via bitwise majority rule, optionally weighted, using a deterministic tie-breaker for even splits.</summary>
        public ulong[] Bundle(IReadOnlyList<ulong[]> vectors, IReadOnlyList<int>? weights = null)
        {
            if (vectors == null || vectors.Count == 0) return new ulong[UlongCount];
            if (vectors.Count == 1)
            {
                var copy = new ulong[UlongCount];
                Array.Copy(vectors[0], copy, UlongCount);
                return copy;
            }

            var result = new ulong[UlongCount];
            int totalWeight = weights?.Sum() ?? vectors.Count;
            if (totalWeight <= 0) return result;

            for (int block = 0; block < UlongCount; block++)
            {
                ulong blockResult = 0;
                ulong tieBlock = _tieBreaker[block];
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

                    int doubleSum = sum * 2;
                    if (doubleSum > totalWeight)
                    {
                        blockResult |= mask;
                    }
                    else if (doubleSum == totalWeight && (tieBlock & mask) != 0)
                    {
                        blockResult |= mask;
                    }
                }
                result[block] = blockResult;
            }
            return result;
        }

        /// <summary>XOR-binds two vectors to associate a key with a value; the result is orthogonal to both inputs.</summary>
        public ulong[] Bind(ulong[] a, ulong[] b)
        {
            var result = new ulong[UlongCount];
            for (int i = 0; i < UlongCount; i++) result[i] = a[i] ^ b[i];
            return result;
        }
        
        /// <summary>Extracts a bound value vector; in Binary Spatter Codes, XOR unbinding is self-inverse.</summary>
        public ulong[] Unbind(ulong[] bound, ulong[] key) => Bind(bound, key);

        /// <summary>Returns normalized Hamming similarity in [0.0, 1.0], where 1.0 is identical and ~0.5 is orthogonal.</summary>
        public double Similarity(ulong[] a, ulong[] b)
        {
            int distance = 0;
            for (int i = 0; i < UlongCount; i++)
            {
                distance += BitOperations.PopCount(a[i] ^ b[i]);
            }
            return 1.0 - ((double)distance / Dimensions);
        }

        /// <summary>Cyclically shifts bits across the 8,192-bit vector to encode sequence position.</summary>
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

        /// <summary>Encodes a scalar value using thermometer coding clamped to [min, max] so nearby values share bits.</summary>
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

        /// <summary>Serializes an 8,192-bit vector to a 1,024-byte array for SQL VARBINARY storage.</summary>
        public byte[] ToByteArray(ulong[] vector)
        {
            var bytes = new byte[Dimensions / 8];
            Buffer.BlockCopy(vector, 0, bytes, 0, bytes.Length);
            return bytes;
        }
        
        /// <summary>Restores an 8,192-bit vector from a 1,024-byte array.</summary>
        public ulong[] FromByteArray(byte[] bytes)
        {
            var vector = new ulong[UlongCount];
            Buffer.BlockCopy(bytes, 0, vector, 0, bytes.Length);
            return vector;
        }
    }
}
