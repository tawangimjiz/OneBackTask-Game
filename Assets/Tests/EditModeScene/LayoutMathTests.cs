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
        /// stops being a floor. The panel's height is proportional to the canvas but its bottom
        /// inset is a constant, so below a certain canvas height 120 units stops being available.
        /// Stated here so the boundary is a fact in the suite rather than a surprise on a phone.
        /// </summary>
        [Test]
        public void TheButtonHeightFloorHoldsAboveAKnownCanvasHeight()
        {
            float boundary = LayoutMath.MinCanvasHeightForButtonHeightFloor;

            Assert.That(boundary, Is.EqualTo(818.18f).Within(0.01f),
                "The boundary moved - re-check every row of the device table above it.");

            Assert.That(LayoutMath.ResponseButtonSize(new Vector2(1200f, boundary)).y,
                Is.EqualTo(LayoutMath.MinButtonHeight).Within(0.01f));

            Assert.That(LayoutMath.ResponseButtonSize(new Vector2(1200f, boundary - 100f)).y,
                Is.LessThan(LayoutMath.MinButtonHeight),
                "Below the boundary the floor really is breached; if this passes, the formula " +
                "and the boundary disagree.");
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
