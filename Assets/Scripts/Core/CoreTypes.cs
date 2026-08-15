namespace OneBack.Core
{
    /// <summary>How a trial puts its cards on screen. See spec section 2.</summary>
    public enum PresentationMode
    {
        /// <summary>Show only the probe. The reference must be recalled. Tiers 2 and 3.</summary>
        SingleCard,

        /// <summary>Re-show the reference, then a blank, then the probe. Tier 1.</summary>
        ReshowReference
    }

    /// <summary>What the patient tapped, or that they did not tap.</summary>
    public enum Answer
    {
        Yes,
        No,
        None
    }

    /// <summary>
    /// The bucket a trial lands in. See spec section 6.6.
    /// Anticipation and Invalidated are overrides: they replace the
    /// signal-detection bucket entirely and remove the trial from the valid pool.
    /// </summary>
    public enum TrialOutcome
    {
        Hit,
        Miss,
        FalseAlarm,
        CorrectRejection,
        Omission,
        Anticipation,
        Invalidated
    }

    /// <summary>One planned trial. Produced by SequenceGenerator before any card is shown.</summary>
    public sealed class TrialPlan
    {
        /// <summary>1-based position within its own block (practice or scored).</summary>
        public int SequenceNo { get; }

        public bool IsPractice { get; }

        /// <summary>True when probe and reference are the same card.</summary>
        public bool IsTarget { get; }

        /// <summary>
        /// Tier 3 only: probe repeats the immediately preceding stream card but is NOT the
        /// n-back reference. Correct answer is No. Telemetry only — never shown to the patient.
        /// </summary>
        public bool IsLure { get; }

        /// <summary>The card at stream[i-n]. Displayed only in ReshowReference mode.</summary>
        public int ReferenceCardIndex { get; }

        /// <summary>The card at stream[i]. Always displayed.</summary>
        public int ProbeCardIndex { get; }

        public TrialPlan(int sequenceNo, bool isPractice, bool isTarget, bool isLure,
                         int referenceCardIndex, int probeCardIndex)
        {
            SequenceNo = sequenceNo;
            IsPractice = isPractice;
            IsTarget = isTarget;
            IsLure = isLure;
            ReferenceCardIndex = referenceCardIndex;
            ProbeCardIndex = probeCardIndex;
        }

        /// <summary>The answer that would be correct for this trial.</summary>
        public Answer CorrectAnswer => IsTarget ? Answer.Yes : Answer.No;
    }
}
