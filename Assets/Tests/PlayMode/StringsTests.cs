using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using OneBack.Core;
using OneBack.Presentation;
using TMPro;
using UnityEngine;

namespace OneBack.Tests
{
    public class StringsTests
    {
        [Test]
        public void PromptDiffersBetweenOneBackAndTwoBack()
        {
            Assert.AreNotEqual(Strings.Prompt(1), Strings.Prompt(2));
        }

        [Test]
        public void EveryStringIsNonEmpty()
        {
            Assert.IsNotEmpty(Strings.Prompt(1));
            Assert.IsNotEmpty(Strings.Prompt(2));
            Assert.IsNotEmpty(Strings.Yes);
            Assert.IsNotEmpty(Strings.No);
            Assert.IsNotEmpty(Strings.Correct);
            Assert.IsNotEmpty(Strings.Wrong);
            Assert.IsNotEmpty(Strings.Timeout);
            Assert.IsNotEmpty(Strings.ScoreLabel);
            Assert.IsNotEmpty(Strings.ReadyTitle);
            Assert.IsNotEmpty(Strings.ReadyButton);
            Assert.IsNotEmpty(Strings.PracticeBadge);
            Assert.IsNotEmpty(Strings.SummaryTitle);
            Assert.IsNotEmpty(Strings.InstructionsTitle);
            Assert.IsNotEmpty(Strings.InstructionsBody(1));
            Assert.IsNotEmpty(Strings.InstructionsBody(2));
            Assert.IsNotEmpty(Strings.ErrorMissingPatient);
        }

        [Test]
        public void CounterFormatsCurrentOverTotal()
        {
            StringAssert.Contains("3", Strings.Counter(3, 20));
            StringAssert.Contains("20", Strings.Counter(3, 20));
        }

        [Test]
        public void SummaryCorrectIncludesBothNumbers()
        {
            var s = Strings.SummaryCorrect(17, 20);
            StringAssert.Contains("17", s);
            StringAssert.Contains("20", s);
        }

        [Test]
        public void FeedbackDistinguishesCorrectWrongAndTimeout()
        {
            Assert.AreEqual(Strings.Correct, Strings.FeedbackFor(TrialOutcome.Hit));
            Assert.AreEqual(Strings.Correct, Strings.FeedbackFor(TrialOutcome.CorrectRejection));
            Assert.AreEqual(Strings.Wrong, Strings.FeedbackFor(TrialOutcome.Miss));
            Assert.AreEqual(Strings.Wrong, Strings.FeedbackFor(TrialOutcome.FalseAlarm));
            Assert.AreEqual(Strings.Timeout, Strings.FeedbackFor(TrialOutcome.Omission));
        }

        [Test]
        public void PracticeCoachingNeverMentionsLures()
        {
            // Spec 8.5: a patient who learns what a lure is stops being a valid
            // measurement of one. No coaching string may leak the concept.
            foreach (TrialOutcome outcome in System.Enum.GetValues(typeof(TrialOutcome)))
            {
                var text = Strings.PracticeCoaching(outcome, "9. The Hermit");
                StringAssert.DoesNotContain("lure", text.ToLowerInvariant());
                StringAssert.DoesNotContain("ตัวลวง", text);
            }
        }

        [Test]
        public void AllStringsUseExplicitLineBreaksNotAutoWrap()
        {
            // Thai has no inter-word spaces and TMP cannot segment it, so any string long
            // enough to wrap must carry its own break. See spec 8.6.
            foreach (var s in new[]
            {
                Strings.Prompt(1), Strings.Prompt(2),
                Strings.InstructionsBody(1), Strings.InstructionsBody(2),
                Strings.ErrorMissingPatient
            })
            {
                foreach (var line in s.Split('\n'))
                    Assert.LessOrEqual(line.Length, 42,
                        $"line too long to fit without auto-wrap: '{line}'");
            }
        }

        // ------------------------------------------------------------------ copy conformance

