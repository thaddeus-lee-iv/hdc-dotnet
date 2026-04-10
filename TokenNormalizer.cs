using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
using Microsoft.ML.Tokenizers;

namespace BinaryHdcService
{
    /// <summary>
    /// Handles text preprocessing, normalization, and n-gram extraction for HDC encoding.
    /// Supports camelCase splitting, synonym expansion, noise reduction, and optional
    /// BPE subword tokenization via Tiktoken (o200k_base).
    /// </summary>
    public class TokenNormalizer
    {
        private readonly int _ngramSize;
        private readonly Dictionary<string, string> _synonyms;
        private readonly HashSet<string> _commonWords;
        private readonly Tokenizer? _tiktoken;

        private static readonly Regex CamelCaseLowerUpper = new Regex(@"([a-z0-9])([A-Z])", RegexOptions.Compiled);
        private static readonly Regex CamelCaseUpperTitle = new Regex(@"([A-Z]+)([A-Z][a-z])", RegexOptions.Compiled);

        /// <summary>
        /// Initializes a new instance of the <see cref="TokenNormalizer"/> class.
        /// </summary>
        /// <param name="ngramSize">The length of n-grams to extract (default is 3).</param>
        /// <param name="synonyms">Optional dictionary of word mappings for semantic expansion.</param>
        /// <param name="commonWords">Optional set of words to ignore during synonym expansion.</param>
        /// <param name="tiktoken">Optional pre-initialized Tiktoken tokenizer for subword encoding.</param>
        public TokenNormalizer(int ngramSize = 3, Dictionary<string, string>? synonyms = null, HashSet<string>? commonWords = null, Tokenizer? tiktoken = null)
        {
            _ngramSize = ngramSize;
            _tiktoken = tiktoken;
            
            _synonyms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (synonyms != null)
            {
                foreach (var kvp in synonyms)
                {
                    _synonyms[kvp.Key] = kvp.Value.ToLowerInvariant();
                }
            }

            _commonWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (commonWords != null)
            {
                foreach (var word in commonWords)
                {
                    _commonWords.Add(word);
                }
            }
        }

        /// <summary>
        /// Splits camelCase and PascalCase strings into space-separated words.
        /// </summary>
        /// <param name="text">The string to split.</param>
        /// <returns>A space-separated string.</returns>
        public string SplitCamelCase(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;
            var s1 = CamelCaseLowerUpper.Replace(text, "$1 $2");
            return CamelCaseUpperTitle.Replace(s1, "$1 $2");
        }

        /// <summary>
        /// Replaces tokens with their defined synonyms.
        /// </summary>
        /// <param name="text">The normalized text.</param>
        /// <returns>Text with synonyms expanded.</returns>
        public string ExpandSynonyms(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || _synonyms.Count == 0) return text;
            
            var tokens = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                var token = tokens[i];
                if (_commonWords.Contains(token)) continue;

                if (_synonyms.TryGetValue(token, out string? replacement))
                {
                    tokens[i] = replacement;
                }
            }
            return string.Join(" ", tokens);
        }

        /// <summary>
        /// Performs the full normalization pipeline: CamelCase splitting, 
        /// synonym expansion, lowercasing, and digit collapse.
        /// </summary>
        /// <param name="text">The input string.</param>
        /// <returns>A clean, normalized string.</returns>
        public string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            
            // 1. Split Camel Case
            var splitText = SplitCamelCase(text);
            
            // 2. Expand synonyms
            var expanded = ExpandSynonyms(splitText);

            // 3. Lowercase & digit normalization
            var normalized = expanded.ToLowerInvariant();
            normalized = Regex.Replace(normalized, @"[0-9]", "0");
            
            return normalized.Trim();
        }

        /// <summary>
        /// Breaks a string into a list of n-grams after normalization.
        /// </summary>
        /// <param name="text">The text to process.</param>
        /// <returns>A list of overlapping character n-grams.</returns>
        public List<string> GetNGrams(string text)
        {
            var normalized = Normalize(text);
            if (string.IsNullOrEmpty(normalized)) return new List<string>();

            if (normalized.Length < _ngramSize) return new List<string> { normalized };

            var ngrams = new List<string>();
            for (int i = 0; i <= normalized.Length - _ngramSize; i++)
            {
                ngrams.Add(normalized.Substring(i, _ngramSize));
            }
            return ngrams;
        }

        /// <summary>
        /// Returns whether the Tiktoken subword tokenizer is available.
        /// </summary>
        public bool HasTiktoken => _tiktoken != null;

        /// <summary>
        /// Tokenizes text into BPE subword strings using the Tiktoken (o200k_base) tokenizer.
        /// Falls back to n-grams if Tiktoken is not configured.
        /// </summary>
        /// <param name="text">The raw text to tokenize.</param>
        /// <returns>A list of subword token strings.</returns>
        public List<string> GetSubwordTokens(string text)
        {
            if (_tiktoken == null || string.IsNullOrWhiteSpace(text))
                return GetNGrams(text);

            var ids = _tiktoken.EncodeToIds(text);
            var tokens = new List<string>(ids.Count);
            foreach (var id in ids)
            {
                // Prefix with _TK_ to keep subword tokens in a separate namespace from n-gram tokens
                tokens.Add($"_TK_{id}");
            }
            return tokens;
        }
    }
}
