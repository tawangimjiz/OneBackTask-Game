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
    /// 1200x1600 reference is 49.3% on a 16:10 tablet. Keeping the rule here means it can be
    /// checked against real device aspect ratios in an EditMode test in milliseconds; a literal
    /// 540 in the builder cannot be checked at all.
    ///
    /// Everything is in CANVAS UNITS, i.e. after CanvasScaler has divided physical pixels by
    /// scale = (w/1200)^0.5 * (h/1600)^0.5. That is the space RectTransform.sizeDelta lives in,
    /// so it is the space the rule has to be stated in.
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

        /// <summary>
        /// width / height of the card sprites. The deck is a uniform 2:3, and Image.preserveAspect
        /// only letterboxes the sprite INSIDE whatever rect it is given - it does not choose the
        /// rect. So the rect has to carry the aspect itself.
        /// </summary>
        public const float CardAspect = 2f / 3f;

        /// <summary>Vertical anchor of the card on the trial screen.</summary>
        public const float CardAnchorY = 0.62f;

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
        /// Spec 8.2: card = 45% of the shorter screen axis, at the card's aspect.
        /// </summary>
        public static Vector2 CardSize(Vector2 canvasSize)
        {
            return CardSize(canvasSize, CardShorterAxisFraction);
        }

        /// <summary>
        /// The same rule with an explicit fraction, so the instructions worked-example cards
        /// (spec 8.4) shrink and grow by exactly the same law as the trial card.
        /// </summary>
        public static Vector2 CardSize(Vector2 canvasSize, float shorterAxisFraction)
        {
            float shorter = Mathf.Min(canvasSize.x, canvasSize.y);
            float width = shorter * shorterAxisFraction;
            return new Vector2(width, width / CardAspect);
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
        /// The canvas height below which a response button stops clearing spec 8.2's 120-unit
        /// floor. Stated as a function rather than asserted as "always fine", because it is NOT
        /// always fine: the panel's height is proportional and its bottom inset is not.
        /// </summary>
        public static float MinCanvasHeightForButtonHeightFloor =>
            (MinButtonHeight + ResponsePanelBottomInset) / ResponsePanelTopFraction;
    }
}
