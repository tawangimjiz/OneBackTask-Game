using NUnit.Framework;
using OneBack.Presentation;
using UnityEngine;

namespace OneBack.Presentation.EditorTests
{
    /// <summary>
    /// Spec 8.2 states RULES, and the plan implemented them as fixed pixel constants. A constant
    /// is exactly 45% at one aspect ratio and wrong everywhere else, and nothing in the project
    /// would have noticed: "45%" was a comment, not an assertion.
    ///
    /// So the table below is the test. The five rows are real tablet resolutions converted to
    /// canvas units through the CanvasScaler formula the scene uses,
    /// scale = (w/1200)^0.5 * (h/1600)^0.5, which is what "Scale With Screen Size, reference
    /// 1200x1600, match 0.5" computes. sizeDelta lives in those units, so the rule has to hold
    /// there.
    ///
    /// EditMode, not PlayMode: these are pure functions, no frame and no scene needed. The whole
    /// file runs in milliseconds.
    /// </summary>
    public sealed class LayoutMathTests
    {
        private const string IPadPortrait = "iPad 4:3 portrait 1536x2048";
        private const string IPadLandscape = "iPad 4:3 landscape 2048x1536";
        private const string IPadPro11 = "iPad Pro 11 portrait 1668x2388";
        private const string SixteenTenPortrait = "16:10 portrait 1200x1920";
        private const string SixteenTenLandscape = "16:10 landscape 1920x1200";

        // canvas units, canvas units, device label
        private static readonly object[] Devices =
        {
            new object[] { 1200f, 1600f, IPadPortrait },
            new object[] { 1600f, 1200f, IPadLandscape },
            new object[] { 1158f, 1658f, IPadPro11 },
            new object[] { 1095f, 1753f, SixteenTenPortrait },
            new object[] { 1753f, 1095f, SixteenTenLandscape },
        };

        [TestCaseSource(nameof(Devices))]
        public void CardIsExactly45PercentOfTheShorterAxis(float w, float h, string device)
        {
            var canvas = new Vector2(w, h);
            var card = LayoutMath.CardSize(canvas);
            float shorter = Mathf.Min(w, h);

            Assert.That(card.x / shorter, Is.EqualTo(0.45f).Within(0.0005f),
                $"{device}: card width {card.x:F1} is {(card.x / shorter) * 100f:F1}% of the " +
                $"shorter axis {shorter:F0}; spec 8.2 says 45%. (The plan's fixed 540 gives " +
                $"{(540f / shorter) * 100f:F1}% here.)");
        }

        [TestCaseSource(nameof(Devices))]
        public void CardKeepsTheDecksAspectAtEveryAspectRatio(float w, float h, string device)
        {
            var card = LayoutMath.CardSize(new Vector2(w, h));

            Assert.That(card.x / card.y, Is.EqualTo(LayoutMath.CardAspect).Within(1e-4f),
                $"{device}: card rect {card.x:F1}x{card.y:F1} is not the deck's 2:3. " +
                "preserveAspect would letterbox the sprite inside a wrong rect rather than fix it.");
        }

        [TestCaseSource(nameof(Devices))]
        public void CardIsNeverDominant(float w, float h, string device)
        {
            var card = LayoutMath.CardSize(new Vector2(w, h));

            Assert.That(card.x, Is.LessThan(w),
                $"{device}: card is wider than the screen.");
            Assert.That(card.y, Is.LessThan(h),
                $"{device}: card is taller than the screen - which is exactly what " +
                "AspectRatioFitter.FitInParent produced (full screen height, 89% of the width).");
        }

