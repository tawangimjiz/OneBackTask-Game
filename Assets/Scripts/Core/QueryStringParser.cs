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

        private static string Decode(string s)
        {
            var sb = new StringBuilder(s.Length);

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];

                if (c == '+')
                {
                    sb.Append(' ');
                }
                else if (c == '%' && i + 2 < s.Length &&
                         TryHex(s[i + 1], out int hi) && TryHex(s[i + 2], out int lo))
                {
                    sb.Append((char)((hi << 4) | lo));
                    i += 2;
                }
                else
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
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
