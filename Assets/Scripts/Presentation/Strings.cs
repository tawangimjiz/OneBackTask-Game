using OneBack.Core;

namespace OneBack.Presentation
{
    /// <summary>
    /// Every patient-facing string. See spec section 8.7.
    ///
    /// This file must stay UTF-8. A cp1252 save mangles every Thai literal below into text that
    /// is still non-null and still non-empty, so most tests would go on passing while a patient
    /// saw garbage. StringsTests.ThaiLiteralsSurvivedFileEncoding pins the bytes with \uXXXX
    /// escapes for exactly that reason.
    ///
    /// Thai has no inter-word spaces and TextMeshPro ships no Thai word segmentation, so
    /// auto-wrap breaks mid-word. The rule that follows from that is not "multi-line strings
    /// carry a \n" - that is true by definition and guards nothing. It is: NO LINE HERE, between
    /// one \n and the next, may be wider than the label that has to hold it, because a line that
    /// does not fit is a line TMP will wrap mid-word. Roughly 25 em is the budget, measured in
    /// the font's own advances rather than in characters, and enforced by
    /// StringsTests.NoLineIsWiderThanTheLabelThatHasToHoldIt - see spec 8.6.
    ///
    /// NOT YET REVIEWED by a native speaker or the clinical lead. See structure.md open item 2.
    /// </summary>
    public static class Strings
    {
        /// <summary>The comparison question. Wording depends on n.</summary>
        public static string Prompt(int nBack) => nBack >= 2
            ? "ไพ่ใบนี้เหมือนกับไพ่เมื่อสองใบก่อนหรือไม่?"
            : "ไพ่ใบนี้เหมือนกับใบก่อนหน้าหรือไม่?";

        public static string Yes => "ใช่";
        public static string No => "ไม่ใช่";

        public static string Correct => "ถูกต้อง!";
        public static string Wrong => "ไม่ถูกต้อง";
        public static string Timeout => "หมดเวลา";

        /// <summary>
        /// "This item is skipped." The trial was voided, not failed.
        ///
        /// A trial invalidated under spec 9.3 is one the tab lost visibility for - the patient never
        /// saw the card. Telling them "ไม่ถูกต้อง" for it, which is what the default case used to
        /// do, is telling an MCI patient they got something wrong that they were never shown. The
        /// wording is the same sentence PracticeCoaching already used for Invalidated, so there is
        /// one phrase for one concept and one thing for the native-speaker review to read.
        /// </summary>
        public static string Skipped => "ข้อนี้ข้ามไป";

        /// <summary>
        /// "Too fast." For spec 6.6's Anticipation: the answer arrived under 150 ms.
        ///
        /// It is deliberately NOT "ไม่ถูกต้อง". An anticipation is excluded from d-prime whether or
        /// not the answer was right, so "incorrect" is a claim this code cannot make - about half of
        /// them will have been correct. It is also deliberately not neutral-silent: the behaviour to
        /// shape is "look at the card before answering", and that needs some signal. So this
        /// reports what actually happened - the tap was too fast to be a decision - and judges
        /// nothing about the answer.
        /// </summary>
        public static string TooFast => "เร็วเกินไป";

        public static string ScoreLabel => "คะแนน";

        public static string Counter(int current, int total) => $"ข้อ {current} / {total}";

        public static string ReadyTitle => "พร้อมเริ่มหรือยัง?";
        public static string ReadyButton => "เริ่ม";

        public static string PracticeBadge => "แบบฝึกหัด";

        /// <summary>Label for the skip button shown during the Guided Tutorial and Practice.</summary>
        public static string SkipButtonLabel => "ข้าม";

        /// <summary>
        /// The skip-confirmation question, shown in a system modal separate from Dobby's own
        /// dialogue box (SessionController.HandleSkipButtonPress) - not MascotDialogueStrings,
        /// since this is a system confirm, not Dobby speaking.
        /// </summary>
        public static string SkipConfirmQuestion(bool isTutorial) => isTutorial
            ? "ต้องการข้ามบทเรียนแนะนำหรือไม่?"
            : "ต้องการข้ามแบบฝึกหัดหรือไม่?";

