using System;
using System.Collections.Generic;
using System.Linq;

namespace OneBack.Core
{
    /// <summary>A fully planned block of trials plus the card stream that produced it.</summary>
    public sealed class TrialSchedule
    {
        public IReadOnlyList<int> Stream { get; }
        public IReadOnlyList<TrialPlan> Trials { get; }
        public int Seed { get; }
        public int NBack { get; }

        public TrialSchedule(IReadOnlyList<int> stream, IReadOnlyList<TrialPlan> trials,
                             int seed, int nBack)
        {
            Stream = stream;
            Trials = trials;
            Seed = seed;
            NBack = nBack;
        }
    }

    /// <summary>
    /// Builds the card stream and target schedule up front, before the first card is shown.
    /// Generating ahead of time is what makes the target count guaranteed rather than
    /// probabilistic, and what makes a session reproducible from its logged seed.
    /// See spec sections 4, 6.2 and 6.3.
    /// </summary>
    public static class SequenceGenerator
    {
        private const int MaxAttempts = 10000;

        public static TrialSchedule Generate(TierConfig cfg, int seed, bool practice)
        {
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));

            int trials = practice ? cfg.PracticeTrials : cfg.ScoredTrials;
            int targets = practice ? cfg.PracticeTargetCount : cfg.TargetCount;
            int lures = practice ? 0 : cfg.LureCount;
            int n = cfg.NBack;

            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                // Derive a distinct RNG per attempt so a rejected layout is never retried.
                var rng = new DeterministicRandom(unchecked(seed * (int)0x9E3779B1 + attempt * (int)0x85EBCA77));

                bool[] isTarget = BuildTargetSchedule(rng, trials, targets, cfg.MaxTargetGap);
                if (isTarget == null) continue;

                bool[] isLure = BuildLureSchedule(rng, trials, lures, isTarget);
                if (isLure == null) continue;

                int[] stream = BuildStream(rng, cfg, trials, n, isTarget, isLure);
                if (stream == null) continue;

                var plans = new List<TrialPlan>(trials);
                for (int t = 0; t < trials; t++)
                {
                    plans.Add(new TrialPlan(
                        sequenceNo: t + 1,
                        isPractice: practice,
                        isTarget: isTarget[t],
                        isLure: isLure[t],
                        referenceCardIndex: stream[t],
                        probeCardIndex: stream[n + t]));
                }

