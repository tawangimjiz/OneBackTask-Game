using System;
using System.Collections.Generic;
using System.Text;

namespace OneBack.Core
{
    /// <summary>
    /// Parses a browser query string into key/value pairs.
    ///
    /// Hand-rolled because System.Web is unavailable and UnityWebRequest.UnEscapeURL would
    /// pull UnityEngine into Core, breaking the noEngineReferences constraint that makes
    /// this assembly unit-testable.
    ///
    /// Malformed fragments are skipped rather than throwing - a mangled URL must never stop
    /// a patient from reaching the game.
    /// </summary>
    public static class QueryStringParser
    {
        public static IReadOnlyDictionary<string, string> Parse(string query)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(query)) return result;

            if (query[0] == '?') query = query.Substring(1);
            if (query.Length == 0) return result;

            foreach (var pair in query.Split('&'))
            {
                if (pair.Length == 0) continue;

                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;   // no key, or no '=' at all

                string key = Decode(pair.Substring(0, eq));
                string value = Decode(pair.Substring(eq + 1));

                if (key.Length == 0) continue;
                result[key] = value;
            }

            return result;
        }

        /// <summary>Returns the value, or null when absent or blank.</summary>
        public static string GetOrNull(IReadOnlyDictionary<string, string> query, string key)
        {
            if (query == null || key == null) return null;
            if (!query.TryGetValue(key, out var value)) return null;
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        /// <summary>
        /// Percent-decodes a fragment.
        ///
        /// Decoding happens at the BYTE level and the whole byte run is converted to text
        /// exactly once, at the end. Percent-encoded UTF-8 is multi-byte: widening each
        /// decoded byte into its own char turns a Thai name like สมชาย
        /// (%E0%B8%AA%E0%B8%A1%E0%B8%8A%E0%B8%B2%E0%B8%A2) into 15 mojibake characters, and
        /// a corrupted patient identifier reaching the record silently is the worst outcome
        /// this codebase has.
        ///
        /// Malformed input is still never fatal: an unfinished or non-hex escape is emitted
        /// literally, and undecodable byte runs become U+FFFD rather than an exception.
        /// A mangled URL must never stop a patient from reaching the game.
        /// </summary>
        private static string Decode(string s)
        {
            var bytes = new List<byte>(s.Length);

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];

                if (c == '+')
                {
                    bytes.Add((byte)' ');
                }
                else if (c == '%' && i + 2 < s.Length &&
                         TryHex(s[i + 1], out int hi) && TryHex(s[i + 2], out int lo))
                {
                    bytes.Add((byte)((hi << 4) | lo));
                    i += 2;
                }
                else if (c <= 0x7F)
                {
                    bytes.Add((byte)c);
                }
                else
                {
                    // Unencoded non-ASCII can legally reach us from a pasted or
                    // browser-normalised URL. Encode it properly instead of casting it to a
                    // byte, which would truncate it silently. Surrogate pairs are kept whole.
                    int run = char.IsHighSurrogate(c) && i + 1 < s.Length &&
                              char.IsLowSurrogate(s[i + 1]) ? 2 : 1;
                    bytes.AddRange(Encoding.UTF8.GetBytes(s.Substring(i, run)));
                    i += run - 1;
                }
            }

            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        private static bool TryHex(char c, out int value)
        {
            if (c >= '0' && c <= '9') { value = c - '0'; return true; }
            if (c >= 'a' && c <= 'f') { value = c - 'a' + 10; return true; }
            if (c >= 'A' && c <= 'F') { value = c - 'A' + 10; return true; }
            value = 0;
            return false;
        }
    }
}