        public static string InstructionsTitle => "วิธีเล่น";

        /// <summary>
        /// Persistent header on the Home screen, distinct from InstructionsTitle above - that
        /// phrase is reserved for the "how to play" button itself, so the always-visible header
        /// needs its own words rather than repeating the button's own label for free.
        ///
        /// Deliberately English, unlike every other patient-facing string in this file - the
        /// product/instrument name, given verbatim by the game-design decision that named it.
        /// StringsTests.ThaiLiteralsSurvivedFileEncoding's premise (every literal here is Thai) does
        /// not apply to this one member; its own comment says so.
        /// </summary>
        public static string HomeTitle => "One back task";

        /// <summary>Label for one of the three tier buttons on the Home screen. Unrecognised values
        /// fall back to the Tier 1 label, matching TierConfig.ForTier's own "bad tier never stops
        /// the patient playing" rule (spec 9.3) - though every real call site only ever passes 1,
        /// 2 or 3, the three tier button IDs SessionController wires.</summary>
        public static string TierLabel(int tier)
        {
            switch (tier)
            {
                case 2: return "กลาง";
                case 3: return "ยาก";
                default: return "ง่าย";
            }
        }

        /// <summary>Home screen's theme toggle button - shows the CURRENT theme, tapping switches
        /// to the other one (SessionController.OnThemeTogglePressed).</summary>
        public static string ThemeToggleLabel(bool isLight) => isLight ? "ธีม: สว่าง" : "ธีม: มืด";

        /// <summary>Home screen's sound toggle button - shows whether sound is CURRENTLY on,
        /// tapping switches it (SessionController.OnSoundTogglePressed).</summary>
        public static string SoundToggleLabel(bool enabled) => enabled ? "เสียง: เปิด" : "เสียง: ปิด";

        public static string InstructionsBody(int nBack) => nBack >= 2
            ? "ไพ่จะปรากฏทีละใบ\n" +
              "ให้เปรียบเทียบไพ่ใบที่เห็น\n" +
              "กับไพ่เมื่อสองใบก่อนหน้า\n" +
              "ถ้าเหมือนกันให้กด ใช่\n" +
              "ถ้าไม่เหมือนให้กด ไม่ใช่"
            : "ไพ่จะปรากฏทีละใบ\n" +
              "ให้เปรียบเทียบไพ่ใบที่เห็น\n" +
              "กับไพ่ใบก่อนหน้า\n" +
              "ถ้าเหมือนกันให้กด ใช่\n" +
              "ถ้าไม่เหมือนให้กด ไม่ใช่";

        public static string SummaryTitle => "สรุปผล";

        public static string SummaryCorrect(int correct, int total) =>
            $"ตอบถูก {correct} จาก {total} ข้อ";

        public static string SummaryScore(int points) => $"{ScoreLabel} {points}";

        public static string ErrorMissingPatient =>
            "ไม่พบข้อมูลผู้เข้าร่วม\n" +
            "กรุณาติดต่อเจ้าหน้าที่";

        public static string ErrorAssets =>
            "ไม่สามารถโหลดไพ่ได้\n" +
            "กรุณาติดต่อเจ้าหน้าที่";

        /// <summary>Shown on Home when the web app did not confirm the session in time. Tapping a tier
        /// again retries, so the copy says how.</summary>
        public static string ErrorHostStart =>
            "เชื่อมต่อระบบไม่สำเร็จ\n" +
            "กรุณากดเลือกระดับอีกครั้งเพื่อลองใหม่";

        /// <summary>Appended to the summary when the web app reported the save failed or never confirmed it.</summary>
        public static string SummarySaveFailed =>
            "บันทึกผลไม่สำเร็จ\n" +
            "กรุณาแจ้งเจ้าหน้าที่";

        public static string ExitLabel => "ออก";

        public static string BackToHubLabel => "กลับหน้าหลัก";

