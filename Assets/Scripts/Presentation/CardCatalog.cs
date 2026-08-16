using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>
    /// Loads the deck from Resources and exposes it by index.
    ///
    /// Names are read from the files rather than hardcoded. The original prompt doc shipped a
    /// hardcoded list of 21 names that disagreed with the actual 22 files in several places -
    /// see spec section 10. Reading the folder makes that class of bug impossible.
    /// </summary>
    public sealed class CardCatalog : MonoBehaviour
    {
        /// <summary>Major arcana. A different count means the assets are wrong.</summary>
        public const int ExpectedDeckSize = 22;

        private const string CardsPath = "Cards";
        private const string CardBackPath = "UI/card_back";

        private Sprite[] _cards;
        private Sprite _cardBack;

        public int Count => _cards?.Length ?? 0;
        public Sprite CardBack => _cardBack;

        private void Awake() => LoadNow();

        /// <summary>
        /// Loads the deck. Called from Awake, and directly by tests.
        ///
        /// Note the caching contract: Resources.LoadAll never returns null, so after the first
        /// call _cards is always non-null - possibly an EMPTY array if the Resources folder is
        /// missing from the build. That failure is deliberately sticky rather than retried:
        /// a retry cannot succeed (the assets are absent from the player data) and re-running
        /// the load mid-session would let the deck size change under a running trial. The loud
        /// failure is TryValidate's job at boot - see spec section 9.3.
        /// </summary>
        public void LoadNow()
        {
            if (_cards != null) return;

            var loaded = Resources.LoadAll<Sprite>(CardsPath);

            // Order by the numeric prefix in the filename ("10. Wheel of Fortune" -> 10).
            // Alphabetical ordering would put "10." before "2.", silently scrambling the deck.
            _cards = loaded
                .OrderBy(SortKey)
                .ToArray();

            _cardBack = Resources.Load<Sprite>(CardBackPath);
        }

        /// <summary>
        /// Test seam. Replaces the deck with the supplied sprites, bypassing Resources entirely.
        ///
        /// This exists so the boot gate's FAILURE branches (wrong count, null entry, unparseable
        /// name, duplicate number, gapped numbering, missing card back) can be exercised without
        /// shipping broken assets in the repo. Every one of those branches guards a wrong card
        /// identity reaching telemetry, and a guard that has never been seen to fire is not known
        /// to guard anything - see spec section 9.3.
        ///
        /// Deliberately internal, not public: it is exposed to OneBack.Runtime.Tests via
        /// InternalsVisibleTo and must never become part of the game-facing API, because it would
        /// let production code install a deck that never went through Resources.
        /// </summary>
        internal void LoadFrom(Sprite[] cards, Sprite cardBack)
        {
            _cards = cards;
            _cardBack = cardBack;
        }

        private static int SortKey(Sprite sprite)
        {
            var name = sprite.name;
            int dot = name.IndexOf('.');
            if (dot > 0 &&
                int.TryParse(name.Substring(0, dot), NumberStyles.Integer,
                             CultureInfo.InvariantCulture, out var n))
            {
                return n;
            }
            return int.MaxValue;   // unparseable names sort last and fail validation
        }

        public Sprite GetCard(int index)
        {
            if (_cards == null) LoadNow();
            if (index < 0 || index >= _cards.Length)
                throw new ArgumentOutOfRangeException(
                    nameof(index), index, $"deck holds {_cards.Length} cards");

            return _cards[index];
        }

        public string GetName(int index) => GetCard(index).name;

        /// <summary>
        /// Boot-time gate. Fails with the offending names listed rather than letting a
        /// missing sprite surface mid-session, where it would corrupt a trial.
        /// See spec section 9.3.
        /// </summary>
        public bool TryValidate(out string error)
        {
            if (_cards == null) LoadNow();

            var problems = new List<string>();

            if (_cards.Length != ExpectedDeckSize)
                problems.Add($"expected {ExpectedDeckSize} cards in Resources/{CardsPath}, found {_cards.Length}");

            if (_cardBack == null)
                problems.Add($"card back missing at Resources/{CardBackPath}");

            for (int i = 0; i < _cards.Length; i++)
            {
                if (_cards[i] == null) { problems.Add($"null sprite at index {i}"); continue; }
                if (SortKey(_cards[i]) == int.MaxValue)
                    problems.Add($"'{_cards[i].name}' has no numeric prefix and cannot be ordered");
            }

            var duplicates = _cards
                .Where(c => c != null)
                .GroupBy(SortKey)
                .Where(g => g.Count() > 1)
                .Select(g => string.Join(", ", g.Select(c => c.name)));

            problems.AddRange(duplicates.Select(d => $"duplicate card number: {d}"));

            // The checks above still pass for a deck whose numbers have a GAP - {0..20, 22} has
            // 22 entries, every prefix parses, and no two prefixes collide, yet GetName(21) then
            // returns "22. ..." and every telemetry row downstream carries a card identity that
            // is off by one. Index and card number must agree, so assert it directly. Only run
            // this once the cheaper checks are clean, otherwise a single duplicate would spray a
            // misalignment message for every card after it.
            if (problems.Count == 0)
            {
                for (int i = 0; i < _cards.Length; i++)
                {
                    int number = SortKey(_cards[i]);
                    if (number != i)
                        problems.Add(
                            $"'{_cards[i].name}' sorts to index {i}; card numbers must run " +
                            $"0-{_cards.Length - 1} with no gaps");
                }
            }

            error = problems.Count == 0 ? null : string.Join("; ", problems);
            return problems.Count == 0;
        }
    }
}
