namespace OneBack.Presentation
{
    /// <summary>
    /// Thai dialogue lines for the guided-tutorial mascot. See docs/practice-tutorial-script.md
    /// for the English design draft these were translated from, and spec section 8.7 for the
    /// rest of the patient-facing copy.
    ///
    /// Speaker is transliterated to Thai script ("ดอบบี้") rather than kept as the Latin "Dobby"
    /// the script draft used: every other patient-facing string in this instrument is Thai-only
    /// (see Strings.cs), and this would otherwise be the one piece of Latin script an MCI patient
    /// who cannot read English encounters. This is a translation-time judgment call, not a design
    /// decision handed down by the script draft, and can be reverted.
    ///
    /// NOT YET REVIEWED by a native speaker or the clinical lead - see structure.md open item 2.
    /// Line-width and glyph-coverage against the shipped Sarabun font asset are machine-checked
    /// by MascotDialogueStringsTests (mirroring StringsTests' checks on Strings.cs), but neither
    /// test can judge whether the Thai reads naturally or leaks anything spec 8.5 forbids
    /// (naming the reference card, hinting at the lure schedule) - that needs a human.
    /// </summary>
    public static class MascotDialogueStrings
    {
        public const string Speaker = "ดอบบี้";

        // Guided Tutorial (T-01..T-09)
        public static DialogueLine TutorialGreeting =>
            new DialogueLine(Speaker, "Greeting_cat", "หวัดดี! ฉันชื่อดอบบี้");

        public static DialogueLine TutorialSelfIntro =>
            new DialogueLine(Speaker, "Talk1_cat",
                "ฉันเป็นปรมาจารย์แมว\nจะมาสอนเล่นเกมจับคู่ไพ่ให้นะ");

        // Yes/No, answered through the same real response panel as T-07 (GuidedTutorialRunner.Run):
        // Yes skips the rest of the walkthrough, the 4 Practice trials, and Closing entirely,
        // going straight to the 20 scored trials (SessionController checks
        // GuidedTutorialRunner.SkippedToScored). No falls through to TutorialLeadIn below.
        public static DialogueLine TutorialHavePlayedBefore =>
            new DialogueLine(Speaker, "Question_cat", "เคยเล่นเกมนี้มาก่อนไหม?");

        // Shown only after a "No" answer to TutorialHavePlayedBefore above - this IS that answer's
        // reply ("งั้น..." = "well then...").
        public static DialogueLine TutorialLeadIn =>
            new DialogueLine(Speaker, "Talk2_cat", "งั้นมาลองทำตัวอย่างจริงกันก่อนนะ");

        // "พลิกกลับ" ("turns over"), not "คว่ำ" ("face down"): TextMeshPro's
        // TMP_TextParsingUtilities.IsBaseGlyph() hardcodes which Thai characters count as
        // combining marks for its GPOS mark-stacking logic, and U+0E33 (SARA AM, the ำ in
        // "คว่ำ") is not in that list - it is treated as an ordinary base letter, so a
        // preceding tone mark (the ่ in "คว่ำ") never gets positioned relative to it and
        // renders overlapping. No font-data fix reaches this; it is baked into TMP's own
        // C# source. "พลิกกลับ" carries the same "the card turns over" meaning without
        // that specific character combination.
        public static DialogueLine TutorialFirstCard =>
            new DialogueLine(Speaker, "Spell_cat",
                "ระวังนะ ไพ่ใบแรกจะพลิกกลับ\nก่อนที่ฉันจะถาม ให้ตอบจากความจำ");

        public static DialogueLine TutorialGap =>
            new DialogueLine(Speaker, "Ball_cat", "…และไพ่ก็หายไปแล้ว");

        public static DialogueLine TutorialSecondCard =>
            new DialogueLine(Speaker, "Spell_cat",
                "ไพ่ใบที่สองกำลังจะมา\nลองสังเกตดูว่าเหมือนกันไหม");

