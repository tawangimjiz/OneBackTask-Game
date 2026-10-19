using System;
using System.Collections.Generic;
using System.Reflection;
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
            foreach (var emitted in EveryStringStringsCanEmit())
                Assert.IsNotEmpty(emitted.Text, emitted.Label + " is empty");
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
            Assert.AreEqual(Strings.Skipped, Strings.FeedbackFor(TrialOutcome.Invalidated));
            Assert.AreEqual(Strings.TooFast, Strings.FeedbackFor(TrialOutcome.Anticipation));
        }

        /// <summary>
        /// "ไม่ถูกต้อง" is a verdict on the patient's answer, and for two outcomes there is no answer
        /// to pass a verdict on.
        ///
        /// An Invalidated trial is one the tab lost visibility for - spec 9.3 excludes it precisely
        /// because the patient never saw the card - so 2000 ms of "incorrect x" tells an MCI patient
        /// they failed something they were never shown. An Anticipation is excluded from d-prime
        /// whether or not the answer was right (spec 6.6), so roughly half of them were correct and
        /// "incorrect" is simply false. Both used to reach FeedbackFor's and IconFor's default case.
        ///
        /// This is written against Wrong and the cross rather than against the new copy, so it stays
        /// true when the native-speaker review rewords the neutral strings - and it fails the moment
        /// either outcome falls back into the blaming branch again. The wording itself is pinned by
        /// equality in UnreviewedCopyOutsideTheSpecTableIsPinnedPendingReview.
        /// </summary>
        [Test]
        public void ATrialThePatientNeverSawOrAnsweredTooFastIsNotToldItWasWrong()
        {
            foreach (var outcome in new[] { TrialOutcome.Invalidated, TrialOutcome.Anticipation })
            {
                Assert.AreNotEqual(Strings.Wrong, Strings.FeedbackFor(outcome),
                    $"FeedbackFor({outcome}) is \"{Strings.Wrong}\". An invalidated trial is one the " +
                    "patient never saw (spec 9.3) and an anticipation may well have been answered " +
                    "correctly (spec 6.6) - neither is the patient getting something wrong, and this " +
                    "string is shown to a person with MCI for 2000 ms.");

                Assert.AreNotEqual(Strings.IconFor(TrialOutcome.Miss), Strings.IconFor(outcome),
                    $"IconFor({outcome}) is the wrong-mark. Spec 8.8 pairs the icon with the text " +
                    "precisely so the icon carries the same meaning; a cross beside neutral wording " +
                    "just restores the accusation.");

                Assert.IsNotEmpty(Strings.FeedbackFor(outcome),
                    $"FeedbackFor({outcome}) is empty. Silence is not the fix: the patient needs to " +
                    "know the trial ended and why it was not their failure.");
            }
        }

        [Test]
        public void PracticeCoachingNeverMentionsLures()
        {
            // Spec 8.5: a patient who learns what a lure is stops being a valid
            // measurement of one. No coaching string may leak the concept.
            //
            // This is a blocklist and it only catches the careless case. It cannot see a
            // sentence that leaks the SCHEDULE without using either word - the real guard for
            // that is PracticeCoachingCopyIsPinnedSoItCannotChangeSilently below.
            foreach (TrialOutcome outcome in Enum.GetValues(typeof(TrialOutcome)))
            {
                var text = Strings.PracticeCoaching(outcome, "9. The Hermit");
                StringAssert.DoesNotContain("lure", text.ToLowerInvariant());
                StringAssert.DoesNotContain("ตัวลวง", text);
            }
        }

        /// <summary>
        /// Pins every PracticeCoaching return by exact equality.
        ///
        /// This test is NOT a claim that the words are right. They are invented copy awaiting the
        /// native-speaker and clinical review (structure.md open item 2). It exists so the copy
        /// cannot change SILENTLY.
        ///
        /// PracticeCoachingNeverMentionsLures is a two-word blocklist, and a two-word blocklist
        /// cannot guard a semantic property. A reviewer replaced the default-case coaching with
        /// "this card was placed to look like the previous one to trick you; every three cards
        /// there is always one matching card" and the entire suite stayed green - copy that lets
        /// a patient score well without using working memory at all, which is precisely the
        /// failure mode spec 8.5 exists to prevent. No assertion can decide whether a Thai
        /// sentence leaks the schedule; a human can.
        ///
        /// So the unguardable semantic property is converted into a guarded change-control
        /// property: any edit to coaching copy fails the build and forces a human to re-read
        /// spec 8.5 before it can land. Anyone legitimately updating the coaching must update
        /// this test too, and that edit is visible in a diff and reviewable.
        /// </summary>
        [Test]
        public void PracticeCoachingCopyIsPinnedSoItCannotChangeSilently()
        {
            const string card = "9. The Hermit";

            Assert.AreEqual("ถูกต้องแล้ว ทำต่อได้เลย",
                Strings.PracticeCoaching(TrialOutcome.Hit, card));
            Assert.AreEqual("ถูกต้องแล้ว ทำต่อได้เลย",
                Strings.PracticeCoaching(TrialOutcome.CorrectRejection, card));
            Assert.AreEqual("ลองตอบให้ทันเวลานะ",
                Strings.PracticeCoaching(TrialOutcome.Omission, card));
            Assert.AreEqual("ค่อยๆ ดูไพ่ก่อนตอบนะ",
                Strings.PracticeCoaching(TrialOutcome.Anticipation, card));
            Assert.AreEqual("ข้อนี้ข้ามไป",
                Strings.PracticeCoaching(TrialOutcome.Invalidated, card));
            Assert.AreEqual("ไพ่ก่อนหน้าคือใบที่ต่างออกไป\nลองดูใหม่อีกครั้ง",
                Strings.PracticeCoaching(TrialOutcome.Miss, card));
            Assert.AreEqual("ไพ่ก่อนหน้าคือใบที่ต่างออกไป\nลองดูใหม่อีกครั้ง",
                Strings.PracticeCoaching(TrialOutcome.FalseAlarm, card));

            // referenceCardName is deliberately unused for now (see Strings.PracticeCoaching).
            // Naming the reference card to a patient mid-practice is a spec 8.5 decision that
            // needs review, so it may not arrive as a quiet edit either.
            foreach (TrialOutcome outcome in Enum.GetValues(typeof(TrialOutcome)))
                Assert.AreEqual(
                    Strings.PracticeCoaching(outcome, card),
                    Strings.PracticeCoaching(outcome, "0. The Fool"),
                    $"coaching for {outcome} now varies with referenceCardName. Telling a patient " +
                    "which card the reference was is a spec 8.5 decision, not a refactor.");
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
        /// Pins the copy that structure.md 8.7 does NOT contain.
        ///
        /// The test above pins the approved table. These strings have no spec row at all - they
        /// were invented to fill screens the spec sketches but does not word - and until now they
        /// were pinned nowhere: a reviewer changed InstructionsTitle from "วิธีเล่น" to
        /// "กติกาการเล่นเกมไพ่" and got 24/24 green. That is backwards. Approved copy was pinned
        /// twice and unblessed copy zero times, when unblessed copy is the copy most likely to be
        /// edited casually before the review lands.
        ///
        /// This is a change-control gate, NOT a claim of correctness. It is EXPECTED to be
        /// updated - deliberately, in a reviewable diff - when the native-speaker and clinical
        /// review (structure.md open item 2) returns. Do not "fix" a failure here by copying the
        /// new value in without reading what changed.
        ///
        /// The five PracticeCoaching returns are the same kind of unreviewed copy and are pinned
        /// separately, in PracticeCoachingCopyIsPinnedSoItCannotChangeSilently, because they
        /// carry an extra spec 8.5 obligation the rest of these do not.
        /// </summary>
        [Test]
        public void UnreviewedCopyOutsideTheSpecTableIsPinnedPendingReview()
        {
            Assert.AreEqual("วิธีเล่น", Strings.InstructionsTitle);

            Assert.AreEqual(
                "ไพ่จะปรากฏทีละใบ\n" +
                "ให้เปรียบเทียบไพ่ใบที่เห็น\n" +
                "กับไพ่ใบก่อนหน้า\n" +
                "ถ้าเหมือนกันให้กด ใช่\n" +
                "ถ้าไม่เหมือนให้กด ไม่ใช่",
                Strings.InstructionsBody(1));

            Assert.AreEqual(
                "ไพ่จะปรากฏทีละใบ\n" +
                "ให้เปรียบเทียบไพ่ใบที่เห็น\n" +
                "กับไพ่เมื่อสองใบก่อนหน้า\n" +
                "ถ้าเหมือนกันให้กด ใช่\n" +
                "ถ้าไม่เหมือนให้กด ไม่ใช่",
                Strings.InstructionsBody(2));

            Assert.AreEqual("ไม่พบข้อมูลผู้เข้าร่วม\nกรุณาติดต่อเจ้าหน้าที่",
                Strings.ErrorMissingPatient);
            Assert.AreEqual("ไม่สามารถโหลดไพ่ได้\nกรุณาติดต่อเจ้าหน้าที่",
                Strings.ErrorAssets);

            // The label itself is spec 8.7; the "label space number" layout is invented.
            Assert.AreEqual("คะแนน 85", Strings.SummaryScore(85));

            // Fix round 1: neutral feedback for the two outcomes that are not the patient's failure.
            // Skipped repeats the sentence PracticeCoaching already used for Invalidated, so it is
            // pinned in two places on purpose - one phrase, one concept, one thing to review.
            Assert.AreEqual("ข้อนี้ข้ามไป", Strings.Skipped);
            Assert.AreEqual("เร็วเกินไป", Strings.TooFast);

            // Skip button (Guided Tutorial / Practice) and its confirmation question.
            Assert.AreEqual("ข้าม", Strings.SkipButtonLabel);
            Assert.AreEqual("ต้องการข้ามบทเรียนแนะนำหรือไม่?", Strings.SkipConfirmQuestion(true));
            Assert.AreEqual("ต้องการข้ามแบบฝึกหัดหรือไม่?", Strings.SkipConfirmQuestion(false));

            // Home screen: persistent header, and the three tier-picker button labels.
            Assert.AreEqual("One back task", Strings.HomeTitle);
            Assert.AreEqual("ง่าย", Strings.TierLabel(1));
            Assert.AreEqual("กลาง", Strings.TierLabel(2));
            Assert.AreEqual("ยาก", Strings.TierLabel(3));

            Assert.AreEqual("ธีม: สว่าง", Strings.ThemeToggleLabel(true));
            Assert.AreEqual("ธีม: มืด", Strings.ThemeToggleLabel(false));
            Assert.AreEqual("เสียง: เปิด", Strings.SoundToggleLabel(true));
            Assert.AreEqual("เสียง: ปิด", Strings.SoundToggleLabel(false));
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

            // Fix round 1's neutral feedback copy. Pinned here as well as by the readable equality
            // test, because identically-mangled literals compare equal and these two are the newest
            // Thai in the file.
            Assert.AreEqual(
                "\u0E02\u0E49\u0E2D\u0E19\u0E35\u0E49\u0E02\u0E49\u0E32\u0E21\u0E44\u0E1B",
                Strings.Skipped);
            Assert.AreEqual(
                "\u0E40\u0E23\u0E47\u0E27\u0E40\u0E01\u0E34\u0E19\u0E44\u0E1B",
                Strings.TooFast);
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

            // Fix round 1. Both of these were the cross until now. The candidates that would have
            // read better - U+2013 EN DASH, U+2022 BULLET, U+25CB WHITE CIRCLE - are absent from
            // Sarabun's cmap, so these two ASCII marks are what the shipped font can actually draw.
            Assert.AreEqual("!", Strings.IconFor(TrialOutcome.Anticipation));
            Assert.AreEqual("-", Strings.IconFor(TrialOutcome.Invalidated));

            foreach (TrialOutcome outcome in Enum.GetValues(typeof(TrialOutcome)))
                Assert.IsNotEmpty(Strings.IconFor(outcome), $"no icon for {outcome}");
        }

        // ------------------------------------------------------- the emitted-string enumeration

        const BindingFlags PublicStatic =
            BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;

        /// <summary>
        /// Sample argument values, by parameter type. Every public static member of Strings must
        /// be callable from this table or the enumeration fails loudly - see ArgumentTuples.
        ///
        /// 1234567890 is in the int samples so all ten digit glyphs are exercised: a counter
        /// reading "8" must not be the first time that glyph is asked for.
        /// </summary>
        static readonly Dictionary<Type, object[]> ArgumentSamples = BuildArgumentSamples();

        static Dictionary<Type, object[]> BuildArgumentSamples()
        {
            var outcomes = new List<object>();
            foreach (TrialOutcome outcome in Enum.GetValues(typeof(TrialOutcome)))
                outcomes.Add(outcome);

            return new Dictionary<Type, object[]>
            {
                { typeof(int), new object[] { 1, 2, 1234567890 } },
                { typeof(string), new object[] { "9. The Hermit" } },
                { typeof(bool), new object[] { true, false } },
                { typeof(TrialOutcome), outcomes.ToArray() },
            };
        }

        /// <summary>
        /// Every string Strings can produce, discovered by reflection rather than by hand.
        ///
        /// The hand-written list this replaced decayed the moment anyone added a member: a
        /// reviewer added `public static string ClinicianNote => "Session U+2713 complete";` to
        /// Strings without touching the list and got 24/24 green, with a character Sarabun cannot
        /// draw shipping to a patient. Reflection cannot forget.
        ///
        /// Nothing here ever skips a member. A member whose parameter shape is not in
        /// ArgumentSamples fails the build by name, because a `continue` would rebuild the exact
        /// hole this closes.
        /// </summary>
        static IEnumerable<Emitted> EveryStringStringsCanEmit()
        {
            foreach (var property in typeof(Strings).GetProperties(PublicStatic))
            {
                if (property.PropertyType != typeof(string))
                {
                    Assert.Fail($"Strings.{property.Name} is a {property.PropertyType.Name}, not a " +
                                "string. StringsTests only knows how to check strings; either it is " +
                                "not patient-facing and does not belong on Strings, or this " +
                                "enumeration needs to learn about it.");
                    yield break;
                }

                var getter = property.GetGetMethod();
                if (getter == null)
                {
                    Assert.Fail($"Strings.{property.Name} has no public getter, so nothing can " +
                                "check what it emits.");
                    yield break;
                }

                yield return new Emitted("Strings." + property.Name, (string)getter.Invoke(null, null));
            }

            foreach (var method in typeof(Strings).GetMethods(PublicStatic))
            {
                if (method.IsSpecialName) continue; // property accessors, already covered above

                if (method.ReturnType != typeof(string))
                {
                    Assert.Fail($"Strings.{method.Name} returns {method.ReturnType.Name}, not a " +
                                "string, so nothing below can check the characters it produces.");
                    yield break;
                }

                foreach (var args in ArgumentTuples(method))
                    yield return new Emitted(
                        $"Strings.{method.Name}({Describe(args)})",
                        (string)method.Invoke(null, args));
            }
        }

        /// <summary>Cartesian product of the sample values for a member's parameters.</summary>
        static IEnumerable<object[]> ArgumentTuples(MethodInfo method)
        {
            var parameters = method.GetParameters();
            var samples = new object[parameters.Length][];

            for (int i = 0; i < parameters.Length; i++)
            {
                object[] values;
                if (!ArgumentSamples.TryGetValue(parameters[i].ParameterType, out values))
                {
                    Assert.Fail(
                        $"Strings.{method.Name} takes a {parameters[i].ParameterType.Name} " +
                        $"parameter ('{parameters[i].Name}') and StringsTests.ArgumentSamples has " +
                        "no sample values for that type, so nothing can check the characters that " +
                        "member emits. Add samples for the type. Skipping the member instead would " +
                        "rebuild the silent hole this enumeration exists to close.");
                    yield break;
                }
                samples[i] = values;
            }

            var index = new int[parameters.Length];
            while (true)
            {
                var args = new object[parameters.Length];
                for (int i = 0; i < parameters.Length; i++) args[i] = samples[i][index[i]];
                yield return args;

                int k = parameters.Length - 1;
                while (k >= 0 && ++index[k] >= samples[k].Length) { index[k] = 0; k--; }
                if (k < 0) yield break;
            }
        }

        static string Describe(object[] args)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                var s = args[i] as string;
                sb.Append(s == null ? args[i].ToString() : "\"" + s + "\"");
            }
            return sb.ToString();
        }

        struct Emitted
        {
            public readonly string Label;
            public readonly string Text;
            public Emitted(string label, string text) { Label = label; Text = text; }
        }

        /// <summary>
        /// The set of members Strings exposes, pinned.
        ///
        /// EveryStringStringsCanEmit fails loudly on a parameter shape it cannot call, so nothing
        /// is silently skipped there. This test covers the other half: it makes ADDING a
        /// patient-facing string a deliberate, reviewable act rather than a quiet one. A new
        /// member reaches a patient's eyes; it should not reach them without someone noticing.
        ///
        /// A failure here is not a bug report. Add the member's signature to Expected, and while
        /// you are there give the new string an equality pin in
        /// UnreviewedCopyOutsideTheSpecTableIsPinnedPendingReview.
        /// </summary>
        [Test]
        public void TheSetOfPatientFacingStringsIsPinned()
        {
            var expected = new[]
            {
                "String Correct",
                "String Counter(Int32, Int32)",
                "String BackToHubLabel",
                "String ErrorAssets",
                "String ErrorHostStart",
                "String ErrorMissingPatient",
                "String ExitLabel",
                "String FeedbackFor(TrialOutcome)",
                "String HomeTitle",
                "String IconFor(TrialOutcome)",
                "String InstructionsBody(Int32)",
                "String InstructionsTitle",
                "String No",
                "String PracticeBadge",
                "String PracticeCoaching(TrialOutcome, String)",
                "String Prompt(Int32)",
                "String ReadyButton",
                "String ReadyTitle",
                "String ScoreLabel",
                "String Skipped",
                "String SkipButtonLabel",
                "String SkipConfirmQuestion(Boolean)",
                "String SummaryCorrect(Int32, Int32)",
                "String SummarySaveFailed",
                "String SummaryScore(Int32)",
                "String SummaryTitle",
                "String SoundToggleLabel(Boolean)",
                "String ThemeToggleLabel(Boolean)",
                "String Timeout",
                "String TierLabel(Int32)",
                "String TooFast",
                "String Wrong",
                "String Yes",
            };

            var actual = new List<string>();

            foreach (var property in typeof(Strings).GetProperties(PublicStatic))
                actual.Add($"{property.PropertyType.Name} {property.Name}");

            foreach (var method in typeof(Strings).GetMethods(PublicStatic))
            {
                if (method.IsSpecialName) continue;
                var types = new List<string>();
                foreach (var p in method.GetParameters()) types.Add(p.ParameterType.Name);
                actual.Add($"{method.ReturnType.Name} {method.Name}({string.Join(", ", types)})");
            }

            Assert.AreEqual(expected.Length, actual.Count,
                "the number of public members on Strings changed. Every one of them is text a " +
                "patient reads.\n  expected: " + string.Join("\n            ", expected) +
                "\n  actual:   " + string.Join("\n            ", actual));
            CollectionAssert.AreEquivalent(expected, actual,
                "the set of public members on Strings changed. Every one of them is text a " +
                "patient reads.");
        }

        // ------------------------------------------------------------------ font coverage

        static TMP_FontAsset LoadShippedFontAsset()
        {
            var font = Resources.Load<TMP_FontAsset>("Fonts/Sarabun SDF");
            Assert.IsNotNull(font,
                "Resources.Load<TMP_FontAsset>(\"Fonts/Sarabun SDF\") returned null. Without this " +
                "assert every check below would pass vacuously.");
            Assert.IsNotNull(font.characterLookupTable,
                "font asset has no character lookup table; every check below would be meaningless.");
            return font;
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
            var font = LoadShippedFontAsset();
            var failures = new List<string>();

            foreach (var emitted in EveryStringStringsCanEmit())
            {
                if (font.HasCharacters(emitted.Text, out uint[] missing, false, false))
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

                failures.Add($"{emitted.Label} = \"{emitted.Text.Replace("\n", "\\n")}\" is missing {sb}");
            }

            Assert.IsEmpty(failures,
                "the shipped font asset cannot render every string Strings emits; these would " +
                "draw as missing-glyph boxes for a patient:\n  " + string.Join("\n  ", failures));
        }

        // ------------------------------------------------------------------ line width

        /// <summary>
        /// How wide a line of sentence copy may be, in em.
        ///
        /// Task 11 builds two labels that hold sentences. A TMP font size is in the same units as
        /// the rect, so the usable width is the rect width divided by the point size.
        ///
        /// The budget is the SMALLER of the two, not the larger. A budget taken from the widest
        /// label would pass a line that then overflows the narrower one - and FeedbackText is where
        /// the practice coaching lands (implementation-plan.md:5853 assigns Strings.PracticeCoaching
        /// to it), which is the longest copy in the file.
        ///
        /// FIX ROUND 1 - the widths moved, and this number had to move with them. It was 23.91 em,
        /// from "FeedbackText 1100 px / 46 pt". Task 11 originally gave every label a FIXED
        /// sizeDelta, and 1100 units does not fit the 1095-unit-wide canvas of the 16:10 portrait
        /// row of its own device table - the label was 3 units off-screen each side. Labels are now
        /// bands of the canvas width (LayoutMath.WideLabelWidth = canvasWidth - 2 * 50), so the
        /// budget has to be computed at the NARROWEST canvas the layout supports, not at the
        /// reference one:
        ///
        ///     narrowest canvas in the device table          1095 units wide
        ///     WideLabelWidth(1095) = 1095 - 2 * 50        =  995 units
        ///     Prompt         995 / 44 pt = 22.61 em
        ///     FeedbackText   995 / 46 pt = 21.63 em   &lt;- the tighter of the two, so the budget
        ///
        /// A budget derived from the REFERENCE resolution would be the same mistake in a different
        /// direction: it would pass lines that overflow on the narrowest device anyone plays on.
        /// Nothing in Strings is close to 21.63 today - the widest line is SummaryCorrect at its
        /// ten-digit extreme, 17.77 em - so the tighter budget costs nothing and is the one that is
        /// actually true.
        ///
        /// This is still ONE budget for all of Strings, which is a simplification, and the fix-round
        /// review measured how big a simplification: the scene's tightest label is the YES/NO button
        /// at 9.76 em and Counter/Score at 9.00 em, both under half of this number. Every string
        /// fits the label that actually holds it today (tightest is PracticeCoaching's wrong-answer
        /// line at 11.88 em), but that is measured, not asserted. A per-label guard needs the
        /// string-to-label map, which lives in Task 12/15 code that does not exist yet - so it is
        /// recorded here as a known gap rather than invented.
        /// </summary>
        const float LabelBudgetEm = 21.63f;

        /// <summary>
        /// No line of any string may be wider than the label that has to hold it.
        ///
        /// This replaces AllStringsUseExplicitLineBreaksNotAutoWrap, which did not measure what
        /// its name claimed on three counts, all three proven:
        ///
        ///   - It never asserted a '\n' existed, and Prompt(1)/Prompt(2) - both in the array it
        ///     checked - contain none. The name was false of its own data.
        ///   - line.Length is not a width. Against Sarabun's own advances, Prompt(2) at the old
        ///     42-character limit is 17.00 em, a typical 42-character Latin line is 18.52 em, and
        ///     42 x 'W' is 34.90 em: 2.05x spread for one threshold. The limit was calibrated for
        ///     Thai and silently permissive for Latin - and Latin is what will flow in from card
        ///     names and patient_id.
        ///   - It checked a hardcoded 5 of 25 strings. A reviewer added an 80-character unbroken
        ///     Thai line as a new member and got 24/24 green.
        ///
        /// Width here is summed from the shipped font asset's own horizontal advances, so Thai
        /// tone and vowel marks contribute their real 0 and 'W' contributes its real 0.83 em.
        /// The check runs over the reflection enumeration, so it cannot be outgrown.
        ///
        /// It deliberately does not also assert that '\n' is present. Yes has no line break and
        /// that is not a defect; "needs more than one line" is exactly "is wider than the budget",
        /// which is what this already measures.
        /// </summary>
        [Test]
        public void NoLineIsWiderThanTheLabelThatHasToHoldIt()
        {
            var font = LoadShippedFontAsset();
            var failures = new List<string>();

            foreach (var emitted in EveryStringStringsCanEmit())
            {
                foreach (var line in emitted.Text.Split('\n'))
                {
                    float em = LineWidthEm(font, line);
                    if (em <= LabelBudgetEm) continue;

                    failures.Add($"{emitted.Label}: line \"{line}\" is {em:0.00} em wide, over the " +
                                 $"{LabelBudgetEm:0.00} em budget. Thai has no inter-word spaces " +
                                 "and TMP ships no Thai segmentation, so this would auto-wrap " +
                                 "mid-word (spec 8.6). Break it with an explicit \\n.");
                }
            }

            Assert.IsEmpty(failures,
                "these lines do not fit the labels that have to hold them:\n  " +
                string.Join("\n  ", failures));
        }

        /// <summary>
        /// Width of one line in em, summed from the font asset's own advances.
        ///
        /// Characters the font cannot draw contribute nothing here on purpose - they are a
        /// separate, louder failure in
        /// EveryCharacterStringsCanEmitHasAGlyphInTheShippedFontAsset, and guessing a width for
        /// them would only blur that.
        /// </summary>
        static float LineWidthEm(TMP_FontAsset font, string line)
        {
            float pointSize = font.faceInfo.pointSize;
            Assert.Greater(pointSize, 0f,
                "font asset reports a sampling point size of 0, which would make every width " +
                "below infinite or NaN.");

            float total = 0f;
            foreach (char c in line)
            {
                TMP_Character character;
                if (!font.characterLookupTable.TryGetValue(c, out character)) continue;
                if (character.glyph == null) continue;
                total += character.glyph.metrics.horizontalAdvance / pointSize;
            }
            return total;
        }
    }
}