                var schedule = new TrialSchedule(stream, plans, seed, n);
                if (Validate(schedule, cfg, practice)) return schedule;
            }

            throw new InvalidOperationException(
                $"Could not build a valid schedule for tier {cfg.Tier} seed {seed} " +
                $"in {MaxAttempts} attempts. Constraints are over-tightened.");
        }

        /// <summary>
        /// Places targets: exactly <paramref name="targets"/>, never adjacent, index 0 never a
        /// target, and no run of non-targets longer than <paramref name="maxGap"/>.
        /// Returns null when this draw does not satisfy the constraints.
        /// </summary>
        private static bool[] BuildTargetSchedule(DeterministicRandom rng, int trials, int targets, int maxGap)
        {
            var slots = new bool[trials];

            // Candidate positions exclude index 0.
            var candidates = Enumerable.Range(1, trials - 1).ToList();
            Shuffle(rng, candidates);

            int placed = 0;
            foreach (var pos in candidates)
            {
                if (placed == targets) break;
                bool leftBusy = pos > 0 && slots[pos - 1];
                bool rightBusy = pos < trials - 1 && slots[pos + 1];
                if (leftBusy || rightBusy) continue;
                slots[pos] = true;
                placed++;
            }

            if (placed != targets) return null;

            int run = 0;
            foreach (var isT in slots)
            {
                run = isT ? 0 : run + 1;
                if (run > maxGap) return null;
            }

            return slots;
        }

        /// <summary>
        /// Places lures among non-target trials. A lure needs its own probe to repeat the
        /// previous stream card, so it must not sit adjacent to a target or to another lure -
        /// otherwise the repeat it needs is already spoken for.
        /// Returns null when placement fails.
        /// </summary>
        private static bool[] BuildLureSchedule(DeterministicRandom rng, int trials, int lures, bool[] isTarget)
        {
            var slots = new bool[trials];
            if (lures == 0) return slots;

            var candidates = new List<int>();
            for (int t = 1; t < trials; t++)
            {
                if (isTarget[t]) continue;
                if (isTarget[t - 1]) continue;                    // previous probe is pinned
                if (t + 1 < trials && isTarget[t + 1]) continue;  // next probe would be pinned to it
                candidates.Add(t);
            }

            Shuffle(rng, candidates);

            int placed = 0;
            foreach (var pos in candidates)
            {
                if (placed == lures) break;
                if ((pos > 0 && slots[pos - 1]) || (pos < trials - 1 && slots[pos + 1])) continue;
                slots[pos] = true;
                placed++;
            }

            return placed == lures ? slots : null;
        }

        /// <summary>
        /// Fills the card stream. Length is n + trials: the first n cards prime the
        /// comparison and are never themselves judged.
        /// Returns null when a constraint cannot be met with this draw.
        /// </summary>
        private static int[] BuildStream(DeterministicRandom rng, TierConfig cfg, int trials, int n,
                                         bool[] isTarget, bool[] isLure)
        {
            int deck = cfg.DeckSize;
            var stream = new int[n + trials];

            // Priming cards: distinct from each other so no accidental repeat exists at the start.
            stream[0] = rng.Next(deck);
            for (int i = 1; i < n; i++)
                stream[i] = PickDifferent(rng, deck, stream[i - 1]);

            for (int t = 0; t < trials; t++)
            {
                int i = n + t;
                int reference = stream[t];
                int previous = stream[i - 1];

                if (isTarget[t])
                {
                    stream[i] = reference;
                }
                else if (isLure[t])
                {
                    // Lure repeats the previous stream card but must not equal the reference.
                    if (previous == reference) return null;
                    stream[i] = previous;
                }
                else
                {
                    // Plain non-target: differ from the reference, and never repeat the
                    // previous card - that would be an unscheduled lure.
                    int pick = PickExcluding(rng, deck, reference, previous);
                    if (pick < 0) return null;
                    stream[i] = pick;
                }
            }

            return stream;
        }

        private static int PickDifferent(DeterministicRandom rng, int deck, int exclude)
        {
            int pick = rng.Next(deck - 1);
            return pick >= exclude ? pick + 1 : pick;
        }

        /// <summary>Picks a card that is neither of the two excluded values. -1 if impossible.</summary>
        private static int PickExcluding(DeterministicRandom rng, int deck, int excludeA, int excludeB)
        {
            var allowed = new List<int>(deck);
            for (int c = 0; c < deck; c++)
                if (c != excludeA && c != excludeB) allowed.Add(c);

            if (allowed.Count == 0) return -1;
            return allowed[rng.Next(allowed.Count)];
        }

        private static void Shuffle<T>(DeterministicRandom rng, IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        /// <summary>
        /// Final gate. Every constraint from spec 6.2 and 6.3 is re-checked here against the
        /// finished schedule, so a bug in placement cannot leak into a session. Expected counts
        /// are re-derived from <paramref name="cfg"/> and <paramref name="practice"/> rather than
        /// trusted from the caller - this gate must validate against the spec, not agree with
        /// whatever ternary produced the schedule.
        /// </summary>
        private static bool Validate(TrialSchedule s, TierConfig cfg, bool practice)
        {
            int trials = practice ? cfg.PracticeTrials : cfg.ScoredTrials;
            int expectedTargets = practice ? cfg.PracticeTargetCount : cfg.TargetCount;
            int expectedLures = practice ? 0 : cfg.LureCount;
            int n = cfg.NBack;

            if (s.NBack != n) return false;
            if (s.Stream.Count != n + trials) return false;

            var t = s.Trials;
            if (t.Count != trials) return false;
            if (t.Count(x => x.IsTarget) != expectedTargets) return false;
            if (t.Count(x => x.IsLure) != expectedLures) return false;
            if (t[0].IsTarget) return false;

            for (int i = 1; i < t.Count; i++)
                if (t[i].IsTarget && t[i - 1].IsTarget) return false;

            int run = 0;
            foreach (var trial in t)
            {
                run = trial.IsTarget ? 0 : run + 1;
                if (run > cfg.MaxTargetGap) return false;
            }

            // Priming cards must be pairwise distinct so no accidental repeat exists before the
            // scored stream even starts. Only meaningful for n >= 2 (tier 3).
            for (int i = 1; i < n; i++)
                if (s.Stream[i] == s.Stream[i - 1]) return false;

            for (int i = 0; i < t.Count; i++)
            {
                if (t[i].IsPractice != practice) return false;
                if (t[i].SequenceNo != i + 1) return false;

                // Plan <-> stream correspondence, checked directly against the stream rather
                // than trusting the TrialPlan fields the schedule was built from.
                if (t[i].ReferenceCardIndex != s.Stream[i]) return false;
                if (t[i].ProbeCardIndex != s.Stream[n + i]) return false;

                if ((t[i].ProbeCardIndex == t[i].ReferenceCardIndex) != t[i].IsTarget) return false;

                int streamIndex = n + i;
                bool repeatsPrevious = s.Stream[streamIndex] == s.Stream[streamIndex - 1];
                bool shouldBeLure = repeatsPrevious && !t[i].IsTarget;
                if (shouldBeLure != t[i].IsLure) return false;
            }

            foreach (var card in s.Stream)
                if (card < 0 || card >= cfg.DeckSize) return false;

            return true;
        }
    }
}