        public static DialogueLine TutorialQuestion =>
            new DialogueLine(Speaker, "Question_cat",
                "ถ้าไพ่เหมือนกันให้แตะ ใช่\nถ้าไม่เหมือนแตะ ไม่ใช่ ยังไม่นับคะแนนนะ");

        public static DialogueLine TutorialCorrect =>
            new DialogueLine(Speaker, "Happy_cat", "เก่งมาก เข้าใจแล้วนะ!");

        public static DialogueLine TutorialWrong =>
            new DialogueLine(Speaker, "Sad_cat",
                "ยังไม่ใช่นะ ลองใหม่อีกครั้ง\nด้วยไพ่คู่ใหม่กัน");

        public static DialogueLine TutorialReady =>
            new DialogueLine(Speaker, "Ball_cat", "พร้อมหรือยัง? มีไพ่สี่ใบ ไปกันเลย!");

        // Real practice trials (Q{n}-A..D)
        public static DialogueLine PracticeReference =>
            new DialogueLine(Speaker, "Talk1_cat", "ไพ่ใบที่ 1 ดูให้ดีนะ");

        public static DialogueLine PracticeBlank =>
            new DialogueLine(Speaker, "Talk2_cat", "…และไพ่ก็หายไปแล้ว");

        public static DialogueLine PracticeProbe =>
            new DialogueLine(Speaker, "Talk1_cat",
                "นี่คือไพ่ใบต่อไป\nลองเทียบกับใบที่เพิ่งเห็นดูนะ");

        // No time-limit claim here (unlike the real trial's own PromptText, Strings.Prompt) -
        // practice trials no longer carry a response deadline (TrialRunner.Run's
        // unlimitedResponseTime, passed by SessionController only when practice is true), so a line
        // promising "10 seconds" would now be false during practice.
        public static DialogueLine PracticePrompt =>
            new DialogueLine(Speaker, "Question_cat",
                "เหมือนเดิมไหม? ใช่ หรือ ไม่ใช่\nตอบได้ตามสบายเลยนะ");

        // Feedback Bank
        public static DialogueLine FeedbackHit =>
            new DialogueLine(Speaker, "Happy_cat", "ถูกต้อง สังเกตเก่งมาก!");

        public static DialogueLine FeedbackMiss =>
            new DialogueLine(Speaker, "Sad_cat",
                "ครั้งนี้ยังไม่ถูกนะ\nไม่เป็นไร รอบหน้าลองดูให้ดีขึ้น");

        public static DialogueLine FeedbackSlow =>
            new DialogueLine(Speaker, "Talk2_cat",
                "หมดเวลาไปแล้ว!\nลองตอบให้เร็วขึ้นอีกนิดนะ");

        public static DialogueLine FeedbackFast =>
            new DialogueLine(Speaker, "Talk1_cat",
                "โอ้ ไวจังเลย!\nลองหายใจลึกๆ แล้วดูให้ดีก่อนนะ");

        public static DialogueLine FeedbackSkip =>
            new DialogueLine(Speaker, "Ball_cat",
                "ข้อนี้ถูกขัดจังหวะไป\nไม่นับคะแนน ไปข้อต่อไปกันนะ");

        // Closing (C-01..C-04)
        public static DialogueLine ClosingPraise =>
            new DialogueLine(Speaker, "Happy_cat", "เก่งมาก ฝึกซ้อมเสร็จแล้ว!");

        public static DialogueLine ClosingEncouragement =>
            new DialogueLine(Speaker, "Talk1_cat", "ตอนนี้เข้าใจวิธีเล่นแล้วนะ");

        public static DialogueLine ClosingWhatsNext =>
            new DialogueLine(Speaker, "Talk2_cat",
                "ต่อไปคือไพ่จริงยี่สิบใบ\nครั้งนี้คะแนนของจริงนะ");

        public static DialogueLine ClosingReady =>
            new DialogueLine(Speaker, "Question_cat", "พร้อมหรือยัง?");
    }
}