        /// <summary>
        /// Every literal here is transcribed from the structure.md section 8.7 table, so a
        /// reviewer can diff this test against the spec by eye. It is deliberately an equality
        /// test rather than a non-empty test: silently changing the approved patient-facing copy
        /// is exactly the kind of change that should break a build.
        ///
        /// This test cannot detect a bad file encoding - see ThaiLiteralsSurvivedFileEncoding.
        /// </summary>
        [Test]
        public void ThaiCopyMatchesTheSpecTableExactly()
        {
            Assert.AreEqual("ไพ่ใบนี้เหมือนกับใบก่อนหน้าหรือไม่?", Strings.Prompt(1));
            Assert.AreEqual("ไพ่ใบนี้เหมือนกับไพ่เมื่อสองใบก่อนหรือไม่?", Strings.Prompt(2));
            Assert.AreEqual("ใช่", Strings.Yes);
            Assert.AreEqual("ไม่ใช่", Strings.No);
            Assert.AreEqual("ถูกต้อง!", Strings.Correct);
            Assert.AreEqual("ไม่ถูกต้อง", Strings.Wrong);
            Assert.AreEqual("หมดเวลา", Strings.Timeout);
            Assert.AreEqual("ข้อ 3 / 20", Strings.Counter(3, 20));
            Assert.AreEqual("คะแนน", Strings.ScoreLabel);
            Assert.AreEqual("พร้อมเริ่มหรือยัง?", Strings.ReadyTitle);
            Assert.AreEqual("เริ่ม", Strings.ReadyButton);
            Assert.AreEqual("แบบฝึกหัด", Strings.PracticeBadge);
            Assert.AreEqual("สรุปผล", Strings.SummaryTitle);
            Assert.AreEqual("ตอบถูก 17 จาก 20 ข้อ", Strings.SummaryCorrect(17, 20));
        }

        /// <summary>
        /// The same check, written entirely in \uXXXX escapes.
        ///
        /// The readable test above cannot actually catch a cp1252 save: this file and Strings.cs
        /// are decoded by the same compiler with the same guess, so a mangled literal here would
        /// compare equal to the identically mangled literal there and the test would pass while
        /// the patient sees garbage. These escapes are pure ASCII, are immune to any decoding
        /// choice, and so are the assertion that really pins the bytes.
        /// </summary>
        [Test]
        public void ThaiLiteralsSurvivedFileEncoding()
        {
            Assert.AreEqual(
                "\u0E44\u0E1E\u0E48\u0E43\u0E1A\u0E19\u0E35\u0E49\u0E40\u0E2B\u0E21\u0E37\u0E2D" +
                "\u0E19\u0E01\u0E31\u0E1A\u0E43\u0E1A\u0E01\u0E48\u0E2D\u0E19\u0E2B\u0E19\u0E49" +
                "\u0E32\u0E2B\u0E23\u0E37\u0E2D\u0E44\u0E21\u0E48?",
                Strings.Prompt(1));
            Assert.AreEqual("\u0E43\u0E0A\u0E48", Strings.Yes);
            Assert.AreEqual("\u0E44\u0E21\u0E48\u0E43\u0E0A\u0E48", Strings.No);
            Assert.AreEqual("\u0E16\u0E39\u0E01\u0E15\u0E49\u0E2D\u0E07!", Strings.Correct);
            Assert.AreEqual("\u0E44\u0E21\u0E48\u0E16\u0E39\u0E01\u0E15\u0E49\u0E2D\u0E07", Strings.Wrong);
            Assert.AreEqual("\u0E2B\u0E21\u0E14\u0E40\u0E27\u0E25\u0E32", Strings.Timeout);
            Assert.AreEqual("\u0E04\u0E30\u0E41\u0E19\u0E19", Strings.ScoreLabel);
            Assert.AreEqual(
                "\u0E1E\u0E23\u0E49\u0E2D\u0E21\u0E40\u0E23\u0E34\u0E48\u0E21\u0E2B\u0E23\u0E37" +
                "\u0E2D\u0E22\u0E31\u0E07?",
                Strings.ReadyTitle);
            Assert.AreEqual("\u0E40\u0E23\u0E34\u0E48\u0E21", Strings.ReadyButton);
            Assert.AreEqual("\u0E41\u0E1A\u0E1A\u0E1D\u0E36\u0E01\u0E2B\u0E31\u0E14", Strings.PracticeBadge);
            Assert.AreEqual("\u0E2A\u0E23\u0E38\u0E1B\u0E1C\u0E25", Strings.SummaryTitle);
        }

        /// <summary>
        /// Spec 8.8 requires text + icon + colour together, never colour alone. The icon is only
        /// an accessibility aid if it renders - see the font-coverage test below for the
        /// machine-checked half of that claim.
        ///
        /// U+221A and U+00D7 rather than the more obvious U+2713 / U+2717: Sarabun's cmap has no
        /// check mark and no ballot X at any codepoint, so the obvious pair cannot be drawn.
        /// </summary>
        [Test]
        public void IconForUsesMarksSarabunActuallyShips()
        {
            Assert.AreEqual("\u221A", Strings.IconFor(TrialOutcome.Hit));
            Assert.AreEqual("\u221A", Strings.IconFor(TrialOutcome.CorrectRejection));
            Assert.AreEqual("\u2026", Strings.IconFor(TrialOutcome.Omission));
            Assert.AreEqual("\u00D7", Strings.IconFor(TrialOutcome.Miss));
            Assert.AreEqual("\u00D7", Strings.IconFor(TrialOutcome.FalseAlarm));

            foreach (TrialOutcome outcome in Enum.GetValues(typeof(TrialOutcome)))
                Assert.IsNotEmpty(Strings.IconFor(outcome), $"no icon for {outcome}");
        }

