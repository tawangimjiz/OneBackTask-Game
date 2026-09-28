using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>
    /// Spec section 8.2 expressed as arithmetic instead of as magic numbers in a scene builder.
    ///
    /// Section 8.2 states RULES - "card = 45% of the SHORTER screen axis", "each response button
    /// >= 25% of screen width and >= 120px tall" - and its preamble says the layout is "responsive
    /// rather than betting on one form factor". A fixed sizeDelta cannot express a rule about the
    /// shorter axis, because uGUI anchors are per-axis: the same 540 that is exactly 45% at the
    /// 1200x1600 reference is 49.3% on a 16:10 tablet.
    ///
    /// Everything is in CANVAS UNITS, i.e. after CanvasScaler has divided physical pixels by
    /// scale = (w/1200)^0.5 * (h/1600)^0.5. That is the space RectTransform.sizeDelta lives in,
    /// so it is the space the rule has to be stated in.
    ///
    /// This file is also the SINGLE SOURCE for the trial screen's vertical band positions. It has
    /// to be: the card's height cap is derived from where the Prompt and the PracticeBadge
    /// actually sit (see MaxCardHeight), so if those move and the cap does not move with them the
    /// card starts overlapping them again. BuildMainGameScene reads every one of these constants
    /// rather than restating them.
    ///
    /// This lives in OneBack.Runtime, not OneBack.Core: Core has noEngineReferences:true, so
    /// UnityEngine.Vector2 is a compile error there. It is still exercised by an EDITMODE suite
    /// (OneBack.Presentation.EditorTests), so keeping Vector2 costs nothing in test time.
    /// </summary>
    public static class LayoutMath
    {
        // ---- card ------------------------------------------------------------

        /// <summary>Spec 8.2: the card's WIDTH is 45% of the shorter screen axis.</summary>
        public const float CardShorterAxisFraction = 0.45f;

        /// <summary>
        /// Fraction used by each of the worked-example cards on the instructions screen
        /// (spec 8.4). Small enough that three of them plus gutters fit across the shorter axis.
        /// </summary>
        public const float ExampleCardShorterAxisFraction = 0.18f;

        /// <summary>Number of worked-example card slots on the instructions screen (spec 8.4).</summary>
        public const int InstructionsExampleCardCount = 3;

        /// <summary>Horizontal spacing between worked-example cards, as a fraction of canvas width.</summary>
        public const float ExampleCardSpacingFraction = 0.22f;

        /// <summary>Vertical anchor of the worked-example row.</summary>
        public const float ExampleCardAnchorY = 0.28f;

        /// <summary>
        /// width / height of the card sprites. The deck is a uniform 2:3, and Image.preserveAspect
        /// only letterboxes the sprite INSIDE whatever rect it is given - it does not choose the
        /// rect. So the rect has to carry the aspect itself.
        /// </summary>
        public const float CardAspect = 2f / 3f;

        /// <summary>Vertical anchor of the card on the trial screen.</summary>
        public const float CardAnchorY = 0.62f;

        /// <summary>
        /// Clearance kept between the card and the rects above and below it. Not zero: these
        /// labels are TextOverflowModes.Overflow with wrapping off, so their ink is free to leave
        /// their rect by a few units, and two rects that merely touch read as a collision.
        /// It costs about 1.4% of the shorter axis at the tightest row of the device table -
        /// see MaxCardHeight.
        /// </summary>
        public const float CardNeighbourGutter = 12f;

        // ---- trial screen vertical bands -------------------------------------
        //
        // Heights are CONSTANTS while positions are FRACTIONS of canvas height, which is what
        // made the fix-round-1 landscape collisions possible: a constant-height stack does not
        // shrink when H does. The fractions below are chosen so every gap still clears at the
        // SHORTEST canvas in the device table (H = 1095, 16:10 landscape), and
        // TrialLayoutTests walks all five rows to keep that true.

        public const float PromptAnchorY = 0.30f;
        public const float PromptHeight = 120f;

        /// <summary>
        /// FeedbackText is a spec 8.2 "centre overlay": it is allowed to sit over the card, but
        /// spec 8.8 requires it never overlap the prompt.
        ///
        /// The feedback ICON no longer lives in this band - see ScreenRefs.PositionFeedbackIcon.
        /// It moved to a corner badge (beside Score, or beside SkipButton during the Guided
        /// Tutorial/Practice demo) per a later iteration's own instruction; spec 8.8 only requires
        /// text + icon + colour to appear TOGETHER for an outcome, not that they sit next to each
        /// other on screen. See structure.md 8.2's amended Feedback row.
        /// </summary>
        public const float FeedbackTextAnchorY = 0.45f;
        public const float FeedbackTextHeight = 160f;

        /// <summary>Distance from the top of the canvas to the top of the Counter/Badge/Score row.</summary>
        public const float TopRowInset = 60f;

        /// <summary>
        /// Height of ALL THREE top-row labels. One number rather than 80/70/80, because
        /// MaxCardHeight's upper bound is "the bottom of the top row" - and with two different
        /// heights that bound is the lower of them, so the card would have to shrink to clear a
        /// label it can only reach horizontally at some aspect ratios. One height makes the
        /// clearance true by construction instead of true by measurement.
        /// </summary>
        public const float TopRowHeight = 70f;

        // ---- label widths (spec 8.2 preamble: responsive, not one form factor) -----
        //
        // Every label is anchored as a BAND of the canvas width rather than given a fixed
        // sizeDelta. The tell that fixed widths were wrong: Prompt and FeedbackText shipped at
        // 1100 units on the 1095-unit-wide canvas of the 16:10 portrait row, i.e. 3 units off
        // screen each side.

        /// <summary>Sentence labels span the canvas minus this inset on each side.</summary>
        public const float WideLabelSideInset = 50f;

        /// <summary>Counter and Score each own this fraction of the canvas width.</summary>
        public const float SideLabelWidthFraction = 0.30f;

        /// <summary>Outer inset of the Counter / Score band.</summary>
        public const float SideLabelInset = 40f;

        /// <summary>Gutter between the Counter/Score bands and the PracticeBadge between them.</summary>
        public const float TopRowGutter = 24f;

        /// <summary>Width of a sentence label (Prompt, FeedbackText, bodies, titles).</summary>
        public static float WideLabelWidth(float canvasWidth) =>
            Mathf.Max(0f, canvasWidth - 2f * WideLabelSideInset);

        /// <summary>Width of the Counter / Score labels.</summary>
        public static float SideLabelWidth(float canvasWidth) =>
            Mathf.Max(0f, canvasWidth * SideLabelWidthFraction - SideLabelInset);

        /// <summary>
        /// Width of the PracticeBadge. It is what is LEFT between the two side bands, so it can
        /// never overlap them at any canvas width - the fix-round-1 report measured the old fixed
        /// 500 unit badge intersecting Counter and Score at every portrait ratio.
        /// </summary>
        public static float PracticeBadgeWidth(float canvasWidth) =>
            Mathf.Max(0f, canvasWidth * (1f - 2f * SideLabelWidthFraction) - 2f * TopRowGutter);

        // ---- response panel and buttons --------------------------------------

        public const float ResponsePanelSideInset = 60f;
        public const float ResponsePanelBottomInset = 60f;
        public const float ResponsePanelTopFraction = 0.22f;

        /// <summary>
        /// Each response button takes this fraction of the ResponsePanel's width; the remaining
        /// 1 - 2*fraction is the gutter between them. Proportional rather than a fixed 440 units,
        /// so spec 8.2's ">= 25% of screen width" holds by construction at every aspect ratio
        /// instead of by luck at the reference one.
        /// </summary>
        public const float ResponseButtonWidthFraction = 0.47f;

        /// <summary>Spec 8.2's floors. Tremor is common in this population.</summary>
        public const float MinButtonWidthFractionOfScreen = 0.25f;
        public const float MinButtonHeight = 120f;

        // Ready screen's single start button, also anchored proportionally.
        public const float ReadyButtonLeft = 0.25f;
        public const float ReadyButtonRight = 0.75f;
        public const float ReadyButtonBottom = 0.28f;
        public const float ReadyButtonTop = 0.40f;

        /// <summary>
        /// The instructions screen's continue button.
        ///
        /// Fix round 1: the instructions screen shipped with NO button at all, so the gate the
        /// session controller opens there had no producer of any kind - the session reached
        /// Instructions and stopped. Sits BELOW the worked-example row, which is centred on
        /// <see cref="ExampleCardAnchorY"/> (0.28) and is
        /// <see cref="ExampleCardShorterAxisFraction"/> of the shorter axis tall, so at the
        /// 1200x1600 reference the row spans 340..556 and this band spans 96..288.
        ///
        /// The band is deliberately the SAME HEIGHT as the ready button's (0.12 of the canvas),
        /// so <see cref="MinCanvasHeightForReadyButtonFloor"/> is still the binding statement of
        /// spec 8.2's 120-unit floor for every button in the instrument.
        /// </summary>
        public const float InstructionsButtonLeft = 0.25f;
        public const float InstructionsButtonRight = 0.75f;
        public const float InstructionsButtonBottom = 0.06f;
        public const float InstructionsButtonTop = 0.18f;

        /// <summary>
        /// Spec 8.2's 45%-of-the-shorter-axis rule, with NO vertical bound. This is the rule as
        /// written; TrialCardSize is the rule as it can actually be honoured on the trial screen.
        /// </summary>
        public static Vector2 CardSize(Vector2 canvasSize)
        {
            return CardSize(canvasSize, CardShorterAxisFraction);
        }

        /// <summary>
        /// The same rule with an explicit fraction, so the instructions worked-example cards
        /// (spec 8.4) shrink and grow by exactly the same law as the trial card. The worked
        /// example is deliberately NOT vertically capped: the instructions screen has neither a
        /// prompt nor a practice badge to collide with.
        /// </summary>
        public static Vector2 CardSize(Vector2 canvasSize, float shorterAxisFraction)
        {
            float shorter = Mathf.Min(canvasSize.x, canvasSize.y);
            float width = shorter * shorterAxisFraction;
            return new Vector2(width, width / CardAspect);
        }

        /// <summary>
        /// How tall the trial card may be before it runs into the rects around it.
        ///
        /// Spec 8.2 asks for two things that cannot both hold in landscape: "45% of the shorter
        /// screen axis" and "never cropped, NEVER DOMINANT", with every other element anchored to
        /// a fraction of HEIGHT. In portrait min(W,H) = W and 45% is modest; in landscape
        /// min(W,H) = H, so the card alone claims 67.5% of the height that the prompt, the badge
        /// and the response panel need about 35% of. The observed result was the card swallowing
        /// the practice badge whole and overlapping the prompt by ~80 units.
        ///
        /// So the card is bounded on BOTH axes and takes the smaller. The vertical bound is
        /// derived from the neighbouring rects declared above, not hand-tuned, so moving the
        /// Prompt moves the cap with it.
        ///
        /// Going below 45% on the shorter axis is a SPEC CHANGE and is on the open-items list for
        /// the user; it is not something this code decided quietly. Portrait is untouched.
        /// </summary>
        public static float MaxCardHeight(Vector2 canvasSize)
        {
            float h = canvasSize.y;
            float anchor = CardAnchorY * h;
            float promptTop = PromptAnchorY * h + PromptHeight * 0.5f;
            float topRowBottom = h - TopRowInset - TopRowHeight;

            float down = anchor - (promptTop + CardNeighbourGutter);
            float up = (topRowBottom - CardNeighbourGutter) - anchor;

            return 2f * Mathf.Max(0f, Mathf.Min(down, up));
        }

        /// <summary>
        /// The card as it actually ships on the trial screen: spec 8.2's 45% rule, clamped by
        /// MaxCardHeight, aspect preserved.
        ///
        /// The card keeps its POINT anchor at CardAnchorY rather than being re-centred in the
        /// band between the prompt and the badge. Measured: re-centring buys 4.3 units of height
        /// at the tightest row (0.8% of the card) because 0.62 is already within a couple of
        /// units of that band's centre at every row of the device table. Not worth an extra
        /// moving part in the one component that runs on every rotation.
        /// </summary>
        public static Vector2 TrialCardSize(Vector2 canvasSize)
        {
            var unbounded = CardSize(canvasSize, CardShorterAxisFraction);
            float cap = MaxCardHeight(canvasSize);

            // Return the rule's own value BIT-FOR-BIT when it fits, rather than recomputing the
            // width from the height. width -> height -> width does not round-trip exactly in
            // float, so the old Mathf.Min form made the uncapped portrait card differ from
            // CardSize by ~1e-5 - invisible on screen, but it meant "portrait is untouched by the
            // cap" could not be stated as an equality. A cap that fits should be a no-op.
            if (unbounded.y <= cap) return unbounded;

            return new Vector2(cap * CardAspect, cap);
        }

        /// <summary>Size of ResponsePanel, given the anchors the builder applies.</summary>
        public static Vector2 ResponsePanelSize(Vector2 canvasSize)
        {
            return new Vector2(
                Mathf.Max(0f, canvasSize.x - 2f * ResponsePanelSideInset),
                Mathf.Max(0f, canvasSize.y * ResponsePanelTopFraction - ResponsePanelBottomInset));
        }

        /// <summary>Size of one YES/NO button. Both fill the panel vertically.</summary>
        public static Vector2 ResponseButtonSize(Vector2 canvasSize)
        {
            var panel = ResponsePanelSize(canvasSize);
            return new Vector2(panel.x * ResponseButtonWidthFraction, panel.y);
        }

        /// <summary>Size of the Ready screen's start button.</summary>
        public static Vector2 ReadyButtonSize(Vector2 canvasSize)
        {
            return new Vector2(
                canvasSize.x * (ReadyButtonRight - ReadyButtonLeft),
                canvasSize.y * (ReadyButtonTop - ReadyButtonBottom));
        }

        /// <summary>
        /// Canvas height below which a YES/NO button stops clearing spec 8.2's 120-unit floor.
        /// (120 + 60) / 0.22 = 818.18.
        /// </summary>
        public static float MinCanvasHeightForResponseButtonFloor =>
            (MinButtonHeight + ResponsePanelBottomInset) / ResponsePanelTopFraction;

        /// <summary>
        /// Canvas height below which the READY button stops clearing the same floor.
        /// 120 / (0.40 - 0.28) = 1000. This is the BINDING one, 182 units above the response
        /// buttons' boundary, and the previous round stated only the looser one - so the floor
        /// was pinned at a height where it was already broken for one of the three buttons the
        /// spec's ">= 120px tall" applies to. Worked example: a 1920x700 browser window scales to
        /// a 2295x837 canvas, where the response buttons are 124 units (pass) and the Ready
        /// button is 100 (fail).
        /// </summary>
        public static float MinCanvasHeightForReadyButtonFloor =>
            MinButtonHeight / (ReadyButtonTop - ReadyButtonBottom);

        /// <summary>
        /// The canvas height at or above which EVERY button in the instrument clears spec 8.2's
        /// 120-unit floor. Stated as a function rather than asserted as "always fine", because it
        /// is NOT always fine and cannot be made so: both button heights are proportional to the
        /// canvas, so for any fractions there is a canvas short enough to breach the floor.
        /// </summary>
        public static float MinCanvasHeightForButtonHeightFloor =>
            Mathf.Max(MinCanvasHeightForResponseButtonFloor, MinCanvasHeightForReadyButtonFloor);
    }
}
