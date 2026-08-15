namespace OneBack.Core
{
    /// <summary>
    /// Tracks consecutive correct answers. See spec section 7.1.
    ///
    /// This feeds the patient-facing game score only. Combo never touches the clinical
    /// score - two patients with the same accuracy must receive the same clinical number
    /// regardless of how their correct answers happened to be ordered.
    /// </summary>
    public sealed class ComboTracker
    {
        /// <summary>Consecutive correct answers required before the multiplier applies.</summary>
        public const int ComboThreshold = 5;

        public const double ComboMultiplier = 1.5;

        public int CurrentStreak { get; private set; }
        public int BestStreak { get; private set; }

        public void RegisterCorrect()
        {
            CurrentStreak++;
            if (CurrentStreak > BestStreak) BestStreak = CurrentStreak;
        }

        public void RegisterIncorrect()
        {
            CurrentStreak = 0;
        }

        public bool IsComboActive => CurrentStreak >= ComboThreshold;

        public double Multiplier => IsComboActive ? ComboMultiplier : 1.0;
    }
}