        [TestCaseSource(nameof(Devices))]
        public void EachResponseButtonClearsSpec82sFloors(float w, float h, string device)
        {
            var button = LayoutMath.ResponseButtonSize(new Vector2(w, h));

            Assert.That(button.x / w, Is.GreaterThanOrEqualTo(LayoutMath.MinButtonWidthFractionOfScreen),
                $"{device}: response button is {(button.x / w) * 100f:F1}% of screen width; " +
                "spec 8.2 requires >= 25% because tremor is common in this population. " +
                $"(The plan's fixed 440 gives {(440f / w) * 100f:F1}% here.)");

            Assert.That(button.y, Is.GreaterThanOrEqualTo(LayoutMath.MinButtonHeight),
                $"{device}: response button is {button.y:F1} units tall; spec 8.2 requires >= 120.");
        }

        [TestCaseSource(nameof(Devices))]
        public void TheReadyButtonClearsTheSameFloors(float w, float h, string device)
        {
            var button = LayoutMath.ReadyButtonSize(new Vector2(w, h));

            Assert.That(button.x / w, Is.GreaterThanOrEqualTo(LayoutMath.MinButtonWidthFractionOfScreen),
                $"{device}: ready button is {(button.x / w) * 100f:F1}% of screen width.");
            Assert.That(button.y, Is.GreaterThanOrEqualTo(LayoutMath.MinButtonHeight),
                $"{device}: ready button is {button.y:F1} units tall.");
        }

        [Test]
        public void TheTwoResponseButtonsAndTheirGutterFitInsideThePanel()
        {
            Assert.That(2f * LayoutMath.ResponseButtonWidthFraction, Is.LessThanOrEqualTo(1f),
                "The two buttons overlap: they are anchored at [0, f] and [1-f, 1] of the panel.");
            Assert.That(2f * LayoutMath.ResponseButtonWidthFraction, Is.LessThan(1f),
                "There is no gutter between YES and NO - two adjacent full-height targets with " +
                "no gap invite a mis-tap, which lands in the data as a wrong answer.");
        }

        /// <summary>
        /// The button height floor is NOT unconditional, and pretending otherwise is how a floor
        /// stops being a floor. Both button heights are proportional to the canvas while their
        /// insets are constants, so for any fractions there is a canvas short enough to breach 120.
        ///
        /// Fix round 1: this test previously pinned 818.18, the RESPONSE buttons' boundary, and
        /// called it "the button height floor". It is the looser of two. The READY button is
        /// (0.40 - 0.28)*H = 0.12H, so it breaches 120 below H = 1000 - 182 units HIGHER. The floor
        /// was therefore pinned at a height where it was already broken for one of the three
        /// buttons spec 8.2's ">= 120px tall" applies to. Worked example: a 1920x700 browser window
        /// scales to a 2295x837 canvas, where the response buttons are 124 units (pass) and the
        /// Ready button is 100 (fail). A threshold that names only one of two buttons is not a
        /// threshold, so this now asserts BOTH and pins the BINDING one.
        /// </summary>
        [Test]
        public void TheButtonHeightFloorHoldsAboveAKnownCanvasHeight()
        {
            Assert.That(LayoutMath.MinCanvasHeightForResponseButtonFloor,
                Is.EqualTo(818.18f).Within(0.01f),
                "The response buttons' boundary moved: (120 + 60) / 0.22.");

            Assert.That(LayoutMath.MinCanvasHeightForReadyButtonFloor,
                Is.EqualTo(1000f).Within(0.01f),
                "The ready button's boundary moved: 120 / (0.40 - 0.28).");

            float boundary = LayoutMath.MinCanvasHeightForButtonHeightFloor;

            Assert.That(boundary, Is.EqualTo(1000f).Within(0.01f),
                "The BINDING boundary is the ready button's, not the response buttons'. If this " +
                "reads 818 again, the floor is being pinned where it is already breached.");

            // At the binding boundary every button is exactly on the floor or above it.
            Assert.That(LayoutMath.ReadyButtonSize(new Vector2(1200f, boundary)).y,
                Is.EqualTo(LayoutMath.MinButtonHeight).Within(0.01f));
            Assert.That(LayoutMath.ResponseButtonSize(new Vector2(1200f, boundary)).y,
                Is.GreaterThanOrEqualTo(LayoutMath.MinButtonHeight));

            // Just below it, the ready button really is breached - otherwise the formula and the
            // boundary disagree and the boundary is decorative.
            Assert.That(LayoutMath.ReadyButtonSize(new Vector2(1200f, boundary - 1f)).y,
                Is.LessThan(LayoutMath.MinButtonHeight));

            // And the reviewer's worked example, as a fact in the suite rather than a note.
            var shortWindow = new Vector2(2295f, 837f);
            Assert.That(LayoutMath.ResponseButtonSize(shortWindow).y,
                Is.GreaterThanOrEqualTo(LayoutMath.MinButtonHeight),
                "2295x837: the response buttons were the ones that PASSED here.");
            Assert.That(LayoutMath.ReadyButtonSize(shortWindow).y, Is.LessThan(LayoutMath.MinButtonHeight),
                "2295x837 is the canvas a 1920x700 browser window produces, and the ready button " +
                "is 100 units there. This assertion documents a REAL breach that the old " +
                "818-unit boundary declared fine.");
        }

