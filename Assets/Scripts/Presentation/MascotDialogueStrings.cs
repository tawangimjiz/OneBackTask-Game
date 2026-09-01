namespace OneBack.Presentation
{
    /// <summary>
    /// English-draft dialogue lines for the guided-tutorial mascot. Deliberately separate from
    /// Strings.cs: this copy is not yet localized, so it is not subject to StringsTests'
    /// Thai-glyph/UTF-8/line-width assertions, which test Strings.cs specifically.
    /// </summary>
    public static class MascotDialogueStrings
    {
        public const string Speaker = "Dobby";

        // Guided Tutorial (T-01..T-09)
        public static DialogueLine TutorialGreeting =>
            new DialogueLine(Speaker, "Greeting_cat", "Hiya! I'm Dobby.");

        public static DialogueLine TutorialSelfIntro =>
            new DialogueLine(Speaker, "Talk1_cat",
                "I'm a cat master, who will teach\nyou to play the one-back task game.");

        public static DialogueLine TutorialLeadIn =>
            new DialogueLine(Speaker, "Talk2_cat", "Let's learn with one real example first.");

        public static DialogueLine TutorialFirstCard =>
            new DialogueLine(Speaker, "Spell_cat",
                "Careful — the first card flips face\ndown before I ask. Answer from memory.");

        public static DialogueLine TutorialGap =>
            new DialogueLine(Speaker, "Ball_cat", "...and away it goes.");

        public static DialogueLine TutorialSecondCard =>
            new DialogueLine(Speaker, "Spell_cat",
                "The second card is coming.\nYou need to realize: is it the same?");

        public static DialogueLine TutorialQuestion =>
            new DialogueLine(Speaker, "Question_cat",
                "Tap Yes (ใช่) if they matched, No\n(ไม่ใช่) if not. Nothing's scored yet.");

        public static DialogueLine TutorialCorrect =>
            new DialogueLine(Speaker, "Happy_cat", "That's it — you've got it!");

        public static DialogueLine TutorialWrong =>
            new DialogueLine(Speaker, "Sad_cat",
                "Not quite — let's try that again\nwith a fresh pair.");

        public static DialogueLine TutorialReady =>
            new DialogueLine(Speaker, "Ball_cat", "Ready? Four cards — let's go!");

        // Real practice trials (Q{n}-A..D)
        public static DialogueLine PracticeReference =>
            new DialogueLine(Speaker, "Talk1_cat", "Card 1 — take a good look.");

        public static DialogueLine PracticeBlank =>
            new DialogueLine(Speaker, "Talk2_cat", "...and away it goes.");

        public static DialogueLine PracticeProbe =>
            new DialogueLine(Speaker, "Talk1_cat",
                "Here's the next card.\nCompare it to the one you just saw.");

        public static DialogueLine PracticePrompt =>
            new DialogueLine(Speaker, "Question_cat",
                "Same as before? Yes or No —\nyou've got ten seconds.");

        // Feedback Bank
        public static DialogueLine FeedbackHit =>
            new DialogueLine(Speaker, "Happy_cat", "That's it — well spotted!");

        public static DialogueLine FeedbackMiss =>
            new DialogueLine(Speaker, "Sad_cat",
                "Not quite that time.\nNo worries — look closer next round.");

        public static DialogueLine FeedbackSlow =>
            new DialogueLine(Speaker, "Talk2_cat",
                "Time ran out on that one!\nTry to answer a little quicker.");

        public static DialogueLine FeedbackFast =>
            new DialogueLine(Speaker, "Talk1_cat",
                "Whoa, speedy paws!\nTake a breath and really look first.");

        public static DialogueLine FeedbackSkip =>
            new DialogueLine(Speaker, "Ball_cat",
                "That one got interrupted —\nit doesn't count. Let's move on.");

        // Closing (C-01..C-04)
        public static DialogueLine ClosingPraise =>
            new DialogueLine(Speaker, "Happy_cat", "Nice work — practice done!");

        public static DialogueLine ClosingEncouragement =>
            new DialogueLine(Speaker, "Talk1_cat", "You've got the hang of it now.");

        public static DialogueLine ClosingWhatsNext =>
            new DialogueLine(Speaker, "Talk2_cat",
                "Next up: twenty real cards —\nand this time, your score counts.");

        public static DialogueLine ClosingReady =>
            new DialogueLine(Speaker, "Question_cat", "Ready?");
    }
}