        // ------------------------------------------------------------------ font coverage

        /// <summary>
        /// Enumerates every string Strings can produce, for the coverage test below.
        /// Anything added to Strings must be added here too, or it ships unchecked.
        /// </summary>
        static IEnumerable<string> EveryStringStringsCanEmit()
        {
            yield return Strings.Prompt(1);
            yield return Strings.Prompt(2);
            yield return Strings.Yes;
            yield return Strings.No;
            yield return Strings.Correct;
            yield return Strings.Wrong;
            yield return Strings.Timeout;
            yield return Strings.ScoreLabel;
            yield return Strings.Counter(3, 20);
            yield return Strings.ReadyTitle;
            yield return Strings.ReadyButton;
            yield return Strings.PracticeBadge;
            yield return Strings.InstructionsTitle;
            yield return Strings.InstructionsBody(1);
            yield return Strings.InstructionsBody(2);
            yield return Strings.SummaryTitle;
            yield return Strings.SummaryCorrect(17, 20);
            yield return Strings.SummaryScore(85);
            yield return Strings.ErrorMissingPatient;
            yield return Strings.ErrorAssets;

            foreach (TrialOutcome outcome in Enum.GetValues(typeof(TrialOutcome)))
            {
                yield return Strings.FeedbackFor(outcome);
                yield return Strings.IconFor(outcome);
                yield return Strings.PracticeCoaching(outcome, "9. The Hermit");
            }

            // The interpolated numbers are the only characters that vary at runtime; cover all
            // ten digits so a counter of "8" is not the first time a glyph is asked for.
            yield return Strings.Counter(1234567890, 1234567890);
            yield return Strings.SummaryCorrect(1234567890, 1234567890);
            yield return Strings.SummaryScore(1234567890);
        }

        /// <summary>
        /// The shipped font asset must contain a glyph for every character Strings can emit.
        ///
        /// This test exists because the plan originally specified U+2713 CHECK MARK and U+2717
        /// BALLOT X for the feedback icon, and Sarabun ships neither. The spec 8.8
        /// text+icon+colour guarantee would have silently degraded to text+box+colour on every
        /// trial of every session, and every other test in this file would still have passed.
        ///
        /// searchFallbacks: false on purpose. A glyph that only resolves through the
        /// LiberationSans fallback means a Latin face is rendering Thai UI, which is a defect,
        /// not a pass.
        ///
        /// tryAddCharacter: false on purpose. true would try to rasterise the missing glyph into
        /// the asset and let the test manufacture its own pass.
        ///
        /// HasCharacters queries m_CharacterLookupDictionary rather than m_CharacterTable, which
        /// is what makes '\n' and U+200B resolve: TMP synthesizes those into the lookup in
        /// ReadFontAssetDefinition and they never appear in the serialized character table. A
        /// scan of characterTable would report false failures for both.
        /// </summary>
        [Test]
        public void EveryCharacterStringsCanEmitHasAGlyphInTheShippedFontAsset()
        {
            var font = Resources.Load<TMP_FontAsset>("Fonts/Sarabun SDF");
            Assert.IsNotNull(font,
                "Resources.Load<TMP_FontAsset>(\"Fonts/Sarabun SDF\") returned null. Without this " +
                "assert every check below would pass vacuously.");
            Assert.IsNotNull(font.characterLookupTable,
                "font asset has no character lookup table; HasCharacters returns false for every " +
                "string regardless of content, which would make the failures below meaningless.");

            var failures = new List<string>();

            foreach (var text in EveryStringStringsCanEmit())
            {
                if (font.HasCharacters(text, out uint[] missing, false, false))
                    continue;

                var sb = new StringBuilder();
                if (missing != null && missing.Length > 0)
                {
                    for (int i = 0; i < missing.Length; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        sb.Append("U+").Append(missing[i].ToString("X4"));
                    }
                }
                else
                {
                    sb.Append("(nothing reported - the font asset failed to resolve its lookup table)");
                }

                failures.Add($"\"{text.Replace("\n", "\\n")}\" is missing {sb}");
            }

            Assert.IsEmpty(failures,
                "the shipped font asset cannot render every string Strings emits; these would " +
                "draw as missing-glyph boxes for a patient:\n  " + string.Join("\n  ", failures));
        }
    }
}