        // ---- the card as it actually ships on the trial screen ------------------
        //
        // CardSize above is spec 8.2's rule AS WRITTEN and stays exactly 45% at every row.
        // TrialCardSize is the rule as it can be HONOURED, bounded on both axes. The two are
        // deliberately separate functions so the gap between them is visible rather than folded
        // into one number that is 45% only sometimes.

        [TestCaseSource(nameof(Devices))]
        public void TheTrialCardNeverExceedsTheRuleAndKeepsTheAspect(float w, float h, string device)
        {
            var canvas = new Vector2(w, h);
            var shipped = LayoutMath.TrialCardSize(canvas);
            var rule = LayoutMath.CardSize(canvas);

            Assert.That(shipped.y, Is.LessThanOrEqualTo(rule.y + 0.01f),
                $"{device}: the cap made the card BIGGER than spec 8.2's 45%. The cap may only " +
                "ever shrink the card; if it can grow it, it is not a cap.");

            Assert.That(shipped.x / shipped.y, Is.EqualTo(LayoutMath.CardAspect).Within(1e-4f),
                $"{device}: capped card {shipped.x:F1}x{shipped.y:F1} lost the deck's 2:3.");
        }

        [Test]
        public void PortraitIsUntouchedByTheCapAndLandscapeIsNot()
        {
            // The whole point of deriving the cap from the neighbouring rects: portrait already
            // fitted, so portrait must not move. If a future change starts shrinking the portrait
            // card, that is a regression against spec 8.2's stated 45% and this fails.
            foreach (var row in new[]
                     {
                         new Vector2(1200f, 1600f),
                         new Vector2(1158f, 1658f),
                         new Vector2(1095f, 1753f),
                     })
            {
                Assert.That(LayoutMath.TrialCardSize(row), Is.EqualTo(LayoutMath.CardSize(row)),
                    $"portrait {row.x}x{row.y} must be untouched by the vertical cap.");
            }

            foreach (var row in new[] { new Vector2(1600f, 1200f), new Vector2(1753f, 1095f) })
            {
                Assert.That(LayoutMath.TrialCardSize(row).y,
                    Is.LessThan(LayoutMath.CardSize(row).y),
                    $"landscape {row.x}x{row.y} must be capped - uncapped, 45% of the shorter " +
                    "axis is 67.5% of the screen HEIGHT, which swallows the practice badge whole.");
            }
        }

