using UnityEngine;
using UnityEngine.EventSystems;

namespace OneBack.Presentation
{
    /// <summary>
    /// Applies spec 8.2's card rule - "45% of the shorter screen axis" - to a set of card
    /// RectTransforms, and re-applies it whenever the canvas changes size.
    ///
    /// WHY NOT AspectRatioFitter, which the plan reached for: FitInParent DRIVES anchorMin,
    /// anchorMax, anchoredPosition and both sizeDelta axes (ugui AspectRatioFitter.cs, the
    /// AspectMode.FitInParent branch), overwriting whatever the builder set and stretching the
    /// card to fill its parent - on a full-screen TrialScreen that is the entire screen height,
    /// on top of the prompt, the feedback and both buttons. The other modes derive one axis from
    /// the other axis of the CARD's own rect, which cannot express a rule about the SCREEN.
    ///
    /// WHY THIS COMPONENT DOES NOT SIT ON THE CARD. It has to sit on a RectTransform that
    /// stretches with the canvas - a screen panel. The first version of this class lived on the
    /// card itself and was wrong.
    ///
    /// UIBehaviour.cs:38-40 documents the opposite of what this project measured. Unity's own
    /// comment reads: "This callback is called when the dimensions of an associated RectTransform
    /// change. It is always called before Awake, OnEnable, or Start. The call is also made to all
    /// child RectTransforms, REGARDLESS of whether their dimensions change (which depends on how
    /// they are anchored)." Taken at face value that says a point-anchored card WOULD be told.
    /// Measured on Unity 6000.5.7f1 with a counter on the child itself
    /// (ResponsiveCardLayoutTests.WhatTheCallbackDoesAndDoesNotReach), it is not: resizing the
    /// canvas root delivered the callback to the stretched panel and delivered ZERO calls to a
    /// point-anchored child of that panel. The measurement is what this design follows; the doc
    /// comment is recorded here so the next person does not have to rediscover the conflict, and
    /// so an upgrade that changes it is caught by a test rather than by a patient.
    ///
    /// OnEnable is BELT-AND-BRACES, not load-bearing - also measured. Five of the six screens are
    /// saved inactive, and an inactive screen's rule still receives the resize callback and still
    /// applies it (an inactive GameObject's ResponsiveCardLayout was observed resizing its card
    /// to 572.76 x 859.13 while hidden). OnEnable stays because "hidden objects keep getting
    /// callbacks" is an implementation detail of this Unity version, and a screen that opens at a
    /// stale size in front of a patient is not a defect worth being clever about.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class ResponsiveCardLayout : UIBehaviour
    {
        [Tooltip("Cards to size. They may be anchored anywhere; only their sizeDelta is touched.")]
        [SerializeField] private RectTransform[] _cards = new RectTransform[0];

        [Tooltip("Fraction of the shorter canvas axis each card's WIDTH takes. Spec 8.2 = 0.45.")]
        [SerializeField] private float _shorterAxisFraction = LayoutMath.CardShorterAxisFraction;

        [Tooltip("Also clamp the card to the trial screen's free vertical band (spec 8.2 " +
                 "'never dominant'). On for the trial card, off for the instructions worked " +
                 "example, which has no prompt or badge to collide with.")]
        [SerializeField] private bool _capToTrialBand;

        public RectTransform[] Cards
        {
            get => _cards;
            set { _cards = value ?? new RectTransform[0]; Apply(); }
        }

        public float ShorterAxisFraction
        {
            get => _shorterAxisFraction;
            set { _shorterAxisFraction = value; Apply(); }
        }

        /// <summary>
        /// True for the trial card. See LayoutMath.MaxCardHeight: in landscape, 45% of the
        /// shorter axis is 67.5% of the screen HEIGHT, which swallows the practice badge and
        /// overlaps the prompt.
        /// </summary>
        public bool CapToTrialBand
        {
            get => _capToTrialBand;
            set { _capToTrialBand = value; Apply(); }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Apply();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            Apply();
        }

        /// <summary>
        /// Public so the scene builder can size cards once at build time: an edit-mode
        /// MonoBehaviour gets neither OnEnable nor a running frame.
        /// </summary>
        public void Apply()
        {
            var canvasSize = CanvasSize();
            if (canvasSize.x <= 0f || canvasSize.y <= 0f) return;

            var size = SizeFor(canvasSize);

            foreach (var card in _cards)
                if (card != null) card.sizeDelta = size;
        }

        /// <summary>The size this rule would give a card on a canvas of the given size.</summary>
        public Vector2 SizeFor(Vector2 canvasSize)
        {
            var size = LayoutMath.CardSize(canvasSize, _shorterAxisFraction);
            if (!_capToTrialBand) return size;

            // The serialised fraction stays load-bearing: the cap only ever makes the card
            // SMALLER than the fraction asked for, it never overrides which fraction was asked.
            // When the fraction already fits, return it unchanged rather than recomputing the
            // width from the height - see LayoutMath.TrialCardSize for why that matters.
            float cap = LayoutMath.MaxCardHeight(canvasSize);
            if (size.y <= cap) return size;

            return new Vector2(cap * LayoutMath.CardAspect, cap);
        }

        /// <summary>
        /// The size of the ROOT canvas in canvas units. Spec 8.2 says "shorter SCREEN axis", and
        /// after CanvasScaler that is the root canvas rect - not this object's parent, which may
        /// be any panel.
        /// </summary>
        public Vector2 CanvasSize()
        {
            var canvas = GetComponentInParent<Canvas>(true);
            if (canvas == null) return Vector2.zero;

            var root = canvas.rootCanvas != null ? canvas.rootCanvas : canvas;
            var rt = root.transform as RectTransform;
            return rt == null ? Vector2.zero : rt.rect.size;
        }
    }
}