        /// <summary>
        /// Short feedback line shown after every trial.
        ///
        /// Only Miss and FalseAlarm reach the "ไม่ถูกต้อง" case, and that is the point. Invalidated
        /// and Anticipation both used to fall through to it: an Invalidated trial is one the patient
        /// never saw (spec 9.3 excludes it for exactly that reason) and an Anticipation is excluded
        /// from d-prime whichever way the answer went (spec 6.6). Calling either of them "incorrect"
        /// tells an MCI patient they failed something they either were not shown or may well have
        /// got right. Any TrialOutcome added later lands in the default case, so check this switch
        /// before assuming the new one belongs there.
        /// </summary>
        public static string FeedbackFor(TrialOutcome outcome)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return Correct;
                case TrialOutcome.Omission:
                    return Timeout;
                case TrialOutcome.Anticipation:
                    return TooFast;
                case TrialOutcome.Invalidated:
                    return Skipped;
                default:
                    return Wrong;
            }
        }

        /// <summary>
        /// Extra coaching shown only during the practice block.
        ///
        /// Must never mention lures, targets, or any structural property of the sequence -
        /// see spec 8.5. Coaching explains the RULE, never the SCHEDULE.
        ///
        /// referenceCardName is deliberately unused for now. It is not dead: Task 15 already
        /// calls this with Catalog.GetName(result.Plan.ReferenceCardIndex), so the parameter is
        /// the agreed shape of the call. Naming the reference card back to a patient mid-practice
        /// is a spec 8.5 decision that needs clinical review before it lands, not a refactor -
        /// StringsTests.PracticeCoachingCopyIsPinnedSoItCannotChangeSilently asserts the returns
        /// do not vary with this argument, so it cannot start being used quietly.
        /// </summary>
        public static string PracticeCoaching(TrialOutcome outcome, string referenceCardName)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return "ถูกต้องแล้ว ทำต่อได้เลย";
                case TrialOutcome.Omission:
                    return "ลองตอบให้ทันเวลานะ";
                case TrialOutcome.Anticipation:
                    return "ค่อยๆ ดูไพ่ก่อนตอบนะ";
                case TrialOutcome.Invalidated:
                    return Skipped;
                default:
                    return "ไพ่ก่อนหน้าคือใบที่ต่างออกไป\nลองดูใหม่อีกครั้ง";
            }
        }

        /// <summary>
        /// Symbol shown alongside feedback text, so colour is never the only cue (spec 8.8).
        ///
        /// These are NOT the obvious U+2713 CHECK MARK / U+2717 BALLOT X. Sarabun's cmap
        /// contains no check mark and no ballot X at any codepoint, so those two would render as
        /// TMP's missing-glyph box on every trial of every session - turning the accessibility
        /// feature into nothing at all for exactly the patients whose red/green discrimination
        /// spec 8.8 is worried about. U+221A SQUARE ROOT is the tick-shaped mark Sarabun does
        /// ship, and U+00D7 MULTIPLICATION SIGN is the conventional wrong-mark.
        ///
        /// StringsTests.EveryCharacterStringsCanEmitHasAGlyphInTheShippedFontAsset holds this
        /// honest: any icon added here that the font cannot draw fails the build.
        ///
        /// The choice of mark is on the native-speaker / clinical review list with the section
        /// 8.7 copy - a Thai reader may not read a square-root sign as "correct".
        ///
        /// Invalidated and Anticipation are NOT the wrong-mark, for the same reason FeedbackFor
        /// does not call them incorrect. Both marks below were chosen from what Sarabun's cmap
        /// actually contains - U+2013 EN DASH, U+2022 BULLET and U+25CB WHITE CIRCLE are all
        /// absent, so a nicer-looking neutral mark would have been a missing-glyph box.
        /// </summary>
        public static string IconFor(TrialOutcome outcome)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    return "√"; // SQUARE ROOT
                case TrialOutcome.Omission:
                    return "…"; // HORIZONTAL ELLIPSIS
                case TrialOutcome.Anticipation:
                    return "!"; // EXCLAMATION MARK - attention, not a verdict on the answer
                case TrialOutcome.Invalidated:
                    return "-"; // HYPHEN-MINUS - the conventional "not applicable" mark
                default:
                    return "×"; // MULTIPLICATION SIGN
            }
        }
    }
}
