using System;

namespace OneBack.Core
{
    /// <summary>
    /// Per-tier constants. Tiers 1-3 (Easy/Medium/Hard) are n=1 ReshowReference trials that
    /// differ only in exposure/timing. Tiers 4-5 are the legacy SingleCard configs — see spec section 2.
    /// </summary>
    public sealed class TierConfig
    {
        public int Tier { get; private set; }
        public int NBack { get; private set; }
        public PresentationMode Presentation { get; private set; }
        public int LureCount { get; private set; }

        /// <summary>Milliseconds the reference card is shown. Zero in SingleCard mode.</summary>
        public int ReferenceMs { get; private set; }

        /// <summary>Milliseconds of card-back between reference and probe. Zero in SingleCard mode.</summary>
        public int BlankMs { get; private set; }

        // Shared across every tier.
        public int ScoredTrials => 20;
        public int TargetCount => 6;
        public int PracticeTrials => 4;

        /// <summary>
        /// Resolves the spec's "1-2 targets" range to 2. Practice is unscored, so the
        /// higher rate teaches the YES response without biasing the scored block's data.
        /// With 4 trials, no adjacent targets and trial 0 never a target, {1,3} is the
        /// only valid arrangement — practice target positions are deterministic.
        /// </summary>
        public int PracticeTargetCount => 2;

        /// <summary>Longest permitted run of consecutive non-targets.</summary>
        public int MaxTargetGap => 5;

        public int ProbeMs { get; private set; }
        public int ResponseTimeoutMs { get; private set; }
        public int FeedbackMs { get; private set; }
        public int InterTrialMs { get; private set; }

        /// <summary>Below this reaction time the response is a guess, not a decision.</summary>
        public int AnticipationMs => 150;

        /// <summary>At or below this reaction time a correct answer earns the speed bonus.</summary>
        public int FastAnswerMs => 1000;

        /// <summary>Major arcana: 22 cards, indices 0-21.</summary>
        public int DeckSize => 22;

        public int NonTargetCount => ScoredTrials - TargetCount;

        /// <summary>
        /// Legacy tier id 4, named "2-back task"; kept for future use, not on the Home menu.
        /// NOTE naming mismatch: this tier is actually n=1 (SingleCard). The name is a label only.
        /// </summary>
        public const int TwoBackTaskTier = 4;

        /// <summary>
        /// Legacy tier id 5, named "3-back task"; kept for future use, not on the Home menu.
        /// NOTE naming mismatch: this tier is actually n=2 with 2 lures. The name is a label only.
        /// </summary>
        public const int ThreeBackTaskTier = 5;

        private TierConfig() { }

        private static TierConfig Reshow(int tier, int exposureMs) => new TierConfig
        {
            Tier = tier,
            NBack = 1,
            Presentation = PresentationMode.ReshowReference,
            LureCount = 0,
            ReferenceMs = exposureMs,
            BlankMs = 2000,
            ProbeMs = exposureMs,
            ResponseTimeoutMs = 5000,
            FeedbackMs = 1200,
            InterTrialMs = 500
        };

        /// <summary>
        /// Returns the config for a tier. Unknown tiers fall back to tier 1 rather than
        /// throwing — a bad URL parameter must not stop a patient from playing.
        /// Callers should record tier_defaulted when the returned Tier differs from the request.
        /// </summary>
        public static TierConfig ForTier(int tier)
        {
            switch (tier)
            {
                case 2:
                    return Reshow(2, 5500);
                case 3:
                    return Reshow(3, 3500);
                case TwoBackTaskTier:
                    return new TierConfig
                    {
                        Tier = 4,
                        NBack = 1,
                        Presentation = PresentationMode.SingleCard,
                        LureCount = 0,
                        ReferenceMs = 0,
                        BlankMs = 0,
                        ProbeMs = 5500,
                        ResponseTimeoutMs = 10000,
                        FeedbackMs = 2000,
                        InterTrialMs = 2000
                    };
                case ThreeBackTaskTier:
                    return new TierConfig
                    {
                        Tier = 5,
                        NBack = 2,
                        Presentation = PresentationMode.SingleCard,
                        LureCount = 2,
                        ReferenceMs = 0,
                        BlankMs = 0,
                        ProbeMs = 5500,
                        ResponseTimeoutMs = 10000,
                        FeedbackMs = 2000,
                        InterTrialMs = 2000
                    };
                default:
                    return Reshow(1, 7500);
            }
        }

        /// <summary>True when the requested tier was not recognised and tier 1 was substituted.</summary>
        public static bool IsKnownTier(int tier) => tier >= 1 && tier <= 5;
    }
}
