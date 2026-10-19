using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>
    /// The host's "largeText" accessibility setting: scales every label up by a fixed factor, and back.
    /// Original sizes are remembered per label, so applying it twice (or turning it off) never compounds.
    /// Runtime-only - the host re-sends its settings on every load, so nothing is persisted here.
    /// </summary>
    public static class TextScaler
    {
        public const float LargeFactor = 1.2f;

        private static readonly Dictionary<TMP_Text, float> Originals = new Dictionary<TMP_Text, float>();

        public static void Apply(bool large)
        {
            float factor = large ? LargeFactor : 1f;

            foreach (var text in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!Originals.TryGetValue(text, out float original))
                {
                    original = text.fontSize;
                    Originals[text] = original;
                }

                text.fontSize = original * factor;
            }
        }
    }
}
