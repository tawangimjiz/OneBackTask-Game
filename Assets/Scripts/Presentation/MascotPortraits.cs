using System;
using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>Sprite lookup for the tutorial mascot's portrait poses, assigned in the Inspector.</summary>
    [CreateAssetMenu(menuName = "OneBack/Mascot Portraits", fileName = "MascotPortraits")]
    public sealed class MascotPortraits : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string Key;
            public Sprite Sprite;
        }

        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

        public Sprite Get(string key)
        {
            foreach (var entry in _entries)
                if (entry.Key == key) return entry.Sprite;

            throw new ArgumentOutOfRangeException(nameof(key), key,
                "No portrait registered for this key.");
        }

        internal void SetEntriesForTests(Entry[] entries) => _entries = entries;
    }
}