        /// <summary>
        /// The property the cap exists for, asserted directly instead of by re-deriving the
        /// formula: the shipped card must not run into the rects above and below it, at any row.
        ///
        /// This composes INDEPENDENT quantities - TrialCardSize on one side, the prompt and top-row
        /// band constants on the other - so it is not circular. Re-implementing MaxCardHeight in
        /// the test would only prove the test can do arithmetic.
        ///
        /// FeedbackText and FeedbackIcon are deliberately NOT checked here: spec 8.2 calls feedback
        /// a "centre overlay", so it is allowed to sit over the card. See
        /// MainGameSceneTests for the guard that they never overlap EACH OTHER, which spec 8.8
        /// does require.
        /// </summary>
        [TestCaseSource(nameof(Devices))]
        public void TheTrialCardClearsThePromptAndTheTopRow(float w, float h, string device)
        {
            var canvas = new Vector2(w, h);
            var card = LayoutMath.TrialCardSize(canvas);

            float cardCentre = LayoutMath.CardAnchorY * h;
            float cardBottom = cardCentre - card.y * 0.5f;
            float cardTop = cardCentre + card.y * 0.5f;

            float promptTop = LayoutMath.PromptAnchorY * h + LayoutMath.PromptHeight * 0.5f;
            float topRowBottom = h - LayoutMath.TopRowInset - LayoutMath.TopRowHeight;

            Assert.That(cardBottom, Is.GreaterThanOrEqualTo(promptTop),
                $"{device}: the card's bottom edge ({cardBottom:F1}) is below the prompt's top " +
                $"edge ({promptTop:F1}) - they overlap by {promptTop - cardBottom:F1} units. " +
                "Uncapped, this was 81 units at 1600x1200 and 79 at 1753x1095.");

            Assert.That(cardTop, Is.LessThanOrEqualTo(topRowBottom),
                $"{device}: the card's top edge ({cardTop:F1}) is above the bottom of the " +
                $"Counter/Badge/Score row ({topRowBottom:F1}). Uncapped, the card swallowed the " +
                "PracticeBadge ENTIRELY in landscape - a 70-unit rect intersection - and that " +
                "badge is what tells the patient the block does not count.");

            Assert.That(cardBottom, Is.GreaterThan(0f), $"{device}: card runs off the bottom.");
            Assert.That(cardTop, Is.LessThan(h), $"{device}: card runs off the top.");
        }

        /// <summary>
        /// Spec 8.2's feedback is a "centre overlay" and may cover the card, but spec 8.8 requires
        /// the icon and the text to be read TOGETHER - so those two may never cover each other,
        /// nor the prompt. In landscape they previously overlapped by 30-40 units.
        /// </summary>
        [TestCaseSource(nameof(Devices))]
        public void FeedbackIconAndTextNeverCoverEachOtherOrThePrompt(float w, float h, string device)
        {
            float iconBottom = LayoutMath.FeedbackIconAnchorY * h - LayoutMath.FeedbackIconHeight * 0.5f;
            float textTop = LayoutMath.FeedbackTextAnchorY * h + LayoutMath.FeedbackTextHeight * 0.5f;
            float textBottom = LayoutMath.FeedbackTextAnchorY * h - LayoutMath.FeedbackTextHeight * 0.5f;
            float promptTop = LayoutMath.PromptAnchorY * h + LayoutMath.PromptHeight * 0.5f;

            Assert.That(iconBottom, Is.GreaterThanOrEqualTo(textTop),
                $"{device}: feedback icon and feedback text overlap by " +
                $"{textTop - iconBottom:F1} units. Spec 8.8 wants text AND icon AND colour, so an " +
                "icon sitting on the words degrades three cues to two.");

            Assert.That(textBottom, Is.GreaterThanOrEqualTo(promptTop),
                $"{device}: feedback text overlaps the prompt by {promptTop - textBottom:F1} units.");
        }

        [Test]
        public void TheReferenceResolutionStillReproducesThePlansCardSize()
        {
            // 1200x1600 is the one aspect ratio where the plan's magic 540x810 was correct.
            // Keeping that agreement means this change is a generalisation, not a redesign.
            var card = LayoutMath.CardSize(new Vector2(1200f, 1600f));

            Assert.That(card.x, Is.EqualTo(540f).Within(0.01f));
            Assert.That(card.y, Is.EqualTo(810f).Within(0.01f));
        }
    }
}
